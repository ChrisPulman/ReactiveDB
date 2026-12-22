// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks isolation and strict option binding for whole-file readers.</summary>
public sealed class WholeFileIsolationTests
{
    /// <summary>Rejects parent path components before opening files.</summary>
    /// <param name="reader">Whole-file reader name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task TraversalIsRejected(string reader)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('../outside.txt')", CancellationToken.None).ToArrayAsync())
            .Throws<UnauthorizedAccessException>();
    }

    /// <summary>Rejects remote resources without attempting network access.</summary>
    /// <param name="reader">Whole-file reader name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task RemoteIsRejected(string reader)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('https://example.com/data.txt')", CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Rejects options even when their value disables optional filename output.</summary>
    /// <param name="options">Unsupported reader options.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("filename=false")]
    [Arguments("filename=true")]
    [Arguments("hive_partitioning=false")]
    [Arguments("union_by_name=false")]
    [Arguments("header=false")]
    public async Task OptionsAreRejected(string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.txt"), "payload", CancellationToken.None);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_text('data.txt', {options})", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Does not grant file access to the ordinary SQL entry point.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OrdinarySqlCannotReadFiles()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.txt"), "payload", CancellationToken.None);
        await Assert.That(async () => await root.Database.Current.QuerySql("SELECT * FROM read_text('data.txt')", CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Leaves quoted and commented reader names inert in ordinary SQL.</summary>
    /// <param name="sql">SQL with inert reader-like text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT 'read_text(''missing.txt'')' AS value")]
    [Arguments("SELECT 'read_blob(''missing.txt'')' AS value /* read_text('missing.txt') */")]
    [Arguments("SELECT 'ok' AS \"read_text('missing.txt')\"")]
    public async Task QuotedAndCommentedNamesRemainInert(string sql)
    {
        using var root = new TransferRoot();
        var rows = await root.Database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }
}
