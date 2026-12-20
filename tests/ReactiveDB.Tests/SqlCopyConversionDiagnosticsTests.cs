// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>COPY conversion diagnostics identify the CSV location without exposing rejected values.</summary>
public sealed class SqlCopyConversionDiagnosticsTests
{
    /// <summary>Rejected private source value.</summary>
    private const string Secret = "private-source-value";

    /// <summary>Fixture source filename.</summary>
    private const string Input = "diagnostic.csv";

    /// <summary>Reports CSV records rather than physical lines and preserves statement rollback.</summary>
    /// <param name="header">Whether the first CSV record is a header.</param>
    /// <param name="record">Expected one-based failing record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, 3)]
    [Arguments(false, 2)]
    public async Task ReportsRecordAndTargetColumn(bool header, int record)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, memo VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1, 'kept')");
        var content = (header ? "memo,id\n" : string.Empty) + $"\"first\nrecord\",2\nignored,{Secret}\n";
        await File.WriteAllTextAsync(root.Combine(Input), content);
        var version = root.Database.Current.Version;
        var error = await Assert.That(async () => await root.ExecuteAsync($"COPY t (memo, id) FROM '{Input}' (HEADER {header})")).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo($"CSV record {record}, column 'id' cannot be converted to its declared type.");
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.ToString()).DoesNotContain(Secret);
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t")).IsEquivalentTo(["id=Int32:1;memo=String:kept;"]);
    }

    /// <summary>Applies the same safe location to different declared type converters.</summary>
    /// <param name="type">Declared SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER")]
    [Arguments("DATE")]
    [Arguments("DECIMAL(3,1)")]
    [Arguments("UUID")]
    [Arguments("BOOLEAN")]
    public async Task ReportsTypedConversionFailure(string type)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE t (value {type})");
        await File.WriteAllTextAsync(root.Combine(Input), $"value\n{Secret}\n");
        var error = await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM '{Input}'")).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("CSV record 2, column 'value' cannot be converted to its declared type.");
        await Assert.That(error.ToString()).DoesNotContain(Secret);
    }

    /// <summary>Retains existing JSON conversion diagnostics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeavesOtherFormatsUnchanged()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");
        await File.WriteAllTextAsync(root.Combine("diagnostic.json"), $"{{\"id\":\"{Secret}\"}}\n");
        var error = await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'diagnostic.json'")).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Invalid value for column 'id'.");
    }
}
