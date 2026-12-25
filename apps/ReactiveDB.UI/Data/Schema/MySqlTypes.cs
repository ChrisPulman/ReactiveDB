// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Types of MySQL and MariaDB.</summary>
internal static class MySqlTypes
{
    /// <summary>Text type used to compare documents.</summary>
    internal const string Text = "longtext";

    /// <summary>Small number that also holds true and false.</summary>
    private const string Tiny = "tinyint";

    /// <summary>End of the name of a number without a sign.</summary>
    private const string Unsigned = " unsigned";

    /// <summary>Standard spelling of each alias.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = new Dictionary<string, string>
    {
        ["integer"] = "int",
        ["integer unsigned"] = "int unsigned",
        ["bool"] = "tinyint(1)",
        ["boolean"] = "tinyint(1)",
        ["dec"] = "decimal(10,0)",
        ["fixed"] = "decimal(10,0)",
        ["numeric"] = "decimal(10,0)",
        ["decimal"] = "decimal(10,0)",
        ["double precision"] = "double",
        ["real"] = "double",
        ["character"] = "char(1)",
        ["char"] = "char(1)",
        ["character varying"] = "varchar",
        ["binary"] = "binary(1)",
        ["bit"] = "bit(1)",
    }.ToFrozenDictionary();

    /// <summary>Types whose length only affects how clients display them.</summary>
    private static readonly FrozenSet<string> Displayed = FrozenSet.Create(StringComparer.Ordinal, [Tiny, "smallint", "mediumint", "int", "bigint", "year"]);

    /// <summary>Types that hold shapes.</summary>
    private static readonly FrozenSet<string> Shapes = FrozenSet.Create(
        StringComparer.Ordinal,
        ["geometry", "point", "linestring", "polygon", "multipoint", "multilinestring", "multipolygon", "geometrycollection", "geomcollection"]);

    /// <summary>Gets the common types, most useful first.</summary>
    internal static IReadOnlyList<string> Common { get; } =
    [
        "int", "bigint", "varchar(255)", "text", "boolean", "decimal(18,2)", "date", "datetime(6)", "timestamp", "double", "char(36)", "json", "smallint", "tinyint", "float", "time(6)",
        "blob", "longtext", "longblob", "varbinary(255)", "int unsigned", "bigint unsigned", "year", "enum('a','b')",
    ];

    /// <summary>Compares two declared types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they are the same type.</returns>
    internal static bool Same(string left, string right) => Standard(left) == Standard(right);

    /// <summary>Reports whether two types can be the two sides of a reference.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether MySQL accepts them.</returns>
    internal static bool Refers(string left, string right) => Shape(left).Refers(Shape(right)) && IsUnsigned(left) == IsUnsigned(right);

    /// <summary>Reads the values that a type can hold.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TypeShape Shape(string type) => TypeShape.Of(Standard(type));

    /// <summary>Reports whether a type holds shapes, which have no text and no order.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether it does.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsShape(string type) => Shapes.Contains(Standard(type).Name);

    /// <summary>Reports whether an index on the type needs a length.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether values can be longer than an index entry.</returns>
    internal static bool IsLong(string type)
    {
        var (name, length) = Standard(type);
        return length.Length == 0 && (name.EndsWith("text", StringComparison.Ordinal) || name.EndsWith("blob", StringComparison.Ordinal));
    }

    /// <summary>Resolves aliases and display lengths.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The separated type.</returns>
    private static TypeText Standard(string type)
    {
        var parsed = TypeText.Parse(type, Aliases);
        var name = IsUnsigned(parsed.Name) ? parsed.Name[..^Unsigned.Length] : parsed.Name;
        if (Displayed.Contains(name))
        {
            return parsed is { Name: Tiny, Arguments: "1" } ? parsed : parsed with { Arguments = string.Empty };
        }

        return parsed.Name is "decimal" && !parsed.Arguments.Contains(',', StringComparison.Ordinal) ? parsed with { Arguments = $"{parsed.Arguments},0" } : parsed;
    }

    /// <summary>Reports whether a type holds numbers without a sign.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether it does.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsUnsigned(string type) => type.EndsWith(Unsigned, StringComparison.OrdinalIgnoreCase);
}
