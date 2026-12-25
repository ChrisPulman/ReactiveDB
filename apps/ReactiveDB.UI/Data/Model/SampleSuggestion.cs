// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Selects sensible values for columns by their names, types and conditions.</summary>
internal static class SampleSuggestion
{
    /// <summary>Percent of rows without a value for columns that allow it.</summary>
    private const int UsualEmptyShare = 10;

    /// <summary>Texts by parts of column names, in the order of the search.</summary>
    private static readonly (string Part, SampleRule Rule)[] Texts =
    [
        ("mail", new(SampleKind.Email)),
        ("first", new(SampleKind.FirstName)),
        ("last", new(SampleKind.LastName)),
        ("surname", new(SampleKind.LastName)),
        ("company", new(SampleKind.Company)),
        ("supplier", new(SampleKind.Company)),
        ("vendor", new(SampleKind.Company)),
        ("city", new(SampleKind.City)),
        ("town", new(SampleKind.City)),
        ("country", new(SampleKind.Country)),
        ("street", new(SampleKind.Street)),
        ("address", new(SampleKind.Street)),
        ("phone", new(SampleKind.Phone)),
        ("mobile", new(SampleKind.Phone)),
        ("currency", new(SampleKind.Choice, "EUR, USD, GBP")),
        ("status", new(SampleKind.Choice, "new, active, closed")),
        ("state", new(SampleKind.Choice, "new, active, closed")),
        ("gender", new(SampleKind.Choice, "female, male, other")),
        ("person", new(SampleKind.FullName)),
        ("author", new(SampleKind.FullName)),
        ("contact", new(SampleKind.FullName)),
        ("user", new(SampleKind.FullName)),
    ];

    /// <summary>Tables whose names belong to people.</summary>
    private static readonly string[] People = ["customer", "client", "people", "person", "user", "employee", "staff", "contact", "member", "author", "patient", "student", "driver", "player"];

    /// <summary>Ranges by parts of column names, in the order of the search.</summary>
    private static readonly (string Part, decimal First, decimal Last)[] Numbers =
    [
        ("price", 1, 500),
        ("amount", 1, 500),
        ("total", 1, 1000),
        ("cost", 1, 500),
        ("salary", 25_000, 120_000),
        ("quantity", 1, 20),
        ("qty", 1, 20),
        ("count", 1, 100),
        ("stock", 0, 500),
        ("age", 18, 90),
        ("year", 1990, 2026),
        ("rating", 1, 5),
        ("score", 0, 100),
        ("percent", 0, 100),
        ("discount", 0, 50),
        ("latitude", -90, 90),
        ("longitude", -180, 180),
        ("weight", 1, 200),
    ];

    /// <summary>Selects the first rule of a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="today">Present day.</param>
    /// <returns>The rule.</returns>
    internal static SampleRule Select(TableModel table, SampleColumn column, DateOnly today)
    {
        if (column.IsAutomatic)
        {
            return new(SampleKind.Default);
        }

        var share = column.IsRequired || column.IsUnique ? 0 : UsualEmptyShare;
        if (column.Reference is not null)
        {
            return column.Parents.Count == 0 && !column.IsRequired ? new(SampleKind.Empty) : new(SampleKind.Reference, EmptyShare: share);
        }

        var limits = SampleLimits.Read(table, column.Column);
        var rule = (limits.Choices ?? column.Values) is { } choices ? new(SampleKind.Choice, SampleRange.Join(choices)) : OfType(table, column, limits, today);
        return rule with { EmptyShare = rule.Kind is SampleKind.Empty ? 0 : share };
    }

    /// <summary>Selects a rule by the type of a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="limits">Allowed values.</param>
    /// <param name="today">Present day.</param>
    /// <returns>The rule.</returns>
    private static SampleRule OfType(TableModel table, SampleColumn column, SampleLimits limits, DateOnly today) => column.Shape.Family switch
    {
        TypeFamily.Text => OfText(table, column),
        TypeFamily.Integer when column.IsUnique => new(SampleKind.Sequence, column.Next.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Real => OfNumber(column, limits),
        TypeFamily.Boolean => new(SampleKind.Boolean),
        TypeFamily.Date or TypeFamily.Timestamp or TypeFamily.Instant => OfDate(column.Column.Name, today),
        TypeFamily.Time => new(SampleKind.Time),
        TypeFamily.Identifier or TypeFamily.Binary => new(SampleKind.Identifier),
        TypeFamily.Json => column.IsRequired ? new(SampleKind.Choice, "{}") : new(SampleKind.Empty),
        _ => column.IsRequired ? new(SampleKind.Choice) : new(SampleKind.Empty),
    };

    /// <summary>Selects a kind of text.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>The rule.</returns>
    private static SampleRule OfText(TableModel table, SampleColumn column)
    {
        var name = column.Column.Name;
        foreach (var (part, rule) in Texts)
        {
            if (name.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                return rule;
            }
        }

        var isPerson = name.Contains("name", StringComparison.OrdinalIgnoreCase) && Array.Exists(People, part => table.Item.Name.Contains(part, StringComparison.OrdinalIgnoreCase));
        return new(isPerson ? SampleKind.FullName : SampleKind.Words);
    }

    /// <summary>Selects a range of numbers that the type and the conditions allow.</summary>
    /// <param name="column">Column.</param>
    /// <param name="limits">Allowed values.</param>
    /// <returns>The rule.</returns>
    private static SampleRule OfNumber(SampleColumn column, SampleLimits limits)
    {
        const int usualLast = 1000;
        const int decimalBase = 10;
        const int largestDigits = 9;
        const int byteBits = 8;
        var (first, last) = (1M, (decimal)usualLast);
        var index = Array.FindIndex(Numbers, range => column.Column.Name.Contains(range.Part, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            (_, first, last) = Numbers[index];
        }

        // Small types and exact numbers with few digits hold less than the usual range.
        var digits = column.Shape.Family is TypeFamily.Decimal ? Math.Clamp(column.Shape.Size - Math.Min(column.Shape.Scale, column.Shape.Size), 0, largestDigits) : largestDigits;
        var most = column.Shape is { Family: TypeFamily.Integer, Size: <= byteBits } ? sbyte.MaxValue : (decimal)Math.Pow(decimalBase, digits) - 1;
        last = Math.Min(Math.Min(last, most), limits.Last ?? decimal.MaxValue);
        first = Math.Max(Math.Min(first, last), limits.First ?? decimal.MinValue);
        return new(SampleKind.Number, SampleRange.Write(first, last < first ? Math.Min(first + usualLast, limits.Last ?? decimal.MaxValue) : last));
    }

    /// <summary>Selects a range of dates.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="today">Present day.</param>
    /// <returns>The rule.</returns>
    private static SampleRule OfDate(string name, DateOnly today)
    {
        const int oldest = 80;
        const int youngest = 18;
        const int usualYears = 2;
        var isBirth = name.Contains("birth", StringComparison.OrdinalIgnoreCase) || name.Contains("born", StringComparison.OrdinalIgnoreCase);
        return new(SampleKind.Date, isBirth ? SampleRange.Write(today.AddYears(-oldest), today.AddYears(-youngest)) : SampleRange.Write(today.AddYears(-usualYears), today));
    }
}
