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
        [typeof(float)] = "REAL",
        [typeof(double)] = "DOUBLE",
        [typeof(bool)] = "BOOLEAN",
        [typeof(string)] = "VARCHAR",
        [typeof(Guid)] = "UUID",
        [typeof(Blob)] = "BLOB",
        [typeof(byte[])] = "BLOB",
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

            _depth = Math.Max(_depth, depth + 1);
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

        return _depth == 0 ? scalar : scalar + string.Concat(Enumerable.Repeat("[]", _depth));
    }

    /// <summary>Widens integral inputs and decimals without narrowing a later row.</summary>
    /// <param name="prior">Existing type or null.</param>
    /// <param name="next">New non-null type.</param>
    /// <returns>Common storage type.</returns>
    /// <exception cref="FormatException">No implicit common type.</exception>
    private static Type CommonType(Type? prior, Type next)
    {
        if (prior is null || prior == next)
        {
            return next;
        }

        if (Integral(prior) && Integral(next))
        {
            return typeof(long);
        }

        if ((prior == typeof(decimal) || Integral(prior)) && (next == typeof(decimal) || Integral(next)))
        {
            return typeof(decimal);
        }

        throw new FormatException("Use an explicit CAST to unify incompatible query types.");

        static bool Integral(Type type) => type == typeof(int) || type == typeof(long);
    }
}
