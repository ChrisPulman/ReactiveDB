// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit file-query grants and deferred enumeration lifetimes.</summary>
public sealed class FileGrantTests
{
    /// <summary>Typed file query with stable integer decoding.</summary>
    private const string Query = "SELECT id FROM read_csv('input.csv', header=true, columns={'id':'INTEGER'})";

    /// <summary>Relative input filename.</summary>
    private const string Input = "input.csv";

    /// <summary>Initial CSV content.</summary>
    private const string Initial = "id\n1\n";

    /// <summary>Replacement CSV content.</summary>
    private const string Replacement = "id\n2\n";

    /// <summary>Replacement identifier.</summary>
    private const int ReplacementId = 2;

    /// <summary>Rejects schema drift introduced after enumeration has started.</summary>
    /// <param name="replacement">Second file with changed names or inferred value type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("renamed\n2\n")]
    [Arguments("id\nchanged_type\n")]
    public async Task GlobSchemaDriftAfterFirstRowIsRejected(string replacement)
    {
        using var root = new TransferRoot();
        const string firstFile = "first.csv";
        const string secondFile = "second.csv";
        await File.WriteAllTextAsync(root.Combine(firstFile), Initial);
        await File.WriteAllTextAsync(root.Combine(secondFile), Initial);
        const string sql = "SELECT * FROM read_csv('*.csv', header=true)";
        await using var enumerator = root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await File.WriteAllTextAsync(root.Combine(secondFile), replacement);
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Queries with independent statement and consumer tokens on a standalone snapshot.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StandaloneSnapshot()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        var snapshot = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var row = await snapshot.QueryFilesSqlAsync(Query, root.Path, statement.Token).SingleAsync(consumer.Token);
        await Assert.That(row["id"]).IsEqualTo(1);
    }

    /// <summary>Replays metadata and file rows under separate caller and binding tokens.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SeparateScanTokens()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        var options = SqlFileOptions.Parse("'input.csv', filename=true");
        var scan = new SqlFileScan(SqlFileAccess.Grant(root.Path)!, "read_csv", options, FileQueryOptions.Default);
        var data = await scan.BindAsync(statement.Token);
        var row = await data.Rows.SingleAsync(consumer.Token);
        await Assert.That(row[1]).IsEqualTo(Input);
    }

    /// <summary>Replays a bound CSV scan after partial enumeration across token combinations.</summary>
    /// <param name="metadata">Whether the file name is projected.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReopenAfterPartialRead(bool metadata)
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var path = root.Combine(Input);
        await File.WriteAllTextAsync(path, "id\n1\n2\n");
        var options = SqlFileOptions.Parse(metadata ? "'input.csv', filename=true" : "'input.csv'");
        var scan = new SqlFileScan(SqlFileAccess.Grant(root.Path)!, "read_csv", options, FileQueryOptions.Default);
        var data = await scan.BindAsync(statement.Token);
        foreach (var token in new[] { consumer.Token, statement.Token, CancellationToken.None })
        {
            await using (var cursor = data.Rows.GetAsyncEnumerator(token))
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await Assert.That(cursor.Current[0]).IsEqualTo(1L);
            }

            var rows = await data.Rows.ToArrayAsync(token);
            const int expected = 2;
            await Assert.That(rows.Length).IsEqualTo(expected);
            await Assert.That(rows[1][0]).IsEqualTo((long)expected);
        }

        await using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }

    /// <summary>Registered application functions remain available in a file projection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExtensionProjection()
    {
        using var root = new TransferRoot();
        var function = ApplicationScalarFunction.Create<int, int>("app_twice", static value => value + value);
        var database = new Database([new("business", "1.0.0", [function])]) { FileTransferRoot = root.Path };
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        _ = await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        var sql = Query.Replace("SELECT id", "SELECT app_twice(id) AS twice", StringComparison.Ordinal);
        var row = await database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        const int expected = 2;
        await Assert.That(row["twice"]).IsEqualTo(expected);
    }

    /// <summary>An explicit snapshot file query requires a nonempty root grant.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SnapshotMissingRootIsRejected()
    {
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QueryFilesSqlAsync(Query, null!, CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await snapshot.QueryFilesSqlAsync(Query, string.Empty, CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>A query captures its grant while repeated enumeration reopens the file.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CapturesGrantAndReopensFileOnReplay()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        var database = root.Database;
        var query = database.QueryFilesSqlAsync(Query, CancellationToken.None);
        database.FileTransferRoot = null;
        var first = await query.SingleAsync();
        await Assert.That(first["id"]).IsEqualTo((object)1);
        await File.WriteAllTextAsync(root.Combine(Input), Replacement);
        var second = await query.SingleAsync();
        await Assert.That(second["id"]).IsEqualTo((object)ReplacementId);
    }

    /// <summary>Snapshot queries use an explicit grant and retain captured catalog rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SnapshotGrantCapturesCatalog()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        var database = root.Database;
        _ = await database.ExecuteSqlAsync("CREATE TABLE local_values (value INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO local_values VALUES (7)", CancellationToken.None);
        var snapshot = database.Current;
        const string sql = "SELECT f.id, t.value FROM read_csv('input.csv', header=true, columns={'id':'INTEGER'}) f CROSS JOIN local_values t";
        var query = snapshot.QueryFilesSqlAsync(sql, root.Path, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DELETE FROM local_values", CancellationToken.None);
        var row = await query.SingleAsync();
        const int capturedValue = 7;
        await Assert.That(row["value"]).IsEqualTo((object)capturedValue);
    }

    /// <summary>Ungranted access and queries without file calls fail explicitly.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingGrantAndOrdinaryQueryRemainDenied()
    {
        var database = new Database();
        await Assert.That(async () => await database.QueryFilesSqlAsync(Query, CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        await Assert.That(async () => await root.Database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT 1", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Cancellation and early enumerator disposal release file handles.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationAndEarlyDisposalReleaseInput()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(Query, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await using (var enumerator = root.Database.QueryFilesSqlAsync(Query, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        }

        await using var exclusive = new FileStream(root.Combine(Input), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }

    /// <summary>Durable database wrappers expose the same explicit file grant.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DatabaseFileUsesConfiguredRoot()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), Initial);
        await using var database = await DatabaseFile.OpenAsync(root.Combine("grant.dbrx"), new(), CancellationToken.None);
        database.FileTransferRoot = root.Path;
        var query = database.QueryFilesSqlAsync(Query, CancellationToken.None);
        database.FileTransferRoot = null;
        var row = await query.SingleAsync();
        await Assert.That(row["id"]).IsEqualTo((object)1);
    }
}
