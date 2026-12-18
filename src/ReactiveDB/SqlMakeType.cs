// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Constructs validated logical type values.</summary>
internal static class SqlMakeType
{
    /// <summary>Constructs a type from scalar parameters or named child types.</summary>
    /// <param name="arguments">Evaluated arguments, starting with the type name.</param>
    /// <param name="names">Child field names, or an empty list.</param>
    /// <returns>The validated logical type.</returns>
    /// <exception cref="ArgumentException">Arguments are invalid.</exception>
    internal static SqlLogicalType Create(object?[] arguments, IReadOnlyList<string> names)
    {
        if (arguments.Length == 0 || arguments[0] is not string name || Array.Exists(arguments, static value => value is null))
        {
            throw new ArgumentException("MAKE_TYPE requires a non-null type name and parameters.", nameof(arguments));
        }

        name = name.Trim().ToUpperInvariant();
        var children = arguments[1..];
        if (names.Count != 0)
        {
            if (name is not ("STRUCT" or "UNION") || names.Count != children.Length || new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Count)
            {
                throw new ArgumentException("Invalid named type fields.", nameof(names));
            }

            var fields = new string[names.Count];
            for (var index = 0; index < names.Count; index++)
            {
                fields[index] = $"\"{names[index].Replace("\"", "\"\"", StringComparison.Ordinal)}\" {Child(children[index])}";
            }

            return SqlLogicalType.Parse($"{name}({string.Join(",", fields)})");
        }

        return Construct(name, children);
    }

    /// <summary>Builds a positional declaration.</summary>
    /// <param name="name">Type name.</param>
    /// <param name="children">Parameters.</param>
    /// <returns>Logical type.</returns>
    /// <exception cref="ArgumentException">Parameters are invalid.</exception>
    private static SqlLogicalType Construct(string name, object?[] children)
    {
        var declaration = name switch
        {
            "DECIMAL" or "NUMERIC" when children.Length == 2 => $"DECIMAL({Integer(children[0])},{Integer(children[1])})",
            "LIST" when children.Length == 1 => $"{Child(children[0])}[]",
            "ARRAY" when children.Length == 2 => $"{Child(children[0])}[{Integer(children[1])}]",
            "MAP" when children.Length == 2 => $"MAP({Child(children[0])},{Child(children[1])})",
            _ when children.Length == 0 => name,
            _ => throw new ArgumentException("Invalid MAKE_TYPE parameters.", nameof(children)),
        };
        return SqlLogicalType.Parse(declaration);
    }

    /// <summary>Reads a logical child.</summary>
    /// <param name="value">Child value.</param>
    /// <returns>Type declaration.</returns>
    /// <exception cref="ArgumentException">The child is not a logical type.</exception>
    private static string Child(object? value) => value is SqlLogicalType type ? type.Name : throw new ArgumentException("A child must be a TYPE value.", nameof(value));

    /// <summary>Reads an integer parameter.</summary>
    /// <param name="value">Parameter value.</param>
    /// <returns>Invariant integer text.</returns>
    /// <exception cref="ArgumentException">The parameter is not an integer.</exception>
    private static string Integer(object? value) => value is int or long
        ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!
        : throw new ArgumentException("Type parameters must be integers.", nameof(value));
}
