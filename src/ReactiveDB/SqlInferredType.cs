// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Tracks the common leaf type and deepest observed list for one output column.</summary>
internal record struct SqlInferredType
{
    /// <summary>Validates schema field identifiers.</summary>
    private static readonly System.Text.RegularExpressions.Regex FieldName = new(
        @"\A\w+\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.NonBacktracking);

    /// <summary>SQL type names for scalar query results.</summary>
    private static readonly FrozenDictionary<Type, string> Types = new Dictionary<Type, string>
    {
        [typeof(sbyte)] = "TINYINT",
        [typeof(byte)] = "UTINYINT",
        [typeof(short)] = "SMALLINT",
        [typeof(ushort)] = "USMALLINT",
        [typeof(int)] = "INTEGER",
        [typeof(uint)] = "UINTEGER",
        [typeof(long)] = "BIGINT",
        [typeof(ulong)] = "UBIGINT",
        [typeof(Int128)] = "HUGEINT",
        [typeof(UInt128)] = "UHUGEINT",
        [typeof(System.Numerics.BigInteger)] = "BIGNUM",
        [typeof(float)] = "REAL",
        [typeof(double)] = "DOUBLE",
        [typeof(bool)] = "BOOLEAN",
        [typeof(string)] = "VARCHAR",
        [typeof(SqlLogicalType)] = "TYPE",
        [typeof(Guid)] = "UUID",
        [typeof(Variant)] = "VARIANT",
        [typeof(BitString)] = "BIT",
        [typeof(Blob)] = "BLOB",
        [typeof(ManagedGeometry)] = "GEOMETRY",
        [typeof(byte[])] = "BLOB",
        [typeof(Interval)] = "INTERVAL",
        [typeof(DateOnly)] = "DATE",
        [typeof(TimeOnly)] = "TIME",
        [typeof(SqlEndOfDay)] = "TIME",
        [typeof(TimeWithOffset)] = "TIME WITH TIME ZONE",
        [typeof(DateTime)] = "TIMESTAMP",
        [typeof(DateTimeOffset)] = "TIMESTAMPTZ",
    }.ToFrozenDictionary();

    /// <summary>Scalar element type across all input rows.</summary>
    private Type? _type;

    /// <summary>Logical precision of an observed extended timestamp.</summary>
    private SqlTemporalUnit? _temporalUnit;

    /// <summary>Name of an observed extension type.</summary>
    private string? _extension;

    /// <summary>Recursively inferred structure fields.</summary>
    private Dictionary<string, SqlInferredType>? _fields;

    /// <summary>Recursively inferred map key and value types.</summary>
    private SqlInferredType[]? _map;

    /// <summary>Maximum decimal scale.</summary>
    private int _scale;

    /// <summary>Number of dimensions, including empty lists.</summary>
    private int _depth;

    /// <summary>Observed fixed widths, or zero for variable dimensions.</summary>
    private int[]? _widths;

    /// <summary>Identifies supported scalar constants without invoking deferred expressions.</summary>
    /// <param name="value">Non-null cell.</param>
    /// <returns>Whether the value has a scalar declaration.</returns>
    internal static bool IsScalar(object value) => value is decimal or ExactDecimal or ExtensionValue or SqlExtendedTemporal or NanosecondTimestamp || Types.ContainsKey(value.GetType());

    /// <summary>Widens integral inputs and decimals without narrowing a later row.</summary>
    /// <param name="prior">Existing type or null.</param>
    /// <param name="next">New non-null type.</param>
    /// <returns>Common storage type.</returns>
    /// <exception cref="FormatException">No implicit common type.</exception>
    internal static Type CommonType(Type? prior, Type next)
    {
        if (prior is null || prior == next)
        {
            return next;
        }

        if (Integral(prior) && Integral(next))
        {
            return typeof(long);
        }

        if (Numeric(prior) && Numeric(next))
        {
            return Widen(prior, next);
        }

        throw new FormatException("Use an explicit CAST to unify incompatible query types.");

        static bool Integral(Type type) => type == typeof(int) || type == typeof(long);

        static bool Numeric(Type type) => Integral(type) || type == typeof(decimal) || type == typeof(ExactDecimal) || type == typeof(float) || type == typeof(double);

        static Type Widen(Type first, Type second)
        {
            if (first == typeof(double) || second == typeof(double))
            {
                return typeof(double);
            }

            if (first == typeof(float) || second == typeof(float))
            {
                return typeof(float);
            }

            return first == typeof(ExactDecimal) || second == typeof(ExactDecimal) ? typeof(ExactDecimal) : typeof(decimal);
        }
    }

    /// <summary>Combines one value with previously observed elements.</summary>
    /// <param name="value">Scalar or list cell.</param>
    /// <param name="depth">Enclosing list count.</param>
    /// <exception cref="FormatException">Inconsistent or excessive nesting.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Observe(object? value, int depth) => Observe(value, depth, depth);

    /// <summary>Formats the persisted type using integer leaves for untyped nulls.</summary>
    /// <returns>SQL type declaration.</returns>
    /// <exception cref="FormatException">Unrecognized scalar type.</exception>
    internal readonly string Declaration()
    {
        var scalar = ScalarDeclaration();
        if (_depth == 0)
        {
            return scalar;
        }

        var declaration = new System.Text.StringBuilder(scalar);
        for (var depth = _depth - 1; depth >= 0; depth--)
        {
            var width = _widths![depth];
            _ = declaration.Append(width == 0 ? "[]" : $"[{width}]");
        }

        return declaration.ToString();
    }

    /// <summary>Formats the scalar declaration independently of container dimensions.</summary>
    /// <returns>Logical leaf type.</returns>
    /// <exception cref="FormatException">The observed type has no supported declaration.</exception>
    private readonly string ScalarDeclaration()
    {
        var type = _type ?? typeof(int);
        string scalar;
        if (type == typeof(SqlMap))
        {
            scalar = $"MAP({_map![0].Declaration()}, {_map[1].Declaration()})";
        }
        else if (type == typeof(SqlStructValue))
        {
            scalar = StructureDeclaration();
        }
        else if (type == typeof(decimal))
        {
            scalar = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL(28,{_scale})");
        }
        else if (type == typeof(ExactDecimal))
        {
            scalar = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL(38,{_scale})");
        }
        else if (type == typeof(SqlExtendedTemporal))
        {
            scalar = _temporalUnit switch
            {
                SqlTemporalUnit.Second => "TIMESTAMP_S",
                SqlTemporalUnit.Millisecond => "TIMESTAMP_MS",
                _ => "TIMESTAMP_NS",
            };
        }
        else if (type == typeof(ExtensionValue))
        {
            scalar = _extension!;
        }
        else if (!Types.TryGetValue(type, out scalar!))
        {
            throw new FormatException("Unsupported stored result type; use CAST to give the column a type.");
        }

        return scalar;
    }

    /// <summary>Observes a cell with a shared nesting budget.</summary>
    /// <param name="value">Cell value.</param>
    /// <param name="depth">Local list depth.</param>
    /// <param name="nesting">Composite depth.</param>
    /// <exception cref="FormatException">Invalid composite nesting.</exception>
    private void Observe(object? value, int depth, int nesting)
    {
        if (value is null)
        {
            return;
        }

        if (value is ReadOnlyCollection<object?> list)
        {
            if (nesting >= SqlListType.MaximumDepth || InvalidListDepth(depth))
            {
                throw new FormatException("Invalid list nesting in query result.");
            }

            ObserveWidth(depth, list);
            for (var i = 0; i < list.Count; i++)
            {
                Observe(list[i], depth + 1, nesting + 1);
            }

            return;
        }

        if (depth != _depth)
        {
            throw new FormatException("Inconsistent list dimensions in query result.");
        }

        if (value is SqlMap map)
        {
            ObserveMap(map, nesting);

            return;
        }

        if (value is SqlStructValue structure)
        {
            ObserveStructure(structure, nesting);

            return;
        }

        ObserveScalar(value);
    }

    /// <summary>Combines one scalar and retains precision if its CLR type is shared by several SQL types.</summary>
    /// <param name="value">Observed cell.</param>
    private void ObserveScalar(object value)
    {
        var type = value switch
        {
            SqlExtendedTemporal { Unit: SqlTemporalUnit.Date } => typeof(DateOnly),
            SqlExtendedTemporal { Unit: SqlTemporalUnit.Microsecond } => typeof(DateTime),
            SqlExtendedTemporal { Unit: SqlTemporalUnit.Instant } or NanosecondTimestamp { IsAdjustedToUtc: true } => typeof(DateTimeOffset),
            NanosecondTimestamp => typeof(SqlExtendedTemporal),
            _ => SqlTimeWithOffset.ClockType(value),
        };
        _type = CommonType(_type, type);
        if (type == typeof(SqlExtendedTemporal))
        {
            ObserveTimestamp(value is SqlExtendedTemporal temporal ? temporal.Unit : SqlTemporalUnit.Nanosecond);
        }

        if (value is decimal number)
        {
            _scale = Math.Max(_scale, number.Scale);
        }
        else if (value is ExactDecimal exact)
        {
            _scale = Math.Max(_scale, exact.Scale);
        }
        else if (value is ExtensionValue extension)
        {
            ObserveExtension(extension.CodecName);
        }
    }

    /// <summary>Retains the name of an extension type.</summary>
    /// <param name="name">Newly observed type.</param>
    /// <exception cref="FormatException">The values have different extension types.</exception>
    private void ObserveExtension(string name)
    {
        if (_extension is not null && _extension != name)
        {
            throw new FormatException("Use an explicit CAST to unify incompatible extension types.");
        }

        _extension = name;
    }

    /// <summary>Retains the precision for timestamp values with a shared carrier.</summary>
    /// <param name="unit">Newly observed logical precision.</param>
    /// <exception cref="FormatException">Timestamp precisions require an explicit common cast.</exception>
    private void ObserveTimestamp(SqlTemporalUnit unit)
    {
        if (_temporalUnit is { } prior && prior != unit)
        {
            throw new FormatException("Use an explicit CAST to unify incompatible timestamp precisions.");
        }

        _temporalUnit = unit;
    }

    /// <summary>Checks scalar and collection dimension conflicts.</summary>
    /// <param name="depth">Current dimension.</param>
    /// <returns>Whether dimensions conflict.</returns>
    private readonly bool InvalidListDepth(int depth) => _type is not null && depth >= _depth;

    /// <summary>Combines observed map children.</summary>
    /// <param name="map">Map entries.</param>
    /// <param name="nesting">Composite depth.</param>
    /// <exception cref="FormatException">Excessive nesting.</exception>
    private void ObserveMap(SqlMap map, int nesting)
    {
        if (nesting >= SqlListType.MaximumDepth)
        {
            throw new FormatException("Composite nesting exceeds the supported depth.");
        }

        _type = CommonType(_type, typeof(SqlMap));
        _map ??= new SqlInferredType[2];
        foreach (var entry in map)
        {
            _map[0].Observe(entry.Key, 0, nesting + 1);
            _map[1].Observe(entry.Value, 0, nesting + 1);
        }
    }

    /// <summary>Combines observed structure fields.</summary>
    /// <param name="structure">Observed structure.</param>
    /// <param name="nesting">Total composite depth.</param>
    /// <exception cref="FormatException">Incompatible structure fields.</exception>
    private void ObserveStructure(SqlStructValue structure, int nesting)
    {
        if (nesting >= SqlListType.MaximumDepth)
        {
            throw new FormatException("Composite nesting exceeds the supported depth.");
        }

        _type = CommonType(_type, typeof(SqlStructValue));
        if (_fields is null)
        {
#if NET11_0_OR_GREATER
            _fields = [with(structure.Count, StringComparer.OrdinalIgnoreCase)];
#else
            _fields = new(structure.Count, StringComparer.OrdinalIgnoreCase);
#endif
            foreach (var key in structure.Keys)
            {
                if (string.IsNullOrEmpty(key) || !FieldName.IsMatch(key))
                {
                    throw new FormatException("Invalid structure field identifier.");
                }

                _fields.Add(key, default);
            }
        }

        if (_fields.Count != structure.Count)
        {
            throw new FormatException("Inconsistent structure fields in query result.");
        }

        foreach (var pair in structure)
        {
            if (!_fields.TryGetValue(pair.Key, out var field))
            {
                throw new FormatException("Inconsistent structure fields in query result.");
            }

            field.Observe(pair.Value, 0, nesting + 1);
            _fields[pair.Key] = field;
        }
    }

    /// <summary>Formats structure field declarations.</summary>
    /// <returns>Structural declaration.</returns>
    private readonly string StructureDeclaration()
    {
        var fields = new List<string>(_fields!.Count);
        foreach (var pair in _fields)
        {
            fields.Add($"{pair.Key} {pair.Value.Declaration()}");
        }

        return $"STRUCT({string.Join(", ", fields)})";
    }

    /// <summary>Retains only dimensions with a consistent fixed width.</summary>
    /// <param name="depth">Dimension from the outside.</param>
    /// <param name="list">Observed value.</param>
    private void ObserveWidth(int depth, ReadOnlyCollection<object?> list)
    {
        _widths ??= new int[SqlListType.MaximumDepth];
        var width = list is SqlFixedArray ? list.Count : 0;
        if (depth >= _depth)
        {
            _widths[depth] = width;
            _depth = depth + 1;
        }
        else if (_widths[depth] != width)
        {
            _widths[depth] = 0;
        }
    }
}
