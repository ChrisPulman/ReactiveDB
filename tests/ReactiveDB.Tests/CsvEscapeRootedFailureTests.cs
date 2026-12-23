// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rooted file-query failures for explicit CSV escape dialects.</summary>
public sealed class CsvEscapeRootedFailureTests
{
    /// <summary>Rejects invalid escape widths, literal kinds, duplicates and delimiter collisions.</summary>
    /// <param name="options">Invalid dialect options.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("escape=''")]
    [Arguments("escape='ab'")]
    [Arguments("escape=1")]
    [Arguments("escape=NULL")]
    [Arguments("escape='x', ESCAPE='x'")]
    [Arguments("escape=',', delim=','")]
    [Arguments("escape=';', sep=';'")]
    [Arguments("escape='\n'")]
    public async Task InvalidEscapeOptionsFail(string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.csv"), "id,name\n1,ok\n", CancellationToken.None);
        var sql = $"SELECT * FROM read_csv('data.csv', header=true, {options})";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects CSV escape options on unrelated file readers.</summary>
    /// <param name="reader">Non-CSV reader.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_json")]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    [Arguments("read_parquet")]
    public async Task NonCsvReadersRejectEscape(string reader)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.json"), "[]", CancellationToken.None);
        var sql = $"SELECT * FROM {reader}('data.json', escape='!')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Keeps malformed escape sequences fatal even when row recovery is enabled.</summary>
    /// <param name="field">Malformed quoted field.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("\"unfinished!")]
    [Arguments("\"unfinished!\"")]
    public async Task MalformedEscapesCannotBeIgnored(string field)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("broken.csv"), $"id,name\n1,ok\n2,{field}", CancellationToken.None);
        const string sql = "SELECT * FROM read_csv('broken.csv', header=true, escape='!', ignore_errors=true)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
