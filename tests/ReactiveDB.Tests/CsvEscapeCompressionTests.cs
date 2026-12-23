// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks custom CSV escaping through compressed and rooted queries.</summary>
public sealed class CsvEscapeCompressionTests
{
    /// <summary>Maximum decoded bytes for the compressed query.</summary>
    private const int DecodedLimit = 16_384;

    /// <summary>Expected number of records.</summary>
    private const int RowCount = 3;

    /// <summary>Text containing both the quote and escape characters.</summary>
    private const string QuotedValue = "say \"hi\"! end;z";

    /// <summary>Text containing a record separator inside a quoted field.</summary>
    private const string MultilineValue = "line\nbreak";

    /// <summary>Output field containing fixture text.</summary>
    private const string Note = "note";

    /// <summary>SQL COPY escapes a custom dialect that both rooted and compressed readers can query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompressedQueryReadsCopyEscapes()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, note VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, 'say \"hi\"! end;z'), (2, 'line' || chr(10) || 'break'), (3, NULL)");
        const string export = "COPY (SELECT id, note FROM src ORDER BY id) TO 'dialect.csv' (FORMAT csv, HEADER true, DELIMITER ';', QUOTE '\"', ESCAPE '!')";
        await Assert.That(await root.ExecuteAsync(export)).IsEqualTo((long)RowCount);
        var text = await File.ReadAllTextAsync(root.Combine("dialect.csv"));
        await Assert.That(text).Contains("say !\"hi!\"!! end;z");

        const string rooted = "SELECT id, note FROM read_csv('dialect.csv', header=true, delim=';', quote='\"', escape='!', "
            + "columns={'id':'INTEGER','note':'VARCHAR'}) ORDER BY id";
        await CheckRowsAsync(await root.Database.QueryFilesSqlAsync(rooted, CancellationToken.None).ToArrayAsync());

        await using var compressed = new MemoryStream();
        await using (var encoder = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            await encoder.WriteAsync(Encoding.UTF8.GetBytes(text));
        }

        compressed.Position = 0;
        const string query = "SELECT id, note FROM read_csv_auto('input', header=true, delim=';', quote='\"', escape='!', "
            + "columns={'id':'INTEGER','note':'VARCHAR'}) ORDER BY id";
        var rows = await compressed.QueryCsvAutoAsync(QueryCompression.GZip, DecodedLimit, query, CancellationToken.None).ToArrayAsync();
        await CheckRowsAsync(rows);
        await Assert.That(compressed.CanRead).IsTrue();
    }

    /// <summary>Checks text, embedded newline and null after parsing.</summary>
    /// <param name="rows">Ordered query results.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Note]).IsEqualTo(QuotedValue);
        await Assert.That(rows[1][Note]).IsEqualTo(MultilineValue);
        await Assert.That(rows[RowCount - 1][Note]).IsNull();
    }
}
