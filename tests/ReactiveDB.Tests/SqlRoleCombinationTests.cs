// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks role boundaries across pooling, execution strategies and trusted links.</summary>
public sealed class SqlRoleCombinationTests
{
    /// <summary>Restricted principal.</summary>
    private const string Reader = "reader";

    /// <summary>Table privilege grant.</summary>
    private const string GrantEntries = "GRANT SELECT ON TABLE entries TO reader";

    /// <summary>Table privilege revocation.</summary>
    private const string RevokeEntries = "REVOKE SELECT ON TABLE entries FROM reader";

    /// <summary>Invokes the borrower-owned prepared query.</summary>
    private const string ExecuteBorrowed = "EXECUTE borrowed";

    /// <summary>Number of seeded rows.</summary>
    private const int InitialRows = 2;

    /// <summary>Finite budget forcing retained operators to spill.</summary>
    private const long MemoryBytes = 262_144;

    /// <summary>Generous bounded temporary storage allowance.</summary>
    private const long SpillBytes = 64_000_000;

    /// <summary>Sum of the seeded identifiers.</summary>
    private const long InitialTotal = 3L;

    /// <summary>Query whose reduction supports multiple workers.</summary>
    private const string Aggregate = "SELECT COUNT(*) AS n, SUM(id) AS total FROM entries";

    /// <summary>Seed statements, with security commands dispatched individually.</summary>
    private static readonly string[] SetupStatements =
    [
        "CREATE TABLE entries (id INTEGER)",
        "INSERT INTO entries VALUES (1), (2)",
        "CREATE ROLE reader",
        "GRANT CONNECT ON DATABASE reactivedb TO reader",
        "GRANT USAGE ON SCHEMA main TO reader",
        "GRANT EXECUTE ON FUNCTION count TO reader",
        "GRANT EXECUTE ON FUNCTION sum TO reader",
    ];

