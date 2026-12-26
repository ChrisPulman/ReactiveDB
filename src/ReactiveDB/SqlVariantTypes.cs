// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Identifies frozen variant values and describes their immediate shape.</summary>
internal static class SqlVariantTypes
{
    /// <summary>Declaration that holds any supported value when the type depends on the row.</summary>
    internal const string Declaration = "VARIANT";

    /// <summary>Keeps the variant type when another alternative has any other type.</summary>
    /// <param name="left">First declaration, if known.</param>
    /// <param name="right">Second declaration, if known.</param>
    /// <returns>The variant declaration, or null when neither side is a variant.</returns>
    internal static string? Either(string? left, string? right) => left == Declaration || right == Declaration ? Declaration : null;

    /// <summary>Gets the SQL category of a frozen variant value.</summary>
    /// <param name="value">The frozen value.</param>
    /// <returns>The category name.</returns>
    /// <exception cref="FormatException">The value is not a supported variant value.</exception>
    internal static string Category(object? value) => value switch
    {
        null => "VARIANT_NULL",
        IReadOnlyDictionary<string, object?> => "OBJECT",
        IReadOnlyList<object?> => "ARRAY",
        sbyte => "INT8",
        short => "INT16",
        int => "INT32",
        long => "INT64",
        Int128 => "INT128",
        byte => "UINT8",
        ushort => "UINT16",
        uint => "UINT32",
        ulong => "UINT64",
        UInt128 => "UINT128",
        BigInteger => "BIGNUM",
        float => "FLOAT",
        double => "DOUBLE",
        decimal or ExactDecimal => "DECIMAL",
        string => "VARCHAR",
        bool => "BOOLEAN",
        ManagedGeometry or SqlUnavailableValue => SqlExtensionStorage.Geometry.Name,
        Blob => "BLOB",
        BitString => "BIT",
        SqlExtendedTemporal temporal => SqlVariantTemporal.Category(temporal),
        NanosecondTimestamp timestamp => timestamp.IsAdjustedToUtc ? "TIMESTAMPTZ_NS" : "TIMESTAMP_NS",
        DateOnly => "DATE",
        TimeOnly => "TIME",
        DateTime => "TIMESTAMP",
        DateTimeOffset => "TIMESTAMPTZ",
        TimeSpan => "INTERVAL",
        Guid => "UUID",
        _ => throw new FormatException("Unsupported variant value."),
    };

    /// <summary>Gets the category with the immediate object, array, or decimal detail.</summary>
    /// <param name="value">The frozen value.</param>
    /// <returns>The detailed type description.</returns>
    /// <exception cref="FormatException">The value is not a supported variant value.</exception>
    internal static string Detail(object? value) => value switch
    {
        IReadOnlyDictionary<string, object?> obj => $"OBJECT({string.Join(", ", obj.Keys)})",
        IReadOnlyList<object?> array => string.Create(CultureInfo.InvariantCulture, $"ARRAY({array.Count})"),
        decimal number => DecimalDetail(ExactDecimal.FromDecimal(number)),
        ExactDecimal number => DecimalDetail(number),
        _ => Category(value),
    };

    /// <summary>Formats the precision and scale of an exact decimal.</summary>
    /// <param name="value">The decimal value.</param>
    /// <returns>The detailed decimal type.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string DecimalDetail(ExactDecimal value) =>
        string.Create(CultureInfo.InvariantCulture, $"DECIMAL({value.Precision}, {value.Scale})");
}
