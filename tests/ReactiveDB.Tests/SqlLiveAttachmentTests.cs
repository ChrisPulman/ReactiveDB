// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit live capabilities, safe pushdown and transaction boundaries.</summary>
public sealed class SqlLiveAttachmentTests
{
    /// <summary>Granted remote table name.</summary>
    private const string TableName = "items";

    /// <summary>Text column in the live fixture.</summary>
    private const string ValueColumn = "value";

    /// <summary>Registered capability name.</summary>
    private const string SourceName = "source";

    /// <summary>Explicit read-only attachment command.</summary>
    private const string Attach = "ATTACH 'live:source' AS remote (READ_ONLY)";

    /// <summary>Row accepted by the residual predicate.</summary>
    private const int MatchingId = 2;

    /// <summary>Row rejected by the residual predicate.</summary>
    private const int OtherId = 3;

    /// <summary>Adapter selection for MySQL.</summary>
    private const int MySqlDialect = 2;

    /// <summary>Each adapter receives parameterized integer predicates while text filtering remains local.</summary>
    /// <param name="dialect">Explicit live adapter selection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task AttachReadsParameterizedLiveAdapter(int dialect)
    {
        var data = new DataTable();
        _ = data.Columns.Add("id", typeof(int));
        _ = data.Columns.Add(ValueColumn, typeof(string));
        _ = data.Rows.Add(MatchingId, "keep");
        _ = data.Rows.Add(OtherId, "discard");
        var provider = new RecordingConnection { Results = data };
        var remote = dialect switch
        {
            0 => SqliteLive.Connect(() => provider),
            1 => PostgreSqlLive.Connect(() => provider),
            MySqlDialect => MySqlLive.Connect(() => provider),
            _ => SqlServerLive.Connect(() => provider),
        };
        var function = RelationalSqlTable.Create([new("id", typeof(int)), new(ValueColumn, typeof(string))], (scan, token) => dialect switch
        {
            0 => SqliteLive.ScanAsync(remote, TableName, "main", scan, token),
            1 => PostgreSqlLive.ScanAsync(remote, TableName, "public", scan, token),
            MySqlDialect => MySqlLive.ScanAsync(remote, TableName, null, scan, token),
            _ => SqlServerLive.ScanAsync(remote, TableName, "dbo", scan, token),
        });
        await using var connection = new DatabaseConnection(new Database());
        await connection.RegisterLiveDatabaseAsync(SourceName, new([new(TableName, function)]), CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        var pending = connection.QuerySql("SELECT id FROM remote.items WHERE id >= 2 AND value = 'keep'", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DETACH remote", CancellationToken.None);
        var rows = await pending.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(MatchingId);
        await Assert.That(provider.Commands.Count).IsEqualTo(1);
        await Assert.That(provider.Commands[0].Parameters.Count).IsEqualTo(1);
        await Assert.That(provider.Commands[0].Parameters["@p0"].Value).IsEqualTo(MatchingId);
        await Assert.That(provider.Commands[0].CommandText.Contains("keep", StringComparison.Ordinal)).IsFalse();
        await Assert.That(provider.Disposed).IsTrue();
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        await Assert.That(async () => await connection.ExecuteSqlAsync("DELETE FROM remote.items", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("USE remote", CancellationToken.None);
        await Assert.That(async () => await connection.ExecuteSqlAsync("BEGIN", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("USE reactivedb", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DETACH remote", CancellationToken.None);
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }

    /// <summary>Capabilities require an explicit read-only mode and cannot fall through to filesystem paths.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AttachRejectsUnknownAndWritableCapabilities()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.ExecuteSqlAsync("ATTACH 'live:missing' AS remote (READ_ONLY)", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("ATTACH 'live:missing' AS remote", CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }

    /// <summary>All integer comparisons retain their local semantics and bind remote values.</summary>
    /// <param name="operation">SQL comparison.</param>
    /// <param name="expected">Whether the row matches the residual predicate.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("=", true)]
    [Arguments("<>", false)]
    [Arguments("!=", false)]
    [Arguments("<", false)]
    [Arguments("<=", true)]
    [Arguments(">", false)]
    [Arguments(">=", true)]
    [Arguments("= 2 OR id =", true)]
    public async Task ComparisonsKeepResidualSemantics(string operation, bool expected)
    {
        var data = new DataTable();
        _ = data.Columns.Add("id", typeof(long));
        _ = data.Rows.Add((long)MatchingId);
        var provider = new RecordingConnection { Results = data };
        var remote = SqliteLive.Connect(() => provider);
        var function = RelationalSqlTable.Create([new("id", typeof(long))], (scan, token) => SqliteLive.ScanAsync(remote, TableName, "main", scan, token));
        await using var connection = new DatabaseConnection(new Database());
        await connection.RegisterLiveDatabaseAsync(SourceName, new([new(TableName, function)]), CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE remote", CancellationToken.None);
        var rows = await connection.QuerySql($"SELECT id FROM items WHERE id {operation} 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected ? 1 : 0);
        await Assert.That(provider.Commands[0].Parameters.Count).IsEqualTo(operation.Contains("OR", StringComparison.Ordinal) ? 0 : 1);
    }

    /// <summary>Only declared integer filters are sent to the live adapter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LeavesTextFiltersForLocalEvaluation()
    {
        RelationalScan? observed = null;
        var function = RelationalSqlTable.Create(
            [new("id", typeof(int)), new(ValueColumn, typeof(string))],
            (scan, _) =>
            {
                observed = scan;
                IReadOnlyDictionary<string, object?>[] rows =
                [
                    new Dictionary<string, object?> { ["id"] = MatchingId, [ValueColumn] = "keep" },
                    new Dictionary<string, object?> { ["id"] = OtherId, [ValueColumn] = "discard" },
                ];
                return rows.ToAsyncEnumerable();
            });
        await using var connection = new DatabaseConnection(new Database());
        await connection.RegisterLiveDatabaseAsync(SourceName, new([new(TableName, function)]), CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        var rows = await connection.QuerySql("SELECT id FROM remote.items WHERE id >= 2 AND value = 'keep'", CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(MatchingId);
        await Assert.That(observed).IsNotNull();
        await Assert.That(observed!.Filters.Count).IsEqualTo(1);
        await Assert.That(observed.Filters[0].Column).IsEqualTo("id");
    }

    /// <summary>Registration preserves catalog state after duplicate or canceled grants.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RegistrationRejectsDuplicateAndCancellation()
    {
        await using var connection = new DatabaseConnection(new Database());
        var grant = new SqlLiveDatabase([]);
        await connection.RegisterLiveDatabaseAsync(SourceName, grant, CancellationToken.None);
        await Assert.That(async () => await connection.RegisterLiveDatabaseAsync(SourceName, grant, CancellationToken.None)).Throws<ArgumentException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await connection.RegisterLiveDatabaseAsync("other", grant, canceled.Token)).Throws<OperationCanceledException>();
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        await Assert.That(() => connection.QuerySql("SELECT * FROM remote.missing", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Readers requiring arguments cannot masquerade as attached tables.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GrantRejectsArgumentReaders()
    {
        var function = new ApplicationTableFunction("app_args", [typeof(int)], [new("id", typeof(int))], static (_, _) => throw new InvalidOperationException());
        await Assert.That(() => new SqlLiveDatabase([new(TableName, function)])).Throws<ArgumentException>();
    }

    /// <summary>Provider failures expose neither connection details nor nested provider exceptions.</summary>
    /// <param name="stage">Whether failure occurs during opening, reading or disposal.</param>
    /// <param name="cancellation">Whether the provider reports cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(0, true)]
    [Arguments(1, true)]
    [Arguments(2, true)]
    public async Task ProviderFailureRedactsConnectionDetails(int stage, bool cancellation)
    {
        const int disposeStage = 2;
        var failure = cancellation ? (Exception)new OperationCanceledException("Password=private;") : new InvalidOperationException("Password=private;");
        var function = RelationalSqlTable.Create([new("id", typeof(int))], (_, _) => stage == 0 ? throw failure : new FailingRows(stage == disposeStage, failure));
        await using var connection = new DatabaseConnection(new Database());
        await connection.RegisterLiveDatabaseAsync(SourceName, new([new(TableName, function)]), CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        var read = async () => await connection.QuerySql("SELECT * FROM remote.items", CancellationToken.None).ToArrayAsync();
        if (cancellation)
        {
            var error = await Assert.That(read).Throws<OperationCanceledException>();
            await Assert.That(error!.Message.Contains("private", StringComparison.Ordinal)).IsFalse();
            await Assert.That(error.InnerException).IsNull();
        }
        else
        {
            var error = await Assert.That(read).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).IsEqualTo("Live database reader failed.");
            await Assert.That(error.InnerException).IsNull();
        }
    }

    /// <summary>Provider sequence failing at a specific ownership boundary.</summary>
    /// <param name="onDispose">Whether only disposal fails.</param>
    /// <param name="failure">Secret-bearing provider diagnostic.</param>
    [System.Diagnostics.DebuggerDisplay("Failing live reader")]
    private sealed class FailingRows(bool onDispose, Exception failure) :
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>>,
        IAsyncEnumerator<IReadOnlyDictionary<string, object?>>
    {
        /// <inheritdoc/>
        public IReadOnlyDictionary<string, object?> Current => new Dictionary<string, object?> { ["id"] = MatchingId };

        /// <inheritdoc/>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken) => this;

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync() => onDispose ? ValueTask.FromResult(false) : ValueTask.FromException<bool>(failure);

        /// <inheritdoc/>
        public ValueTask DisposeAsync() => onDispose ? ValueTask.FromException(failure) : ValueTask.CompletedTask;
    }
}
