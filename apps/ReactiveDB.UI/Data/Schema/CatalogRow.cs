// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads values from catalog rows whose types differ between sources.</summary>
internal static class CatalogRow
{
    /// <summary>Text that information schemas use for true.</summary>
    private const string Yes = "YES";

    /// <summary>Reads text.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The text, or null when the column is absent or empty of a value.</returns>
    internal static string? Text(IReadOnlyDictionary<string, object?> row, string name) => row.TryGetValue(name, out var value)
        ? value switch
        {
            null or DBNull => null,
            string text => text,
            _ => CellText.Format(value),
        }
        : null;

    /// <summary>Reads text that is always present.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The text, or an empty string.</returns>
    internal static string Required(IReadOnlyDictionary<string, object?> row, string name) => Text(row, name) ?? string.Empty;

    /// <summary>Reads a condition stored as a Boolean, a number or <c>YES</c>.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether it is true.</returns>
    internal static bool Flag(IReadOnlyDictionary<string, object?> row, string name) => row.GetValueOrDefault(name) switch
    {
        null or DBNull => false,
        bool flag => flag,
        string text => text.Equals(Yes, StringComparison.OrdinalIgnoreCase),
        IConvertible number => number.ToDecimal(CultureInfo.InvariantCulture) != decimal.Zero,
        _ => false,
    };

    /// <summary>Reads a whole number.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The number, or null when it is absent or does not fit.</returns>
    internal static long? Number(IReadOnlyDictionary<string, object?> row, string name) =>
        Large(row, name) is { } value && value >= long.MinValue && value <= long.MaxValue ? (long)value : null;

    /// <summary>Reads a whole number of any size.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The number, or null when it is absent.</returns>
    internal static Int128? Large(IReadOnlyDictionary<string, object?> row, string name) =>
        Text(row, name) is { } text && Int128.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Reads an ordered list of names.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The names.</returns>
    internal static string[] Names(IReadOnlyDictionary<string, object?> row, string name) =>
        row.GetValueOrDefault(name) is IEnumerable<object?> items ? Array.ConvertAll([.. items], static item => item?.ToString() ?? string.Empty) : [];
}
