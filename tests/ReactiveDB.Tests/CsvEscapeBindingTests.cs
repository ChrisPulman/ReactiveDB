// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks named CSV escape binding over a caller-owned stream reader.</summary>
public sealed class CsvEscapeBindingTests
{
    /// <summary>The escaped header after decoding.</summary>
    private const string Header = "na|me";

    /// <summary>The expected record count.</summary>
    private const int RowCount = 3;

    /// <summary>Custom escapes apply to quoted headers and payloads while unquoted null markers remain null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EscapeQuoteHeaderDelimiterAndNullMarker()
    {
        await using var stream = new MemoryStream("id;|na!|me|\n1;|alpha!|;beta|\n2;NA\n3;|bang!!value|\n"u8.ToArray());
        using var reader = new StreamReader(stream, Encoding.UTF8, false, leaveOpen: true);
        const string sql = "SELECT * FROM read_csv_auto('input',header=true,delim=';',quote='|',escape='!',nullstr='NA') ORDER BY id";
        var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Header]).IsEqualTo("alpha|;beta");
        await Assert.That(rows[1][Header]).IsNull();
        await Assert.That(rows[2][Header]).IsEqualTo("bang!value");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Malformed and duplicate SQL escape options fail during reader binding.</summary>
    /// <param name="options">Invalid escape option text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("escape='long'")]
    [Arguments("escape=';',delim=';'")]
    [Arguments("escape=42")]
    [Arguments("escape=NULL")]
    [Arguments("escape='!',escape='!'")]
    [Arguments("escape")]
    public async Task InvalidEscapeOptions(string options)
    {
        await using var stream = new MemoryStream("id;name\n1;value\n"u8.ToArray());
        using var reader = new StreamReader(stream, Encoding.UTF8, false, leaveOpen: true);
        var sql = $"SELECT * FROM read_csv_auto('input',header=true,delim=';',quote='|',{options})";
        await Assert.That(async () => await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
