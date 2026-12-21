// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks migration of generated columns through named and projected snapshot reads.</summary>
public sealed class SqliteGeneratedMigrationTests
{
    /// <summary>Input table.</summary>
    private const string Table = "readings";

    /// <summary>Column count in the logical table and projection.</summary>
    private const int ColumnCount = 6;

    /// <summary>Number of source records.</summary>
    private const int RowCount = 2;

    /// <summary>First raw input.</summary>
    private const long RawValue = 10;

    /// <summary>Generated doubled value.</summary>
    private const long DoubledValue = 20;

    /// <summary>Generated total value.</summary>
    private const long TotalValue = 21;

    /// <summary>Reorders fields to exercise name-based projection mapping.</summary>
    private const string Projection = "SELECT total, stamp, tag, doubled, raw, id FROM sqlite_scan('input','readings') ORDER BY id";

    /// <summary>Destination keyed by the imported identifier.</summary>
    private static readonly TableDefinition<long, (long Id, long? Raw, long? Doubled, string Tag, string Stamp, long? Total)> Readings =
        new("readings", static row => row.Id);

    /// <summary>Both import routes preserve generated values, nulls and logical width.</summary>
    /// <param name="projected">Whether to import a reordered query projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportsGeneratedValues(bool projected)
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var options = new SqliteMigrationOptions { ExpectedRows = RowCount, ExpectedColumns = ColumnCount };
        var result = projected
            ? await SqliteMigration.ImportQueryAsync(database, source, Projection, Readings, ConvertRow, options, CancellationToken.None)
            : await SqliteMigration.ImportNamedAsync(database, source, Table, Readings, ConvertRow, options, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)RowCount);
        var rows = database.Current.Open(Readings).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(RowCount);
        var first = rows[1L];
        await Assert.That(first.Raw).IsEqualTo(RawValue);
        await Assert.That(first.Doubled).IsEqualTo(DoubledValue);
        await Assert.That(first.Tag).IsEqualTo("ab");
        await Assert.That(first.Stamp).IsEqualTo("AB:1");
        await Assert.That(first.Total).IsEqualTo(TotalValue);
        var second = rows[RowCount];
        await Assert.That(second.Raw).IsNull();
        await Assert.That(second.Doubled).IsNull();
        await Assert.That(second.Tag).IsEqualTo("xy");
        await Assert.That(second.Stamp).IsEqualTo("XY:2");
        await Assert.That(second.Total).IsNull();
    }

    /// <summary>Maps logical column names to a destination record.</summary>
    /// <param name="row">Named source row.</param>
    /// <returns>Converted record.</returns>
    private static (long Id, long? Raw, long? Doubled, string Tag, string Stamp, long? Total) ConvertRow(IReadOnlyDictionary<string, object?> row) =>
        (Convert.ToInt64(row["id"], CultureInfo.InvariantCulture), ToNullableInt64(row["raw"]), ToNullableInt64(row["doubled"]),
         (string)row["tag"]!, (string)row["stamp"]!, ToNullableInt64(row["total"]));

    /// <summary>Converts a non-null numeric value while preserving SQL null.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>Converted value or null.</returns>
    private static long? ToNullableInt64(object? value) => value is null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
}