    /// <summary>Pool reset keeps immutable identities separate and observes committed revocations.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PoolReturn_PreservesPrincipalAndRechecksGrants(CancellationToken token)
    {
        var database = await CreateAsync(token);
        await using var ownerPool = new DatabaseConnectionPool(database, 1);
        await using var readerPool = new DatabaseConnectionPool(database, 1, Reader);
        await using (var owner = await ownerPool.RentAsync(token))
        await using (var reader = await readerPool.RentAsync(token))
        {
            await Assert.That(await owner.QuerySql(Aggregate, token).CountAsync(token)).IsEqualTo(1);
            await Assert.That(async () => await reader.QuerySql(Aggregate, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
            _ = await owner.ExecuteSqlAsync(GrantEntries, token);
            _ = await reader.ExecuteSqlAsync("PREPARE borrowed AS SELECT id FROM entries", token);
            await Assert.That(await reader.QuerySql(ExecuteBorrowed, token).CountAsync(token)).IsEqualTo(InitialRows);
        }

        _ = await database.ExecuteSqlAsync(RevokeEntries, token);
        await using var nextReader = await readerPool.RentAsync(token);
        await using var nextOwner = await ownerPool.RentAsync(token);
        await Assert.That(async () => await nextReader.QuerySql(Aggregate, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        await Assert.That(await nextReader.QuerySql("SELECT * FROM information_schema.tables WHERE table_name = 'entries'", token).CountAsync(token)).IsEqualTo(0);
        await Assert.That(await nextOwner.QuerySql(Aggregate, token).CountAsync(token)).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(async () => await nextReader.QuerySql(ExecuteBorrowed, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        _ = await nextReader.ExecuteSqlAsync("PREPARE borrowed AS SELECT id FROM entries", token);
        await Assert.That(await nextReader.QuerySql(ExecuteBorrowed, token).CountAsync(token)).IsEqualTo(InitialRows);
    }

    /// <summary>Parallel reductions honor table grants while structured plans remain owner-only.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParallelAggregate_RestrictedAccessAndOwnerJsonStayIndependent(CancellationToken token)
    {
        var database = await CreateAsync(token);
        var reader = database.OpenSqlSession(Reader);
        _ = await database.ExecuteSqlAsync("SET aggregate_workers = 4", token);
        const string Plan = $"EXPLAIN (ANALYZE, FORMAT JSON) {Aggregate}";
        await Assert.That(async () => await reader.QuerySql(Plan, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        var previous = SqlVectorization.Enabled;
        SqlVectorization.Enabled = true;
        try
        {
            var row = await reader.QuerySql(Aggregate, token).SingleAsync(token);
            await Assert.That(row["n"]).IsEqualTo((long)InitialRows);
            await Assert.That(Convert.ToInt64(row["total"], CultureInfo.InvariantCulture)).IsEqualTo(InitialTotal);
            await Assert.That(async () => await reader.QuerySql(Plan, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
            var plan = await database.Current.QuerySql(Plan, token).SingleAsync(token);
            var json = (string)plan[SqlExplainJsonFixture.Column]!;
            await Assert.That(SqlExplainJsonFixture.Violations(json)).IsEmpty();
            await Assert.That(json).Contains("parallel aggregate");
            await Assert.That(json).Contains("aggregate_workers");
            _ = await database.ExecuteSqlAsync(RevokeEntries, token);
            await Assert.That(async () => await reader.QuerySql(Aggregate, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
            await Assert.That(async () => await reader.QuerySql(Plan, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        }
        finally
        {
            SqlVectorization.Enabled = previous;
        }
    }

    /// <summary>Restricted grouped and joined queries retain results and release encrypted temporary files.</summary>
    /// <param name="sql">Retained query.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id, COUNT(*) AS n FROM entries GROUP BY id")]
    [Arguments("SELECT a.id, b.id AS other FROM entries a JOIN entries b ON a.id = b.id")]
    public async Task RestrictedQuery_EncryptedSpillPreservesRows(string sql, CancellationToken token)
    {
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("INSERT INTO entries SELECT i FROM range(2, 2000) r(i)", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(async () => await reader.QuerySql(sql, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        var expected = await reader.QuerySql(sql, token).ToArrayAsync(token);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 262144", token);
        using var resources = new SqlQueryResources(MemoryBytes, SpillBytes, protectSpill: true);
        using (var scope = new SqlStatementLimits.AccountScope(resources))
        {
            var actual = await reader.QuerySql(sql, token).ToArrayAsync(token);
            await Assert.That(SqlSpillFixture.Render(actual)).IsEqualTo(SqlSpillFixture.Render(expected));
        }

        await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That(resources.PeakMemoryReservedBytes).IsLessThanOrEqualTo(MemoryBytes);
        await SqlSpillFixture.ReleasedAsync(resources);
        _ = await database.ExecuteSqlAsync(RevokeEntries, token);
        await Assert.That(async () => await reader.QuerySql(sql, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Certificate allowlists authorize host-owned operations independently of SQL session roles.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseLink_HostAllowlistDoesNotGrantRestrictedSessionAccess(CancellationToken token)
    {
        var database = await CreateAsync(token);
        var reader = database.OpenSqlSession(Reader);
        using var certificates = new DatabaseLinkTests.Certificates(TimeProvider.System);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = Aggregate },
            new Dictionary<string, string>(),
            static (_, operation, _) => ValueTask.FromResult(operation == "read"));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var accepted = await listener.AcceptTcpClientAsync(token);
        var serving = endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, token);
        await using (var client = await DatabaseLinkClient.ConnectAsync(socket.GetStream(), "localhost", certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, token))
        {
            await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", token))).IsEqualTo("[{\"n\":2,\"total\":3}]");
            await Assert.That(async () => await reader.QuerySql(Aggregate, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
            _ = await database.ExecuteSqlAsync(GrantEntries, token);
            await Assert.That(await reader.QuerySql(Aggregate, token).CountAsync(token)).IsEqualTo(1);
            _ = await database.ExecuteSqlAsync(RevokeEntries, token);
            await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", token))).IsEqualTo("[{\"n\":2,\"total\":3}]");
            await Assert.That(async () => await reader.QuerySql(Aggregate, token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
            await Assert.That(async () => await client.ExecuteAsync("missing", token)).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(async () => await serving).Throws<EndOfStreamException>();
    }

    /// <summary>Seeds a role with connection and schema access but no table grant.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Seeded database.</returns>
    private static async Task<Database> CreateAsync(CancellationToken token)
    {
        var database = new Database();
        foreach (var statement in SetupStatements)
        {
            _ = await database.ExecuteSqlAsync(statement, token);
        }

        return database;
    }
}
