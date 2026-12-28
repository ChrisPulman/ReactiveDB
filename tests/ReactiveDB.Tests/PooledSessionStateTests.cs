// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that returning a pooled connection removes borrower-owned SQL state.</summary>
public sealed class PooledSessionStateTests
{
    /// <summary>Line containing a rejected field.</summary>
    private const int RejectedLine = 2;

    /// <summary>Simultaneous borrowers.</summary>
    private const int Borrowers = 2;

    /// <summary>Fixture answer.</summary>
    private const long Answer = 42L;

    /// <summary>Fixture original value.</summary>
    private const long OriginalValue = 7L;

    /// <summary>Fixture prepared value.</summary>
    private const long PreparedValue = 10L;

    /// <summary>Fixture temporary value.</summary>
    private const long TemporaryValue = 11L;

    /// <summary>Fixture rebound value.</summary>
    private const long ReboundValue = 12L;

    /// <summary>Fixture seed.</summary>
    private const double Seed = 0.25D;

    /// <summary>Fixture other seed.</summary>
    private const double OtherSeed = 0.5D;

    /// <summary>Fixture column.</summary>
    private const string Column = "value";

    /// <summary>Fixture rejects.</summary>
    private const string Rejects = "SELECT * FROM reactivedb_rejects()";

    /// <summary>Fixture schema.</summary>
    private const string Schema = "SELECT current_schema() AS value";

    /// <summary>Fixture attach.</summary>
    private const string Attach = "ATTACH ':memory:' AS scratch";

    /// <summary>Fixture time zone query.</summary>
    private const string TimeZoneQuery = "SELECT current_setting('timezone') AS value";

    /// <summary>Fixture variable.</summary>
    private const string Variable = "SELECT getvariable('answer') AS value";

    /// <summary>Fixture random query.</summary>
    private const string RandomQuery = "SELECT random() AS value";

