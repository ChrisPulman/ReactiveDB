// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks styled temporal values in exported structured tables.</summary>
public sealed class ExcelTableExportTypedTests
{
    /// <summary>Generated structured table name.</summary>
    private const string TableName = "TemporalValues";

    /// <summary>Preserves temporal kinds, millisecond values and null rows in typed table reads.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TemporalValuesAndNullsRoundTrip()
    {
        var date = DateOnly.Parse("2024-02-29", CultureInfo.InvariantCulture);
        var time = TimeOnly.Parse("23:59:59.123", CultureInfo.InvariantCulture);
        var timestamp = DateTime.Parse("2024-02-29 12:34:56.789", CultureInfo.InvariantCulture);
        var duration = TimeSpan.Parse("2.03:04:05.678", CultureInfo.InvariantCulture);
        object?[][] input = [[date, time, timestamp, duration], [null, null, null, null]];
        ExcelWorksheet[] sheets =
        [
            new("Data", input.ToAsyncEnumerable()) { Table = new(TableName, ["Date", "Time", "Timestamp", "Elapsed"]) },
        ];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None);
        stream.Position = 0;
        var metadata = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(metadata.Count).IsEqualTo(1);
        await Assert.That(metadata[0].Name).IsEqualTo(TableName);
        await Assert.That(metadata[0].Reference).IsEqualTo("A1:D3");
        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadTableTypedAsync(stream, TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(input.Length);
        for (var row = 0; row < input.Length; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(input[row].Length);
            for (var column = 0; column < input[row].Length; column++)
            {
                await Assert.That(actual[row][column]).IsEqualTo(input[row][column]);
            }
        }

        const int timestampColumn = 2;
        await Assert.That(((DateTime)actual[0][timestampColumn]!).Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
