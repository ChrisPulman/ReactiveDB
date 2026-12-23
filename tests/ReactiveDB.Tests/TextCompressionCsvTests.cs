// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit compression of CSV COPY files.</summary>
public sealed class TextCompressionCsvTests
{
    /// <summary>Round-trips a custom CSV dialect through a compressed file with a plain extension.</summary>
    /// <param name="codec">COPY compression option.</param>
    /// <param name="signature">Expected hexadecimal frame prefix.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("gzip", "1F8B")]
    [Arguments("zstd", "28B52FFD")]
    [Arguments("zstandard", "28B52FFD")]
    public async Task ExplicitCompressionRoundTripsCsv(string codec, string signature)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, value VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, '多;lang' || chr(10) || '雪'), (2,NULL), (3,'NA'), (4,'')");
        var options = $"(FORMAT csv, HEADER true, DELIMITER ';', NULL 'NA', COMPRESSION {codec})";
        const long count = 4;
        await Assert.That(await root.ExecuteAsync($"COPY src TO 'compressed.csv' {options}")).IsEqualTo(count);
        var bytes = await File.ReadAllBytesAsync(root.Combine("compressed.csv"));
        const int hexDigitsPerByte = 2;
        await Assert.That(Convert.ToHexString(bytes.AsSpan(0, signature.Length / hexDigitsPerByte))).IsEqualTo(signature);

        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, value VARCHAR)");
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM 'compressed.csv' {options}")).IsEqualTo(count);
        var rows = await root.Database.Current.QuerySql("SELECT value FROM dst ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int emptyIndex = 3;
        const int markerIndex = 2;
        const string valueColumn = "value";
        await Assert.That(rows.Length).IsEqualTo((int)count);
        await Assert.That(rows[0][valueColumn]).IsEqualTo("多;lang\n雪");
        await Assert.That(rows[1][valueColumn]).IsNull();
        await Assert.That(rows[markerIndex][valueColumn]).IsEqualTo("NA");
        await Assert.That(rows[emptyIndex][valueColumn]).IsEqualTo(string.Empty);
    }
}
