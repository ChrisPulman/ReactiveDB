// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicitly granted shell variables and denial outside their lifetime.</summary>
public sealed class SqlShellEnvironmentTests
{
    /// <summary>Expected Language literal.</summary>
    private const string Language = "en_GB";

    /// <summary>Only an explicit safe snapshot is visible, including case-insensitive and null values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExplicitSnapshot()
    {
        var variables = new Dictionary<string, string?> { ["LANG"] = Language, ["TZ"] = null };
        var scope = SqlShellEnvironment.Enable(variables);
        try
        {
            variables["LANG"] = "changed";
            var row = await new Database().Current.QuerySql("SELECT getenv('lang') AS a, getenv('TZ') AS b, getenv(NULL) AS c", CancellationToken.None).SingleAsync();
            await Assert.That(row["a"]).IsEqualTo(Language);
            await Assert.That(row["b"]).IsNull();
            await Assert.That(row["c"]).IsNull();
            await Assert.That(static () => SqlShellEnvironment.Read("PATH")).Throws<UnauthorizedAccessException>();
            await Assert.That(static () => SqlShellEnvironment.Read("AWS_SECRET_ACCESS_KEY")).Throws<UnauthorizedAccessException>();
            await Assert.That(static () => SqlShellEnvironment.Read(1)).Throws<FormatException>();
            using (SqlShellEnvironment.Enable(new Dictionary<string, string?> { ["LANG"] = "nested" }))
            {
                await Assert.That(SqlShellEnvironment.Read("LANG")).IsEqualTo("nested");
            }

            await Assert.That(SqlShellEnvironment.Read("LANG")).IsEqualTo(Language);
        }
        finally
        {
            scope.Dispose();
            scope.Dispose();
        }

        await Assert.That(static () => SqlShellEnvironment.Read("LANG")).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Secret names and malformed grants fail before publishing a capability.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidGrants()
    {
        await Assert.That(static () => SqlShellEnvironment.IsAllowed(null!)).Throws<ArgumentNullException>();
        await Assert.That(SqlShellEnvironment.IsAllowed("path")).IsTrue();
        await Assert.That(SqlShellEnvironment.IsAllowed("PASSWORD")).IsFalse();
        await Assert.That(static () => SqlShellEnvironment.Enable(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlShellEnvironment.Enable(new Dictionary<string, string?> { ["LANG"] = "safe", ["TOKEN"] = "secret" })).Throws<UnauthorizedAccessException>();
        await Assert.That(static () => SqlShellEnvironment.Enable(new Dictionary<string, string?> { ["LANG"] = "one", ["lang"] = "two" })).Throws<ArgumentException>();
        await Assert.That(static () => SqlShellEnvironment.Read(null)).Throws<UnauthorizedAccessException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT getenv()", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Attached catalogs resolve independently of the selected database and detached aliases fail.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AttachedBlocks()
    {
        var bare = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var result = await bare.QueryAttached("SELECT get_block_size('reactivedb') AS size", new([], bare), default).SingleAsync();
        await Assert.That(result["size"]).IsNull();
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE scratch", CancellationToken.None);
        var row = await connection.QuerySql("SELECT get_block_size('SCRATCH') AS a, get_block_size('reactivedb') AS b", CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsNull();
        await Assert.That(row["b"]).IsNull();
        await Assert.That(async () => await connection.QuerySql("SELECT get_block_size('missing')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        _ = await connection.ExecuteSqlAsync("USE reactivedb", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DETACH scratch", CancellationToken.None);
        await Assert.That(async () => await connection.QuerySql("SELECT get_block_size('scratch')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Storage follows the requested alias even when another catalog is selected.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AttachedFileBlocks()
    {
        var directory = Directory.CreateTempSubdirectory();
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "blocks.dbrx");
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", token);
                await file.CheckpointPagedAsync(token);
            }

            await using var connection = new DatabaseConnection(new Database(), directory.FullName);
            _ = await connection.ExecuteSqlAsync($"ATTACH '{path.Replace("'", "''", StringComparison.Ordinal)}' AS stored", token);
            var row = await connection.QuerySql("SELECT get_block_size('stored') AS a, get_block_size('reactivedb') AS b", token).SingleAsync();
            const long pageSize = 4096;
            await Assert.That(row["a"]).IsEqualTo(pageSize);
            await Assert.That(row["b"]).IsNull();
            _ = await connection.ExecuteSqlAsync("USE stored", token);
            var selected = await connection.QuerySql("SELECT get_block_size(current_database()) AS a, get_block_size('reactivedb') AS b", token).SingleAsync();
            await Assert.That(selected["a"]).IsEqualTo(pageSize);
            await Assert.That(selected["b"]).IsNull();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
