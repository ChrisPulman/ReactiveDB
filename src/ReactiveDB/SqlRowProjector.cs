// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares column positions across all rows of a scalar projection.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal readonly record struct SqlRowProjector<T>
{
    /// <summary>Paths into conditional results, allocated only for conditional expansion.</summary>
    private readonly SqlStructReader<T>.ChoiceField?[]? _choices;

    /// <summary>Output names and selectors bound once per statement.</summary>
    private readonly Func<T, object?>[] _fields;

    /// <summary>Shared result column positions.</summary>
    private readonly Dictionary<string, int> _ordinals;

    /// <summary>Initializes a new instance of the <see cref="SqlRowProjector{T}"/> struct.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="aliases">Bound selectors.</param>
    /// <exception cref="FormatException">Two expressions have the same label.</exception>
    internal SqlRowProjector(string[] names, Dictionary<string, Func<T, object?>> aliases)
        : this(names, aliases, names)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlRowProjector{T}"/> struct with separate row labels.</summary>
    /// <param name="names">Output names.</param>
    /// <param name="aliases">Readers by output name.</param>
    /// <param name="labels">Row labels in output order.</param>
    /// <exception cref="FormatException">Two outputs have the same label.</exception>
    internal SqlRowProjector(string[] names, Dictionary<string, Func<T, object?>> aliases, string[] labels)
    {
        _fields = new Func<T, object?>[names.Length];
        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!ordinals.TryAdd(labels[index], index))
            {
                throw new FormatException("Duplicate projection column.");
            }

            var read = aliases[name];
            _fields[index] = read;
            var choice = read.Target as SqlStructReader<T>.ChoiceField ?? (read.Target as SqlStructReader<T>)?.Conditional;
            if (choice is null)
            {
                continue;
            }

            _choices ??= new SqlStructReader<T>.ChoiceField?[names.Length];
            _choices[index] = choice;
        }

        _ordinals = ordinals;
    }

    /// <summary>Projects a streaming result without a separate buffer for simple narrow rows.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="conversions">Optional set operand conversions.</param>
    /// <param name="computed">Optional arithmetic batch.</param>
    /// <param name="physical">Original batch index.</param>
    /// <returns>An independently owned projection retaining SQL column order.</returns>
    internal IReadOnlyDictionary<string, object?> ProjectScan(T row, Func<object, object?>?[]? conversions, SqlComputedBatch? computed = null, int physical = 0)
    {
        if (computed is not null)
        {
            return ProjectComputed(row, conversions, computed, physical);
        }

        const int pair = 2;
        return _fields.Length is 1 or pair && conversions is null && _choices is null
            ? ProjectNarrow(row)
            : Project(row, conversions);
    }

    /// <summary>Evaluates each expression once in output order.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Projected fields.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlOutputRow Project(T row) => Project(row, null);

    /// <summary>Converts the new result buffer before exposing it to readers.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="conversions">Optional set operand conversions.</param>
    /// <returns>Projected fields.</returns>
    internal SqlOutputRow Project(T row, Func<object, object?>?[]? conversions)
    {
        var values = new object?[_fields.Length];
        if (_choices is not null)
        {
            ProjectChoices(row, _choices, values);
        }
        else
        {
            ProjectFields(row, values);
        }

        if (conversions is not null)
        {
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = values[index] is SqlUnavailableValue ? values[index] : SqlSetPlan.ConvertCell(values[index], conversions[index]);
            }
        }

        return new(_ordinals, values);
    }

    /// <summary>Evaluates a field and keeps an unavailable value, so that only a later read of the field fails.</summary>
    /// <param name="read">Bound selector.</param>
    /// <param name="row">Source row.</param>
    /// <returns>The value or its marker.</returns>
    private static object? Evaluate(Func<T, object?> read, T row)
    {
        try
        {
            return read(row);
        }
        catch (ExtensionCodecUnavailableException error)
        {
            return SqlUnavailableValue.From(error);
        }
    }

    /// <summary>Projects one or two fields into a compact row.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Projected fields.</returns>
    private SqlNarrowRow ProjectNarrow(T row)
    {
        object? first = null;
        var position = 0;
        try
        {
            first = _fields[0](row);
            position = 1;
            return new(_ordinals, first, _fields.Length == 1 ? null : _fields[1](row));
        }
        catch (ExtensionCodecUnavailableException error)
        {
            var missing = SqlUnavailableValue.From(error);
            return position == 1
                ? new(_ordinals, first, missing)
                : new(_ordinals, missing, _fields.Length == 1 ? null : Evaluate(_fields[1], row));
        }
    }

    /// <summary>Evaluates all fields and continues after a field that needs an unavailable codec.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="values">Destination buffer.</param>
    private void ProjectFields(T row, object?[] values)
    {
        var fields = _fields;
        var index = 0;
        while (index < values.Length)
        {
            try
            {
                for (; index < values.Length; index++)
                {
                    values[index] = fields[index](row);
                }
            }
            catch (ExtensionCodecUnavailableException error)
            {
                values[index] = SqlUnavailableValue.From(error);
                index++;
            }
        }
    }

    /// <summary>Projects materialized computed cells alongside direct source fields.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="conversions">Optional set operand conversions.</param>
    /// <param name="batch">Materialized computed output columns.</param>
    /// <param name="physical">Physical row position in the batch.</param>
    /// <returns>An independently owned projection retaining SQL column order.</returns>
    private IReadOnlyDictionary<string, object?> ProjectComputed(T row, Func<object, object?>?[]? conversions, SqlComputedBatch batch, int physical)
    {
        const int pair = 2;
        if (_fields.Length is 1 or pair && conversions is null)
        {
            var first = ReadComputed(row, batch, physical, 0);
            var second = _fields.Length == pair ? ReadComputed(row, batch, physical, 1) : null;
            return new SqlNarrowRow(_ordinals, first, second);
        }

        var values = new object?[_fields.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = ReadComputed(row, batch, physical, index);
            if (conversions is not null)
            {
                values[index] = SqlSetPlan.ConvertCell(values[index], conversions[index]);
            }
        }

        return new SqlOutputRow(_ordinals, values);
    }

    /// <summary>Chooses the stored or calculated scalar for a field.</summary>
    /// <param name="row">Stored row.</param>
    /// <param name="batch">Computed values.</param>
    /// <param name="physical">Source position.</param>
    /// <param name="index">Projected field.</param>
    /// <returns>The projected value.</returns>
    private object? ReadComputed(T row, SqlComputedBatch batch, int physical, int index) =>
        batch.IsComputed(index) ? batch.Value(index, physical) : _fields[index](row);

    /// <summary>Evaluates each conditional once per input row, sharing only the selected value.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="choices">Field paths by output position.</param>
    /// <param name="values">Destination buffer.</param>
    private void ProjectChoices(T row, SqlStructReader<T>.ChoiceField?[] choices, object?[] values)
    {
        Func<T, object?>? previous = null;
        object? selected = null;
        for (var index = 0; index < values.Length; index++)
        {
            if (choices[index] is not { } choice)
            {
                values[index] = Evaluate(_fields[index], row);
                continue;
            }

            if (!ReferenceEquals(previous, choice.Root))
            {
                previous = choice.Root;
                selected = Evaluate(previous, row);
            }

            values[index] = selected is SqlUnavailableValue ? selected : choice.Extract(selected);
        }
    }
}