    /// <summary>Settings reset without replacing settings on the application database.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_Settings_RestoresDefaults(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET timezone='Asia/Kolkata'", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync("SET timezone='America/New_York'", token);
            _ = await lease.ExecuteSqlAsync("SET memory_limit='128MB'", token);
            await Assert.That(await ValueAsync(lease, TimeZoneQuery, token)).IsEqualTo("America/New_York");
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(await ValueAsync(next, TimeZoneQuery, token)).IsEqualTo("UTC");
        await Assert.That(await ValueAsync(next, "SELECT current_setting('memory_limit') AS value", token)).IsEqualTo(long.MaxValue);
        var direct = await database.Current.QuerySql(TimeZoneQuery, token).SingleAsync(token);
        await Assert.That(direct[Column]).IsEqualTo("Asia/Kolkata");
    }

    /// <summary>Variables do not survive a return or overwrite the application's variables.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_Variables_RemovesBorrowerValues(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET VARIABLE answer=7", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync("SET VARIABLE answer=42", token);
            await Assert.That(await NumberAsync(lease, Variable, token)).IsEqualTo(Answer);
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(await ValueAsync(next, Variable, token)).IsNull();
        var direct = await database.Current.QuerySql(Variable, token).SingleAsync(token);
        await Assert.That(Convert.ToInt64(direct[Column], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(OriginalValue);
    }

    /// <summary>A returned random stream is replaced while independent streams keep their positions.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_RandomSeed_ReplacesBorrowerStream(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        SqlConnectionRandom previous;
        await using (var lease = await pool.RentAsync(token))
        {
            previous = lease.SessionState;
            _ = await ValueAsync(lease, "SELECT setseed(0.25) AS value", token);
            var expected = new SqlConnectionRandom();
            _ = expected.Seed(Seed);
            await Assert.That(await ValueAsync(lease, RandomQuery, token)).IsEqualTo(expected.Next());
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(ReferenceEquals(next.SessionState, previous)).IsFalse();
        _ = await ValueAsync(next, "SELECT setseed(0.25) AS value", token);
        var fresh = new SqlConnectionRandom();
        _ = fresh.Seed(Seed);
        await Assert.That(await ValueAsync(next, RandomQuery, token)).IsEqualTo(fresh.Next());
    }

    /// <summary>Log configuration, retained events and counters are fresh for each borrower.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_Diagnostics_ClearsEventsAndCounters(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync("SET logging_capacity=1", token);
            _ = await lease.ExecuteSqlAsync("SET enable_logging=true", token);
            _ = await ValueAsync(lease, "SELECT 1 AS value", token);
            _ = await ValueAsync(lease, "SELECT 2 AS value", token);
            await Assert.That(await lease.QuerySql("SELECT * FROM reactivedb_logs()", token).CountAsync(token)).IsEqualTo(1);
            var status = await lease.QuerySql("SELECT * FROM reactivedb_log_status()", token).SingleAsync(token);
            await Assert.That(Convert.ToInt64(status["dropped_events"], System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(0L);
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That((bool)(await ValueAsync(next, "SELECT current_setting('enable_logging') AS value", token))!).IsFalse();
        await Assert.That(await next.QuerySql("SELECT * FROM reactivedb_logs()", token).CountAsync(token)).IsEqualTo(0);
        var cleared = await next.QuerySql("SELECT * FROM reactivedb_log_status()", token).SingleAsync(token);
        await Assert.That(cleared["dropped_events"]).IsEqualTo(0L);
        await Assert.That(cleared["sink_failures"]).IsEqualTo(0L);
    }

    /// <summary>Stored CSV rejects are private to a borrower and removed on return.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_RejectStore_RemovesStoredRejects(CancellationToken token)
    {
        var database = new Database();
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using (var lease = await pool.RentAsync(token))
        {
            var options = new SqlFileOptions(["data.csv"], null, false, false, true, false, ',');
            var scan = lease.SessionState.Session.Rejects.BeginQuery().Begin("data.csv", options, ["id"], ["INTEGER"]);
            scan.Add(new(RejectedLine, 1, CsvRejectReason.Conversion), true);
            await Assert.That(await lease.QuerySql(Rejects, token).CountAsync(token)).IsEqualTo(1);
            await Assert.That(await database.Current.QuerySql(Rejects, token).CountAsync(token)).IsEqualTo(0);
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(await next.QuerySql(Rejects, token).CountAsync(token)).IsEqualTo(0);
        await Assert.That(await next.QuerySql("SELECT * FROM reactivedb_reject_scans()", token).CountAsync(token)).IsEqualTo(0);
    }

    /// <summary>Schema lookup returns to main without dropping shared schemas.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_SearchPath_RestoresMain(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync("SET search_path='reporting,main'", token);
            await Assert.That(await ValueAsync(lease, Schema, token)).IsEqualTo("reporting");
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(await ValueAsync(next, "SELECT current_setting('search_path') AS value", token)).IsEqualTo("main");
        _ = await next.ExecuteSqlAsync("SET search_path=reporting", token);
        await Assert.That(await ValueAsync(next, Schema, token)).IsEqualTo("reporting");
    }

    /// <summary>USE of an attached catalog does not affect the following borrower.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_Use_RestoresPrimaryCatalog(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync(Attach, token);
            _ = await lease.ExecuteSqlAsync("USE scratch", token);
            await Assert.That(await ValueAsync(lease, "SELECT current_database() AS value", token)).IsEqualTo("scratch");
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(await ValueAsync(next, "SELECT current_database() AS value", token)).IsEqualTo("reactivedb");
        await Assert.That(await ValueAsync(next, Schema, token)).IsEqualTo("main");
    }

    /// <summary>Attachments are detached before an idle session is made available again.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_Attachments_RemovesBorrowerCatalogs(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync(Attach, token);
            await Assert.That(lease.AttachedDatabases.Count).IsEqualTo(1);
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(next.AttachedDatabases).IsEmpty();
        _ = await next.ExecuteSqlAsync(Attach, token);
        await Assert.That(next.AttachedDatabases.Count).IsEqualTo(1);
    }

    /// <summary>Temporary tables are dropped while durable tables remain available.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Return_TemporaryTable_RemovesBorrowerDefinition(CancellationToken token) =>
        CheckTemporaryAsync("CREATE TEMP TABLE scratch(value INTEGER)", "CREATE TEMP TABLE scratch(value INTEGER)", token);

    /// <summary>Temporary views are dropped before the same name is reused.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Return_TemporaryView_RemovesBorrowerDefinition(CancellationToken token) =>
        CheckTemporaryAsync("CREATE TEMP VIEW scratch AS SELECT 42 AS value", "CREATE TEMP VIEW scratch AS SELECT 7 AS value", token);

    /// <summary>Temporary macros are dropped before the same name is reused.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Return_TemporaryMacro_RemovesBorrowerDefinition(CancellationToken token) =>
        CheckTemporaryAsync("CREATE TEMP MACRO scratch(x) AS x+42", "CREATE TEMP MACRO scratch(x) AS x+7", token);

    /// <summary>Named prepared statements are removed before the next borrower executes SQL.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_PreparedStatement_RemovesBorrowerTemplate(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync("PREPARE p(INTEGER) AS SELECT $1+$1 AS value", token);
            await Assert.That(await NumberAsync(lease, "EXECUTE p(21)", token)).IsEqualTo(Answer);
        }

        await using var next = await pool.RentAsync(token);
        await Assert.That(async () => await ValueAsync(next, "EXECUTE p(21)", token)).Throws<InvalidOperationException>();
        _ = await next.ExecuteSqlAsync("PREPARE p(INTEGER) AS SELECT $1 AS value", token);
        await Assert.That(await NumberAsync(next, "EXECUTE p(7)", token)).IsEqualTo(OriginalValue);
    }

    /// <summary>One borrower's return leaves another borrower's variables and parameters intact.</summary>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_OverlappingBorrowers_PreservesIndependentState(CancellationToken token)
    {
        await using var pool = new DatabaseConnectionPool(new Database(), Borrowers);
        await using var survivor = await pool.RentAsync(token);
        _ = await survivor.ExecuteSqlAsync("SET VARIABLE answer=7", token);
        _ = await survivor.ExecuteSqlAsync("PREPARE p(INTEGER) AS SELECT $1+getvariable('answer') AS value", token);
        _ = await ValueAsync(survivor, "SELECT setseed(0.5) AS value", token);
        var expected = new SqlConnectionRandom();
        _ = expected.Seed(OtherSeed);
        await using (var first = await pool.RentAsync(token))
        {
            _ = await first.ExecuteSqlAsync("SET VARIABLE answer=42", token);
            _ = await first.ExecuteSqlAsync("PREPARE p(INTEGER) AS SELECT $1 AS value", token);
            _ = await ValueAsync(first, "SELECT setseed(-0.5) AS value", token);
            await Assert.That(await NumberAsync(first, "EXECUTE p(42)", token)).IsEqualTo(Answer);
            await Assert.That(await NumberAsync(survivor, "EXECUTE p(3)", token)).IsEqualTo(PreparedValue);
            await Assert.That(await ValueAsync(survivor, RandomQuery, token)).IsEqualTo(expected.Next());
        }

        await using var replacement = await pool.RentAsync(token);
        await Assert.That(await ValueAsync(replacement, Variable, token)).IsNull();
        await Assert.That(await NumberAsync(survivor, "EXECUTE p(5)", token)).IsEqualTo(ReboundValue);
        await Assert.That(await NumberAsync(survivor, "EXECUTE p(3)", token)).IsEqualTo(PreparedValue);
        await Assert.That(await ValueAsync(survivor, RandomQuery, token)).IsEqualTo(expected.Next());
    }

    /// <summary>Returns a temporary definition and verifies that its name can be created again.</summary>
    /// <param name="create">First borrower's definition.</param>
    /// <param name="recreate">Following borrower's definition.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task CheckTemporaryAsync(string create, string recreate, CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE durable(value INTEGER)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO durable VALUES (11)", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using (var lease = await pool.RentAsync(token))
        {
            _ = await lease.ExecuteSqlAsync(create, token);
        }

        await using var next = await pool.RentAsync(token);
        _ = await next.ExecuteSqlAsync(recreate, token);
        await Assert.That(await NumberAsync(next, "SELECT value FROM durable", token)).IsEqualTo(TemporaryValue);
    }

    /// <summary>Reads one scalar from an exclusively owned lease.</summary>
    /// <param name="lease">Connection lease.</param>
    /// <param name="sql">Single-row query with a value column.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>The scalar value.</returns>
    private static async Task<object?> ValueAsync(PooledDatabaseConnection lease, string sql, CancellationToken token) =>
        (await lease.QuerySql(sql, token).SingleAsync(token))[Column];

    /// <summary>Reads an integral SQL scalar independent of its declared integer width.</summary>
    /// <param name="lease">Connection lease.</param>
    /// <param name="sql">Single-row query with a value column.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>The integral scalar value.</returns>
    private static async Task<long> NumberAsync(PooledDatabaseConnection lease, string sql, CancellationToken token) =>
        Convert.ToInt64(await ValueAsync(lease, sql, token), System.Globalization.CultureInfo.InvariantCulture);
}
