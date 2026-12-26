// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves scalar operations on bound enumeration values.</summary>
internal static class SqlEnumFunctions
{
    /// <summary>Inclusive enum range operation.</summary>
    private const string RangeBoundary = "ENUM_RANGE_BOUNDARY";

    /// <summary>Binds enumeration inspection functions.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>The selector, or null for another function.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        const int pair = 2;
        if (name is not ("ENUM_CODE" or "ENUM_FIRST" or "ENUM_LAST" or "ENUM_RANGE" or RangeBoundary))
        {
            return null;
        }

        var count = name == RangeBoundary ? pair : 1;
        if (args.Count != count)
        {
            throw new FormatException($"{name} requires {count} arguments.");
        }

        var first = Typed(args[0]);
        if (name == RangeBoundary)
        {
            var second = Typed(args[1]);
            return row => Boundary(first(row), second(row));
        }

        return row => Inspect(name, first(row));
    }

    /// <summary>Retains a named enumeration's domain when its operand is null.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="read">Bound operand.</param>
    /// <returns>An operand that supplies a typed enum null when declared.</returns>
    private static Func<T, object?> Typed<T>(Func<T, object?> read)
    {
        var declaration = SqlTypeInspection.Declaration(read);
        var domain = declaration is null ? null : SqlNamedType.Find(declaration)?.Convert.Target as SqlEnumDomain;
        return domain is null ? read : row => read(row) ?? domain.CreateValue(null);
    }

    /// <summary>Inspects a value while retaining typed null domain information.</summary>
    /// <param name="name">Operation.</param>
    /// <param name="value">Bound enum value.</param>
    /// <returns>Code, label, or labels.</returns>
    /// <exception cref="FormatException">The value has no enum domain.</exception>
    private static object? Inspect(string name, object? value)
    {
        if (value is not SqlEnumValue item)
        {
            throw new FormatException("Expected a bound enum value.");
        }

        return name switch
        {
            "ENUM_CODE" => item.Code,
            "ENUM_FIRST" => item.Domain.Labels[0],
            "ENUM_LAST" => item.Domain.Labels[^1],
            _ => item.Domain.Labels,
        };
    }

    /// <summary>Builds an inclusive range using one domain and optional open ends.</summary>
    /// <param name="lower">Lower bound.</param>
    /// <param name="upper">Upper bound.</param>
    /// <returns>Ordered labels.</returns>
    /// <exception cref="FormatException">Missing domain, invalid operand, or incompatible domains.</exception>
    private static IReadOnlyList<string> Boundary(object? lower, object? upper)
    {
        var domain = (lower as SqlEnumValue ?? upper as SqlEnumValue)?.Domain;
        if (domain is null || (lower is not null and not SqlEnumValue) || (upper is not null and not SqlEnumValue))
        {
            throw new FormatException("Enum boundaries require values from one enum domain.");
        }

        try
        {
            return domain.Range((SqlEnumValue?)lower ?? domain.CreateValue(null), (SqlEnumValue?)upper ?? domain.CreateValue(null));
        }
        catch (ArgumentException exception)
        {
            throw new FormatException("Enum boundary domains must match.", exception);
        }
    }
}
