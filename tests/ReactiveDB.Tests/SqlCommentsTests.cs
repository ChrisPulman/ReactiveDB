// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL comment normalization.</summary>
public sealed class SqlCommentsTests
{
    /// <summary>Preserves quoted markers and token boundaries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Comments()
    {
        var row = await new Database().Current.QuerySql("/* outer /* inner */ end */ SELECT/* gap */v FROM (SELECT '--/*x*/' AS v) q -- tail", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo("--/*x*/");
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("/* start */ CREATE TABLE comments (id INTEGER)", token);
                _ = await tx.ExecuteSqlAsync("INSERT/* nested /* ok */ */ INTO comments VALUES (1)--done", token);
            },
            CancellationToken.None);
        await Assert.That((await db.Current.QuerySql("SELECT id FROM comments", CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1);
    }

    /// <summary>Exercises comment boundaries and quoted escapes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Boundaries()
    {
        foreach (var sql in new[] { string.Empty, "x", "'a''--b'", "\"a\"\"/*b\"", "'unfinished", "\"unfinished" })
        {
            await Assert.That(SqlComments.Normalize(sql)).IsEqualTo(sql);
        }

        await Assert.That(SqlComments.Normalize("a--x\r\nb")).IsEqualTo("a   \r\nb");
        await Assert.That(SqlComments.Normalize("a--x\nb")).IsEqualTo("a   \nb");
        await Assert.That(SqlComments.Normalize("a--x")).IsEqualTo("a   ");
        await Assert.That(SqlComments.Normalize("/*x\n/*y*/z*/a")).IsEqualTo("   \n        a");
        await Assert.That(static () => SqlComments.Normalize("/*")).Throws<FormatException>();
        await Assert.That(static () => SqlComments.Normalize("/*x")).Throws<FormatException>();
        await Assert.That(static () => SqlComments.Normalize(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Returns the original text only when no opener can occur.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FastPathAndOffsets()
    {
        foreach (var sql in new[] { string.Empty, "SELECT value", "SELECT a / b - 42", "-", "/", "a-b/c-", "a/b/", "'unfinished", "\"unfinished" })
        {
            await Assert.That(SqlComments.Normalize(sql)).IsSameReferenceAs(sql);
        }

        foreach (var sql in new[] { "'unfinished --", "\"unfinished /*", "'a''--b'", "\"a\"\"/*b\"" })
        {
            await Assert.That(SqlComments.Normalize(sql)).IsEqualTo(sql);
        }

        await Assert.That(SqlComments.Normalize("a-b/c--x\nend")).IsEqualTo("a-b/c   \nend");
        await Assert.That(SqlComments.Normalize("a-b/c/*x*/end")).IsEqualTo("a-b/c     end");
        await Assert.That(SqlComments.Normalize("'--'/*x*/z")).IsEqualTo("'--'     z");
        await Assert.That(SqlComments.Normalize("\"/*\"--x\nz")).IsEqualTo("\"/*\"   \nz");
    }
}
