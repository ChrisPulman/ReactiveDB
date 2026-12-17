// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Tracks the common leaf type and deepest observed list for one output column.</summary>
internal record struct SqlInferredType
{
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
        [typeof(float)] = "REAL",
        [typeof(double)] = "DOUBLE",
        [typeof(bool)] = "BOOLEAN",
        [typeof(string)] = "VARCHAR",
        [typeof(Guid)] = "UUID",
        [typeof(Blob)] = "BLOB",
        [typeof(byte[])] = "BLOB",
        [typeof(Interval)] = "INTERVAL",
        [typeof(DateOnly)] = "DATE",
        [typeof(TimeOnly)] = "TIME",
        [typeof(DateTime)] = "TIMESTAMP",
    }.ToFrozenDictionary();

    /// <summary>Scalar element type across all input rows.</summary>
    private Type? _type;

    /// <summary>Maximum decimal scale.</summary>
    private int _scale;

    /// <summary>Number of dimensions, including empty lists.</summary>
    private int _depth;

    /// <summary>Observed fixed widths, or zero for variable dimensions.</summary>
    private int[]? _widths;

    /// <summary>Identifies supported scalar constants without invoking deferred expressions.</summary>
    /// <param name="value">Non-null cell.</param>
    /// <returns>Whether the value has a scalar declaration.</returns>
    internal static bool IsScalar(object value) => value is decimal || Types.ContainsKey(value.GetType());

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

        static bool Numeric(Type type) => Integral(type) || type == typeof(decimal) || type == typeof(float) || type == typeof(double);

        static Type Widen(Type first, Type second)
        {
            if (first == typeof(double) || second == typeof(double))
            {
                return typeof(double);
            }

            return first == typeof(float) || second == typeof(float) ? typeof(float) : typeof(decimal);
        }
    }

    /// <summary>Combines one value with previously observed elements.</summary>
    /// <param name="value">Scalar or list cell.</param>
    /// <param name="depth">Enclosing list count.</param>
    /// <exception cref="FormatException">Inconsistent or excessive nesting.</exception>
    internal void Observe(object? value, int depth)
    {
        if (value is null)
        {
            return;
        }

        if (value is ReadOnlyCollection<object?> list)
        {
            if (depth == SqlListType.MaximumDepth || (_type is not null && depth >= _depth))
            {
                throw new FormatException("Invalid list nesting in query result.");
            }

            ObserveWidth(depth, list);
            for (var i = 0; i < list.Count; i++)
            {
                Observe(list[i], depth + 1);
            }

            return;
        }

        if (depth != _depth)
        {
            throw new FormatException("Inconsistent list dimensions in query result.");
        }

        _type = CommonType(_type, value.GetType());
        if (value is decimal number)
        {
            _scale = Math.Max(_scale, number.Scale);
        }
    }

    /// <summary>Formats the persisted type using integer leaves for untyped nulls.</summary>
    /// <returns>SQL type declaration.</returns>
    /// <exception cref="FormatException">Unrecognized scalar type.</exception>
    internal readonly string Declaration()
    {
        var type = _type ?? typeof(int);
        string scalar;
        if (type == typeof(decimal))
        {
            scalar = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL(28,{_scale})");
        }
        else if (!Types.TryGetValue(type, out scalar!))
        {
            throw new FormatException("Unsupported stored result type.");
        }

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
