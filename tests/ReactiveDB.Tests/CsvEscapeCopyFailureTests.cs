// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV COPY escape validation and transactional failure behavior.</summary>
public sealed class CsvEscapeCopyFailureTests
{
    /// <summary>Creates the destination table.</summary>
    private const string Create = "CREATE TABLE t (id INTEGER PRIMARY KEY, memo VARCHAR)";

    /// <summary>Loads two CSV files using a distinct escape character.</summary>
    private const string Load = "COPY t FROM ['good.csv', 'bad.csv'] (FORMAT csv, HEADER true, ESCAPE '^')";

    /// <summary>Rejects malformed escapes without committing earlier records from either input file.</summary>
    /// <param name="field">Malformed quoted field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"bad^x\"")]
    [Arguments("\"bad^,x\"")]
    [Arguments("\"dangling^")]
    public async Task MalformedEscapeRollsBackCopy(string field)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Create);
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1, 'kept')");
        await File.WriteAllTextAsync(root.Combine("good.csv"), "id,memo\n2,first\n");
        await File.WriteAllTextAsync(root.Combine("bad.csv"), $"id,memo\n3,second\n4,{field}\n");
        var before = root.Database.Current;
        await Assert.That(async () => await root.ExecuteAsync(Load)).Throws<FormatException>();
        await Assert.That(root.Database.Current).IsSameReferenceAs(before);
        var rows = await root.Database.Current.QuerySql("SELECT id, memo FROM t", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["memo"]).IsEqualTo("kept");
    }

    /// <summary>Accepts a distinct escape before either the quote or the escape itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EscapedQuoteAndEscapeAreAccepted()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Create);
        await File.WriteAllTextAsync(root.Combine("valid.csv"), "id,memo\n1,\"a^\"b^^c\"\n");
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'valid.csv' (HEADER true, ESCAPE '^')")).IsEqualTo(1L);
        var row = await root.Database.Current.QuerySql("SELECT memo FROM t", CancellationToken.None).SingleAsync();
        await Assert.That(row["memo"]).IsEqualTo("a\"b^c");
    }

    /// <summary>Rejects non-CSV, invalid-width, conflicting and duplicate escape options.</summary>
    /// <param name="sql">Invalid COPY statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("COPY t FROM 'input.json' (ESCAPE '^')")]
    [Arguments("COPY t TO 'output.json' (ESCAPE '^')")]
    [Arguments("COPY t FROM 'input.parquet' (ESCAPE '^')")]
    [Arguments("COPY t TO 'output.parquet' (ESCAPE '^')")]
    [Arguments("COPY t FROM 'input.csv' (ESCAPE '')")]
    [Arguments("COPY t TO 'output.csv' (ESCAPE 'xy')")]
    [Arguments("COPY t TO 'output.csv' (ESCAPE '😀')")]
    [Arguments("COPY t FROM 'input.csv' (DELIMITER '^', ESCAPE '^')")]
    [Arguments("COPY t TO 'output.csv' (ESCAPE ',', DELIMITER ',')")]
    [Arguments("COPY t FROM 'input.csv' (ESCAPE '^', ESCAPE '!')")]
    [Arguments("COPY t TO 'output.csv' (ESCAPE '^', ESCAPE '!')")]
    public async Task InvalidOptionsFailBeforeFileAccess(string sql)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Create);
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<FormatException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }
}
