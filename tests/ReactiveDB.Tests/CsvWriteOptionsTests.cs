// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks CSV output policy and encoding.</summary>
public sealed class CsvWriteOptionsTests
{
    /// <summary>Managed scalars share the temporal layouts of COPY.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsManagedValues()
    {
        await using var stream = new MemoryStream();
        var encoding = new UTF8Encoding(false, true);
        var date = DateOnly.ParseExact("2024-02-29", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        object?[][] rows = [[date, date.ToDateTime(TimeOnly.MinValue), null, "x"]];
        var count = await Csv.WriteValuesAsync(rows.ToAsyncEnumerable(), stream, CsvOptions.Default, encoding, "%d/%m/%Y", "%Y-%m-%d %H:%M:%S", CancellationToken.None);
        await Assert.That(count).IsEqualTo(1L);
        await Assert.That(encoding.GetString(stream.ToArray())).IsEqualTo("29/02/2024,2024-02-29 00:00:00,,x\n");
        _ = await Csv.WriteValuesAsync(rows.ToAsyncEnumerable(), Stream.Null, CsvOptions.Default, encoding, null, null, CancellationToken.None);
        await Assert.That(async () => await Csv.WriteValuesAsync(null!, Stream.Null, CsvOptions.Default, encoding, null, null, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Forced quotes preserve nulls and honor each supported terminator.</summary>
    /// <param name="newline">Record terminator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\n")]
    [Arguments("\r")]
    [Arguments("\r\n")]
    public async Task ForcedQuoting(string newline)
    {
        var options = new CsvOptions(',', '"', "NULL", '"', true, newline);
        await using var writer = new StringWriter();
        await Assert.That(options.ForceQuote).IsTrue();
        await Assert.That(options.NewLine).IsEqualTo(newline);
        await Assert.That(await Csv.WriteAsync(Rows(), writer, options, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(writer.ToString()).IsEqualTo($"\"plain\",NULL,\"NULL\",\"\",\"a\r\nb\"{newline}");
    }

    /// <summary>Stream output applies explicit encoding and retains ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EncodedStream()
    {
        await using var stream = new MemoryStream();
        var encoding = new UnicodeEncoding(false, false, true);
        await Assert.That(await Csv.WriteAsync(Rows(), stream, CsvOptions.Default, encoding, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(stream.CanWrite).IsTrue();
        await Assert.That(encoding.GetString(stream.ToArray())).IsEqualTo("plain,,NULL,\"\",\"a\r\nb\"\n");
        await Assert.That(static async () => await Csv.WriteAsync(Rows(), (Stream)null!, CsvOptions.Default, Encoding.UTF8, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Csv.WriteAsync(Rows(), Stream.Null, CsvOptions.Default, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Csv.WriteAsync(null!, Stream.Null, CsvOptions.Default, Encoding.UTF8, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Csv.WriteAsync(Rows(), Stream.Null, null!, Encoding.UTF8, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks the big-endian preamble and encoded data bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesBigEndian()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("COPY (SELECT 1 AS id) TO 'be.csv' (ENCODING 'UTF-16BE')");
        var bytes = await File.ReadAllBytesAsync(root.Combine("be.csv"));
        await Assert.That(Encoding.BigEndianUnicode.GetString(bytes)).IsEqualTo("\uFEFFid\n1\n");
    }

    /// <summary>Rejects unsupported terminators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidTerminators()
    {
        await Assert.That(static () => new CsvOptions(',', '"', string.Empty, '"', false, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new CsvOptions(',', '"', string.Empty, '"', false, "x")).Throws<ArgumentException>();
    }

    /// <summary>COPY shares quoting, encoding and temporal policy with the CSV serializer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopyOutputOptions()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(
            "COPY (SELECT DATE '2024-02-29' AS d, TIMESTAMP '2024-01-02 03:04:05' AS t, NULL AS n) TO 'out.csv' "
            + "(FORCE_QUOTE, NEWLINE '\r\n', DATEFORMAT '%d/%m/%Y', TIMESTAMPFORMAT '%Y%m%d %H%M%S', ENCODING 'utf-16')");
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out.csv"))).IsEqualTo("\"d\",\"t\",\"n\"\r\n\"29/02/2024\",\"20240102 030405\",\r\n");
    }

    /// <summary>Output settings reject unsupported values and incompatible formats.</summary>
    /// <param name="options">Invalid options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NEWLINE 'x'")]
    [Arguments("ENCODING 'unknown'")]
    [Arguments("FORMAT json, FORCE_QUOTE")]
    [Arguments("FORMAT json, DATEFORMAT 'yyyy'")]
    public async Task InvalidCopyOptions(string options)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.ExecuteAsync($"COPY (SELECT 1 AS id) TO 'out.csv' ({options})")).Throws<FormatException>();
        await Assert.That(File.Exists(root.Combine("out.csv"))).IsFalse();
    }

    /// <summary>Produces one record.</summary>
    /// <returns>Input row.</returns>
    private static async IAsyncEnumerable<string?[]> Rows()
    {
        await Task.CompletedTask;
        yield return ["plain", null, "NULL", string.Empty, "a\r\nb"];
    }
}
