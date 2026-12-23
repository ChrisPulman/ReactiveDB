// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV null markers through rooted SQL file scans.</summary>
public sealed class FileDialectNullTests
{
    /// <summary>Unquoted markers become null while quoted markers and empty fields remain text.</summary>
    /// <param name="function">CSV table function.</param>
    /// <param name="declared">Whether the schema is explicitly declared.</param>
    /// <param name="marker">Null marker, including SQL quote escaping when required.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("read_csv", false, "NA")]
    [Arguments("read_csv_auto", false, "NA")]
    [Arguments("read_csv", true, "NA")]
    [Arguments("read_csv_auto", true, "NA")]
    [Arguments("read_csv", false, "N'A")]
    [Arguments("read_csv_auto", true, "N'A")]
    public async Task CustomMarkerPreservesQuotedAndEmptyFields(string function, bool declared, string marker)
    {
        using var root = new TransferRoot();
        var csv = $"id,value,amount\n1,{marker},{marker}\n2,\"{marker}\",4\n3,,5\n4,\"\",6\n5,\"N\"\"A\",7\n";
        await File.WriteAllTextAsync(root.Combine("nulls.csv"), csv);
        var schema = declared ? ", columns={'id':'INTEGER','value':'VARCHAR','amount':'INTEGER'}" : string.Empty;
        var literal = marker.Replace("'", "''", StringComparison.Ordinal);
        var sql = $"SELECT id, value, amount FROM {function}('nulls.csv', header=true, nullstr='{literal}'{schema}) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();

        const int expectedRows = 5;
        const int firstEmpty = 2;
        const int quotedEmpty = 3;
        const int escapedQuote = 4;
        const int amount = 4;
        const string valueColumn = "value";
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0][valueColumn]).IsNull();
        await Assert.That(rows[0]["amount"]).IsNull();
        await Assert.That(rows[1][valueColumn]).IsEqualTo(marker);
        await Assert.That(rows[1]["amount"]).IsEqualTo(declared ? (object)amount : (long)amount);
        await Assert.That(rows[firstEmpty][valueColumn]).IsEqualTo(string.Empty);
        await Assert.That(rows[quotedEmpty][valueColumn]).IsEqualTo(string.Empty);
        await Assert.That(rows[escapedQuote][valueColumn]).IsEqualTo("N\"A");
    }
}
