// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Types of SQL Server.</summary>
internal static class SqlServerTypes
{
    /// <summary>Text type without a limit.</summary>
    internal const string Text = "nvarchar(max)";

    /// <summary>Type of a column whose values have their own types.</summary>
    internal const string Any = "sql_variant";

    /// <summary>Older type of dates with a time.</summary>
    internal const string DateTime = "datetime";

    /// <summary>Older type of dates with a time, without seconds.</summary>
    internal const string SmallDateTime = "smalldatetime";

    /// <summary>Standard spelling of each alias.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = new Dictionary<string, string>
    {
        ["integer"] = "int",
        ["dec"] = "decimal(18,0)",
        ["decimal"] = "decimal(18,0)",
        ["numeric"] = "decimal(18,0)",
        ["float"] = "float(53)",
        ["double precision"] = "float(53)",
        ["float(24)"] = "real",
        ["character"] = "char",
        ["character varying"] = "varchar",
        ["national character"] = "nchar",
        ["national character varying"] = "nvarchar",
        ["char"] = "char(1)",
        ["nchar"] = "nchar(1)",
        ["varchar"] = "varchar(1)",
        ["nvarchar"] = "nvarchar(1)",
        ["binary"] = "binary(1)",
        ["varbinary"] = "varbinary(1)",
        ["datetime2"] = "datetime2(7)",
        ["datetimeoffset"] = "datetimeoffset(7)",
        ["time"] = "time(7)",
        ["timestamp"] = ColumnModel.RowVersion,
    }.ToFrozenDictionary();

    /// <summary>Types that have no equality or order.</summary>
    private static readonly FrozenSet<string> Incomparable = FrozenSet.Create(StringComparer.Ordinal, ["text", "ntext", "image", "xml", "json", "geography", "geometry"]);

    /// <summary>Gets the common types, most useful first.</summary>
    internal static IReadOnlyList<string> Common { get; } =
    [
        "int", "bigint", "nvarchar(255)", Text, "bit", "decimal(18,2)", "date", "datetime2", "datetimeoffset", "float", "uniqueidentifier", "varchar(255)", "smallint", "tinyint", "real",
        "time", "money", "nchar(10)", "varbinary(max)", "xml",
    ];

    /// <summary>Compares two declared types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they are the same type.</returns>
    internal static bool Same(string left, string right) => Standard(left) == Standard(right);

    /// <summary>Resolves the aliases of a type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The separated type.</returns>
    internal static TypeText Standard(string type)
    {
        var parsed = TypeText.Parse(type, Aliases);
        return parsed.Name is "decimal" && !parsed.Arguments.Contains(',', StringComparison.Ordinal) ? parsed with { Arguments = $"{parsed.Arguments},0" } : parsed;
    }

    /// <summary>Reads the values that a type can hold.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    internal static TypeShape Shape(string type)
    {
        var standard = Standard(type);
        return TypeShape.Of(standard.Name is "float" ? new("double", string.Empty) : standard);
    }

    /// <summary>Reports whether values of a type can be compared and sorted.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether they do not need another type first.</returns>
    internal static bool IsComparable(string type) => !Incomparable.Contains(Standard(type).Name);

    /// <summary>Reports whether a type holds only the characters of its code page.</summary>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>Whether national text would make an index useless.</returns>
    internal static bool IsNarrow(string? type) => type is not null && Standard(type).Name is ("varchar" or "char" or "text");
}
