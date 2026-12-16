// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises declared array lengths in scalar and persistent SQL operations.</summary>
public sealed class FixedArrayTests
{
    /// <summary>Expected second coordinate.</summary>
    private const int Two = 2;

    /// <summary>Converts leaf values and enforces the outermost dimension last.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedDimensions()
    {
        const string sql = "SELECT CAST(['1','2'] AS INTEGER[2])[2], ([1,2]::INTEGER[2])[2], "
            + "CAST([[1,2],[1,2],[1,2]] AS INT[2][3])[3][2], "
            + "CAST([[],[2]] AS INT[][2])[2][1], CAST([[1,2],NULL] AS INT[2][])[2], "
            + "CAST([NULL] AS INT[1])[1], CAST(NULL AS INT[2]), TRY_CAST([1] AS INT[2]), "
            + "TRY_CAST(['1','x'] AS INT[2])[2], CAST([[1,2]] AS INT[2][])[1][2]";
        await GroupingAssertions.CheckAsync(sql, [[Two, Two, Two, Two, null, null, null, null, null, Two]]);
    }

    /// <summary>Rejects mismatched lengths and malformed dimensions.</summary>
    /// <param name="expression">Invalid cast.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1]::INT[2]")]
    [Arguments("CAST([1,2] AS INT[1])")]
    [Arguments("CAST([[1],[2]] AS INT[2][2])")]
    [Arguments("CAST([1] AS INT[0])")]
    [Arguments("CAST([1] AS INT[-1])")]
    [Arguments("CAST([1] AS INT[1.5])")]
    [Arguments("CAST([1] AS INT[4294967296])")]
    [Arguments("CAST([1] AS INT[2147483647])")]
    [Arguments("CAST([1] AS INT[abc])")]
    [Arguments("CAST(['bad'] AS INT[1])")]
    public async Task InvalidCast(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Invalid writes preserve the original snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AtomicWrite()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE samples (v INTEGER[2] NOT NULL)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES ([1,2])", token);
        var before = database.Current;
        foreach (var sql in new[] { "INSERT INTO samples VALUES ([2,3]),([1])", "UPDATE samples SET v = [1,2,3]", "ALTER TABLE samples ALTER COLUMN v TYPE INTEGER[3]" })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
            await Assert.That(database.Current).IsSameReferenceAs(before);
        }
    }

    /// <summary>Checks malformed and overly deep dimensions at definition time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDeclaration()
    {
        const int excessive = 33;
        var database = new Database();
        var nested = string.Concat(Enumerable.Repeat("[1]", excessive));
        foreach (var shape in new[] { "[0]", "[4294967296]", "[-1]", "[abc]", nested })
        {
            var sql = $"CREATE TABLE invalid (v INTEGER{shape})";
            await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        }
    }

    /// <summary>Replay and checkpoint restoration preserve nested lengths and nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DurableShape()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "arrays.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE points (v INTEGER[2][], weights DECIMAL(8,2)[2])", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO points VALUES ([[1,2],NULL],[1.25,NULL])", token);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replayed);
                await replayed.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks values, schema and length enforcement after opening a file.</summary>
    /// <param name="database">Reopened file.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        var columns = await database.Current.QuerySql("DESCRIBE points", token).ToArrayAsync();
        await Assert.That(columns[0]["column_type"]).IsEqualTo("INTEGER[2][]");
        await Assert.That(columns[1]["column_type"]).IsEqualTo("DECIMAL(8,2)[2]");
        const string query = "SELECT v[1][2] AS y, v[2] AS missing, weights[1] AS weight, weights[2] AS absent FROM points";
        var row = await database.Current.QuerySql(query, token).SingleAsync();
        const decimal weight = 1.25M;
        await Assert.That(row["y"]).IsEqualTo(Two);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["weight"]).IsEqualTo(weight);
        await Assert.That(row["absent"]).IsNull();
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO points VALUES ([[1]],NULL)", token)).Throws<FormatException>();
    }
}
