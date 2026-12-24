// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares wide integer SQL sets with row execution, including nullable tuple keys.</summary>
public sealed class SqlIntegerWideIntegrationTests
{
    /// <summary>The number of output columns.</summary>
    private const int ColumnCount = 3;

    /// <summary>The two occurrences in the right input of the first tuple.</summary>
    private const int Two = 2;

    /// <summary>The left multiplicity of the first tuple.</summary>
    private const int Three = 3;

    /// <summary>The combined multiplicity of the first tuple.</summary>
    private const int Five = 5;

    /// <summary>Expected output names.</summary>
    private static readonly string[] Labels = ["x", "y", "z"];

    /// <summary>Checks whole-row equality, multiplicities, renamed outputs and reordered name binding.</summary>
    /// <param name="operation">The SQL set operator.</param>
    /// <param name="byName">Whether right columns must be aligned by name.</param>
    /// <param name="firstCount">Expected occurrences of the first tuple.</param>
    /// <param name="secondCount">Expected occurrences of the second tuple.</param>
    /// <param name="leftCount">Expected occurrences of the left-only tuple.</param>
    /// <param name="rightCount">Expected occurrences of the right-only tuple.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UNION", false, 1, 1, 1, 1)]
    [Arguments("UNION ALL", false, Five, Three, 1, Two)]
    [Arguments("INTERSECT", false, 1, 1, 0, 0)]
    [Arguments("INTERSECT ALL", false, Two, 1, 0, 0)]
    [Arguments("EXCEPT", false, 0, 0, 1, 0)]
    [Arguments("EXCEPT ALL", false, 1, 1, 1, 0)]
    [Arguments("UNION BY NAME", true, 1, 1, 1, 1)]
    [Arguments("UNION ALL BY NAME", true, Five, Three, 1, Two)]
    public async Task WideIntegerSetsMatchRowExecution(string operation, bool byName, int firstCount, int secondCount, int leftCount, int rightCount)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE left_values (a INTEGER, b INTEGER, c INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE right_values (d INTEGER, e INTEGER, f INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO left_values VALUES (1, 10, NULL), (1, 10, NULL), (1, 10, NULL), (NULL, 20, 2), (NULL, 20, 2), (1, NULL, 30)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO right_values VALUES (1, 10, NULL), (1, 10, NULL), (NULL, 20, 2), (1, 40, 4), (1, 40, 4)", CancellationToken.None);
        var rightProjection = byName ? "f AS z, d AS x, e AS y" : "d AS ignored_x, e AS ignored_y, f AS ignored_z";
        var sql = $"SELECT a AS x, b AS y, c AS z FROM left_values {operation} SELECT {rightProjection} FROM right_values";
        var previousEnabled = SqlVectorization.Enabled;
        try
        {
            SqlVectorization.Enabled = false;
            var expected = await ReadRowsAsync(database, sql);
            SqlVectorization.Enabled = true;
            var actual = await ReadRowsAsync(database, sql);
            await Assert.That(string.Join(';', actual)).IsEqualTo(string.Join(';', expected));
            await Assert.That(actual.Length).IsEqualTo(firstCount + secondCount + leftCount + rightCount);
            await Assert.That(actual.AsSpan().Count("1|10|NULL")).IsEqualTo(firstCount);
            await Assert.That(actual.AsSpan().Count("NULL|20|2")).IsEqualTo(secondCount);
            await Assert.That(actual.AsSpan().Count("1|NULL|30")).IsEqualTo(leftCount);
            await Assert.That(actual.AsSpan().Count("1|40|4")).IsEqualTo(rightCount);
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
        }
    }

    /// <summary>Reads typed SQL rows and canonicalizes their multiset without relying on set output order.</summary>
    /// <param name="database">The populated database.</param>
    /// <param name="sql">The set query.</param>
    /// <returns>Sorted tuple representations.</returns>
    private static async Task<string[]> ReadRowsAsync(Database database, string sql)
    {
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var values = new List<string>(rows.Length);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(ColumnCount);
            await Assert.That(row.ContainsKey("x")).IsTrue();
            await Assert.That(row.ContainsKey("y")).IsTrue();
            await Assert.That(row.ContainsKey("z")).IsTrue();
            foreach (var name in Labels)
            {
                await Assert.That(row[name] is null or int).IsTrue();
            }

            values.Add($"{row["x"] ?? "NULL"}|{row["y"] ?? "NULL"}|{row["z"] ?? "NULL"}");
        }

        values.Sort(StringComparer.Ordinal);
        return [.. values];
    }
}
