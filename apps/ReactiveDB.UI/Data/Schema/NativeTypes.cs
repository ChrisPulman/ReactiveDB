// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads and compares the declared types of the ReactiveDB engine.</summary>
internal static class NativeTypes
{
    /// <summary>Text type, the only one that accepts a length.</summary>
    internal const string Text = "VARCHAR";

    /// <summary>Marker of a list type.</summary>
    private const string ListSuffix = "[]";

    /// <summary>Spellings that the engine accepts in declarations but its public type parser does not.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CHAR"] = Text,
        ["INT16"] = "SMALLINT",
        ["INT32"] = "INTEGER",
        ["INT64"] = "BIGINT",
        ["INT128"] = "HUGEINT",
        ["UINT8"] = "UTINYINT",
        ["UINT16"] = "USMALLINT",
        ["UINT32"] = "UINTEGER",
        ["UINT64"] = "UBIGINT",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the types offered by forms, most common first.</summary>
    internal static IReadOnlyList<string> Common { get; } =
    [
        Text, "INTEGER", "BIGINT", "DECIMAL(18,2)", "DOUBLE", "BOOLEAN", "DATE", "TIMESTAMP", "TIMESTAMPTZ", "TIME", "UUID", "JSON", "BLOB", "SMALLINT", "TINYINT",
        "FLOAT", "HUGEINT", "BIGNUM", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "UHUGEINT", "INTERVAL", "TIMETZ", "TIMESTAMP_S", "TIMESTAMP_MS",
        "TIMESTAMP_NS", "BIT", "GEOMETRY", "VARIANT", "VARCHAR[]", "INTEGER[]", "DOUBLE[]", "STRUCT(name VARCHAR, value DOUBLE)", "MAP(VARCHAR, VARCHAR)",
        "UNION(number DOUBLE, text VARCHAR)",
    ];

    /// <summary>Reads a declared type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The parsed type.</returns>
    /// <exception cref="ArgumentException">The engine does not know the type.</exception>
    internal static SqlLogicalType Parse(string type) => TryParse(type) ?? throw new ArgumentException($"{type} is not a type. Choose one from the list, for example VARCHAR or DECIMAL(10,2).");

    /// <summary>Reads a declared type.</summary>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The parsed type, or null when it is unknown.</returns>
    internal static SqlLogicalType? TryParse(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return null;
        }

        try
        {
            return SqlLogicalType.Parse(Standard(type, out _));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Writes a type in the form that every statement of the engine accepts.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The SQL type.</returns>
    /// <exception cref="ArgumentException">The engine does not accept the type for a column.</exception>
    internal static string Declared(string type)
    {
        if (type.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("Field names in a type can contain only letters, digits and underscores.");
        }

        var parsed = Parse(type);
        if (parsed.Name is "NULL" or "SQLNULL" or "TYPE" || type.Contains("LIST(", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{type} cannot be the type of a column. Write a list as INTEGER[].");
        }

        return type.Trim()
            .Replace("TIMESTAMP WITH TIME ZONE", "TIMESTAMPTZ", StringComparison.OrdinalIgnoreCase)
            .Replace("TIME WITH TIME ZONE", "TIMETZ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Compares two declared types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they are the same type with the same lengths.</returns>
    internal static bool Same(string left, string right)
    {
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var first = TryParse(left);
        _ = Standard(left, out var firstLengths);
        _ = Standard(right, out var secondLengths);
        return first is not null && first.Equals(TryParse(right)) && firstLengths == secondLengths;
    }

    /// <summary>Reports whether two types can be the two sides of a reference. The engine ignores the length of text.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they match.</returns>
    internal static bool Refers(string left, string right) => TryParse(left) is { } first && first.Equals(TryParse(right));

    /// <summary>Reports whether a type holds other values.</summary>
    /// <param name="type">Parsed type.</param>
    /// <returns>Whether it is a list, structure, map or union.</returns>
    internal static bool IsNested(SqlLogicalType type) => type.Children.Count != 0;

    /// <summary>Reports whether a stored column can get a type in place. The engine changes other types only by copying the table.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether ALTER COLUMN accepts it.</returns>
    internal static bool ChangesInPlace(string type)
    {
        var parsed = Parse(type);
        return !IsNested(parsed) || (parsed.Name.EndsWith(ListSuffix, StringComparison.Ordinal) && !IsNested(parsed.Children[0]));
    }

    /// <summary>Reports whether values can change when a column gets another type.</summary>
    /// <param name="before">Stored type.</param>
    /// <param name="after">Requested type.</param>
    /// <returns>Whether stored values can be lost.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Loses(string before, string after) => Shape(before).Loses(Shape(after));

    /// <summary>Reads the values that a type can hold.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TypeShape Shape(string type) => TypeShape.Of(TypeText.Parse(TryParse(type)?.Name ?? type, FrozenDictionary<string, string>.Empty));

    /// <summary>Resolves aliases and removes the lengths of text.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="lengths">Removed lengths in order.</param>
    /// <returns>Text for the public type parser.</returns>
    private static string Standard(string type, out string lengths)
    {
        var result = new StringBuilder(type.Length);
        var removed = new StringBuilder();
        var isText = false;
        var length = 0;
        var tokens = new SqlTokens(type);
        while (tokens.MoveNext())
        {
            if (length != 0 || (isText && tokens.Is("(")))
            {
                length = tokens.Is(")") ? 0 : length + 1;
                _ = removed.Append(tokens.Current);
                isText = false;
                continue;
            }

            var word = tokens.Kind is SqlTokenKind.Word ? Aliases.GetValueOrDefault(tokens.Name, tokens.Name) : tokens.Current.ToString();
            isText = word.Equals(Text, StringComparison.OrdinalIgnoreCase);
            _ = result.Append(word).Append(' ');
        }

        lengths = removed.ToString();
        return result.ToString().TrimEnd();
    }
}
