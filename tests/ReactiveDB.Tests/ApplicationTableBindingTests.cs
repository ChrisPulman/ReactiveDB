// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application table call binding through public SQL syntax.</summary>
public sealed class ApplicationTableBindingTests
{
    /// <summary>The projected result column.</summary>
    private const string ValueColumn = "value";

    /// <summary>The first call's argument and result.</summary>
    private const int FirstValue = 1;

    /// <summary>The second call's argument and result.</summary>
    private const int SecondValue = 2;

    /// <summary>An ordinary table's independent value.</summary>
    private const int StoredValue = 99;

    /// <summary>Aliases and CTEs retain the application table's exposed columns.</summary>
    /// <param name="sql">Query containing an application table call.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT r.id AS value FROM APP_ROWS(1) AS r")]
    [Arguments("SELECT 1 AS value")]
    [Arguments("WITH readings AS (SELECT id FROM app_rows(1)) SELECT id AS value FROM readings")]
    public async Task AliasesAndCtesBind(string sql)
    {
        var database = await CreateAsync();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(FirstValue);
    }

    /// <summary>Separate calls in a self join retain independent arguments.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SelfJoinKeepsCallArgumentsSeparate()
    {
        var database = await CreateAsync();
        const string sql = "SELECT a.id AS first_value, b.id AS second_value FROM app_rows(1) a CROSS JOIN app_rows(2) b WHERE '__application_table_0' = '__application_table_0'";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first_value"]).IsEqualTo(FirstValue);
        await Assert.That(row["second_value"]).IsEqualTo(SecondValue);
    }

    /// <summary>Quoted text and ordinary tables with the function's name keep their own meaning.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task QuotedTextAndOrdinaryTableRemainIndependent()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteBatchAsync("CREATE TABLE app_rows (id INTEGER); INSERT INTO app_rows VALUES (99)", CancellationToken.None);
        var literal = await database.Current.QuerySql("SELECT 'app_rows(99)' AS text, id AS value FROM app_rows", CancellationToken.None).SingleAsync();
        await Assert.That(literal["text"]).IsEqualTo("app_rows(99)");
        await Assert.That(literal[ValueColumn]).IsEqualTo(StoredValue);
        const string quotedSql = "SELECT id AS value FROM app_rows WHERE 'FROM app_rows(99)' = 'FROM app_rows(99)'";
        var quoted = await database.Current.QuerySql(quotedSql, CancellationToken.None).SingleAsync();
        await Assert.That(quoted[ValueColumn]).IsEqualTo(StoredValue);
        var call = await database.Current.QuerySql("SELECT id AS value FROM app_rows(1)", CancellationToken.None).SingleAsync();
        await Assert.That(call[ValueColumn]).IsEqualTo(FirstValue);
    }

    /// <summary>Generated private bindings do not shadow a user table with the same candidate name.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PrivateBindingNameDoesNotShadowUserTable()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteBatchAsync("CREATE TABLE __application_table_0 (id INTEGER); INSERT INTO __application_table_0 VALUES (99)", CancellationToken.None);
        const string query = "SELECT a.id AS call_value, stored.id AS stored_value FROM app_rows(1) a CROSS JOIN __application_table_0 stored";
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["call_value"]).IsEqualTo(FirstValue);
        await Assert.That(row["stored_value"]).IsEqualTo(StoredValue);
    }

    /// <summary>Invalid arity, types and nonliteral arguments fail at SQL binding.</summary>
    /// <param name="sql">Invalid application table invocation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT * FROM app_rows()")]
    [Arguments("SELECT * FROM app_rows(1, 2)")]
    [Arguments("SELECT * FROM app_rows('text')")]
    [Arguments("SELECT * FROM app_rows(1 + 2)")]
    [Arguments("SELECT * FROM app_rows(missing)")]
    public async Task InvalidCallsFailBinding(string sql)
    {
        var database = await CreateAsync();
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates an activated application table registration.</summary>
    /// <returns>The database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var function = new ApplicationTableFunction("app_rows", [typeof(int)], [new ApplicationTableColumn("id", typeof(int))], ReadAsync);
        var extension = new ApplicationTableExtension("readings", "1.0.0", [function]);
        var database = new Database([], [extension]);
        _ = await database.ExecuteSqlAsync("LOAD readings", CancellationToken.None);
        return database;
    }

    /// <summary>Returns the call's argument as a single row.</summary>
    /// <param name="scan">Invocation arguments and advisory scan hints.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A single batch.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(ApplicationTableScan scan, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask;
        yield return new object?[][] { [scan.Arguments[0]] };
    }
}
