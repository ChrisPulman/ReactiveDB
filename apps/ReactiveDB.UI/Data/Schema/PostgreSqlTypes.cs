// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Types of PostgreSQL.</summary>
internal static class PostgreSqlTypes
{
    /// <summary>Text type without a limit.</summary>
    internal const string Text = "text";

    /// <summary>Time type with an offset.</summary>
    internal const string OffsetTime = "time with time zone";

    /// <summary>Timestamp type.</summary>
    internal const string Timestamp = "timestamp without time zone";

    /// <summary>Timestamp type with a time zone.</summary>
    internal const string Instant = "timestamp with time zone";

    /// <summary>End of the name of an array type.</summary>
    private const string Array = "[]";

    /// <summary>Standard spelling of each alias.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = new Dictionary<string, string>
    {
        ["int2"] = "smallint",
        ["int"] = "integer",
        ["int4"] = "integer",
        ["int8"] = "bigint",
        ["float4"] = "real",
        ["float"] = "double precision",
        ["float8"] = "double precision",
        ["decimal"] = "numeric",
        ["bool"] = "boolean",
        ["varchar"] = "character varying",
        ["char"] = "character(1)",
        ["character"] = "character(1)",
        ["bpchar"] = "character",
        ["varbit"] = "bit varying",
        ["time"] = "time without time zone",
        ["timetz"] = OffsetTime,
        ["timestamp"] = Timestamp,
        ["timestamptz"] = Instant,
    }.ToFrozenDictionary();

    /// <summary>Types that have no equality or order.</summary>
    private static readonly FrozenSet<string> Incomparable = FrozenSet.Create(
        StringComparer.Ordinal,
        ["json", "xml", "point", "line", "lseg", "box", "path", "polygon", "circle", "bytea", "jsonpath", "xid"]);

    /// <summary>Types without a family whose values the driver reads as the server writes them.</summary>
    private static readonly FrozenSet<string> Readable = FrozenSet.Create(
        StringComparer.Ordinal,
        ["interval", "bit", "bit varying", "name", "oid", "tid", "inet", "cidr", "macaddr", OffsetTime, string.Empty]);

    /// <summary>Gets the common types, most useful first.</summary>
    internal static IReadOnlyList<string> Common { get; } =
    [
        "integer", "bigint", Text, "varchar(255)", "boolean", "numeric(18,2)", "date", "timestamp", "timestamptz", "double precision", "uuid", "jsonb", "smallint", "real", "time",
        "interval", "bytea", "json", "char(1)", "integer[]", "text[]", "inet", "xml",
    ];

    /// <summary>Compares two declared types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they are the same type.</returns>
    internal static bool Same(string left, string right) => Standard(left) == Standard(right);

    /// <summary>Resolves the aliases of a type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The standard name.</returns>
    internal static string Standard(string type)
    {
        var text = type.Trim();
        return text.EndsWith(Array, StringComparison.Ordinal) ? Standard(text[..^Array.Length]) + Array : TypeText.Parse(text, Aliases).ToString();
    }

    /// <summary>Reads the values that a type can hold.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TypeShape Shape(string type) => TypeShape.Of(TypeText.Parse(type, Aliases));

    /// <summary>Reports whether a type is an array.</summary>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsArray(string? type) => type?.TrimEnd().EndsWith(Array, StringComparison.Ordinal) == true;

    /// <summary>Reports whether the driver reads the values of a type as the server writes them. It does not know the types of users and extensions.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsReadable(string type) => IsArray(type)
        ? Shape(type.TrimEnd()[..^Array.Length]).Family is not TypeFamily.Other
        : Shape(type).Family is not TypeFamily.Other || Readable.Contains(TypeText.Parse(type, Aliases).Name);

    /// <summary>Reports whether values of a type can be compared and sorted.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether they need another type first.</returns>
    internal static bool IsComparable(string type) => !Incomparable.Contains(Standard(type)) || Shape(type).Family is TypeFamily.Binary;
}
