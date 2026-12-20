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
    {
        _fields = new Func<T, object?>[names.Length];
        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!ordinals.TryAdd(name, index))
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
    /// <returns>An independently owned projection retaining SQL column order.</returns>
    internal IReadOnlyDictionary<string, object?> ProjectScan(T row, Func<object, object?>?[]? conversions)
    {
        const int pair = 2;
        if (_fields.Length is 1 or pair && conversions is null && _choices is null)
        {
            return new SqlNarrowRow(_ordinals, _fields[0](row), _fields.Length == pair ? _fields[1](row) : null);
        }

        return Project(row, conversions);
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
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = _fields[index](row);
            }
        }

        if (conversions is not null)
        {
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = SqlSetPlan.ConvertCell(values[index], conversions[index]);
            }
        }

        return new(_ordinals, values);
    }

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
                values[index] = _fields[index](row);
                continue;
            }

            if (!ReferenceEquals(previous, choice.Root))
            {
                previous = choice.Root;
                selected = previous(row);
            }

            values[index] = choice.Extract(selected);
        }
    }
}
