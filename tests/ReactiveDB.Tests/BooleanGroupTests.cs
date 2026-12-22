// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Boolean group keys and reductions in all SQL execution modes.</summary>
public sealed class BooleanGroupTests
{
    /// <summary>Groups nullable Boolean keys and reduces independent Boolean and numeric values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SingleBooleanKey_UsesBooleanValuesAndNullGroup()
    {
        var database = await CreateAsync();
        const string sql = "SELECT b, COUNT(*) AS rows, COUNT(b) AS present, MIN(x) AS lowest, MAX(x) AS highest, "
            + "MIN(v) AS min_v, MAX(v) AS max_v FROM t GROUP BY b";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(
        [
            "b=Boolean:True;rows=Int64:3;present=Int64:3;lowest=Boolean:False;highest=Boolean:True;min_v=Int32:-4;max_v=Int32:20;",
            "b=Boolean:False;rows=Int64:3;present=Int64:3;lowest=Boolean:False;highest=Boolean:True;min_v=Int32:5;max_v=Int32:7;",
            "b=:;rows=Int64:2;present=Int64:0;lowest=Boolean:False;highest=Boolean:True;min_v=Int32:3;max_v=Int32:3;",
        ]);
    }

    /// <summary>Retains Boolean identity and nulls alongside text, integer and double group keys.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MixedKeys_PreserveBooleanValuesAndReductions()
    {
        var database = await CreateAsync();
        const string sql = "SELECT b, s, k, d, COUNT(*) AS rows, COUNT(x) AS present, MIN(x) AS lowest, MAX(x) AS highest "
            + "FROM t GROUP BY b, s, k, d";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(
        [
            "b=Boolean:True;s=String:x;k=Int32:1;d=Double:1.5;rows=Int64:2;present=Int64:2;lowest=Boolean:False;highest=Boolean:True;",
            "b=Boolean:False;s=String:x;k=Int32:1;d=Double:1.5;rows=Int64:2;present=Int64:1;lowest=Boolean:False;highest=Boolean:False;",
            "b=Boolean:False;s=:;k=Int32:2;d=:;rows=Int64:1;present=Int64:1;lowest=Boolean:True;highest=Boolean:True;",
            "b=:;s=String:x;k=Int32:1;d=Double:1.5;rows=Int64:2;present=Int64:2;lowest=Boolean:False;highest=Boolean:True;",
            "b=Boolean:True;s=:;k=:;d=:;rows=Int64:1;present=Int64:0;lowest=:;highest=:;",
        ]);
    }

    /// <summary>Retains nullable Boolean group state across complete batches and a partial tail.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BooleanGroups_AcrossBatches()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (b BOOLEAN, x BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN TRUE WHEN i % 3 = 1 THEN FALSE ELSE NULL END, "
            + "CASE WHEN i % 2 = 0 THEN TRUE ELSE FALSE END FROM range(5001) r(i)",
            CancellationToken.None);
        const string sql = "SELECT b, COUNT(*) AS rows, COUNT(x) AS present, MIN(x) AS lowest, MAX(x) AS highest FROM t GROUP BY b";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(
        [
            "b=Boolean:True;rows=Int64:1667;present=Int64:1667;lowest=Boolean:False;highest=Boolean:True;",
            "b=Boolean:False;rows=Int64:1667;present=Int64:1667;lowest=Boolean:False;highest=Boolean:True;",
            "b=:;rows=Int64:1667;present=Int64:1667;lowest=Boolean:False;highest=Boolean:True;",
        ]);
    }

    /// <summary>Creates rows with Boolean, text, integer and floating-point group keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (b BOOLEAN, x BOOLEAN, s VARCHAR, k INTEGER, d DOUBLE, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (TRUE, TRUE, 'x', 1, 1.5, 10), (TRUE, FALSE, 'x', 1, 1.5, 20), "
            + "(FALSE, NULL, 'x', 1, 1.5, 5), (FALSE, TRUE, NULL, 2, NULL, NULL), "
            + "(NULL, FALSE, 'x', 1, 1.5, 3), (NULL, TRUE, 'x', 1, 1.5, NULL), "
            + "(TRUE, NULL, NULL, NULL, NULL, -4), (FALSE, FALSE, 'x', 1, 1.5, 7)",
            CancellationToken.None);
        return database;
    }
}
