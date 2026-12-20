// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Scalar subquery assignment cardinality and handle semantics.</summary>
public sealed class SqlVariableSubqueryTests
{
    /// <summary>Fixture table definition.</summary>
    private const string CreateReadings = "CREATE TABLE readings (value INTEGER)";

    /// <summary>Scalar assignment statement.</summary>
    private const string AssignReading = "SET VARIABLE x = (SELECT value FROM readings)";

    /// <summary>Prior session value.</summary>
    private const string Original = "original";

    /// <summary>In-memory row value.</summary>
    private const int DatabaseValue = 42;

    /// <summary>Staged row value.</summary>
    private const int StagedValue = 73;

    /// <summary>File row value.</summary>
    private const int FileValue = 19;

    /// <summary>Reads one row and maps an empty scalar result to null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DatabaseScalarAndEmpty()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateReadings, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO readings VALUES (42)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(AssignReading, CancellationToken.None);
        await Assert.That(await Read(database.Current)).IsEqualTo(DatabaseValue);
        _ = await database.ExecuteSqlAsync("SET VARIABLE x = (SELECT value FROM readings WHERE value = 0)", CancellationToken.None);
        await Assert.That(await Read(database.Current)).IsNull();
    }

    /// <summary>Invalid cardinality preserves the previous variable assignment.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidCardinalityPreservesVariable()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateReadings, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO readings VALUES (1), (2)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE x = 'original'", CancellationToken.None);
        await Assert.ThrowsAsync<FormatException>(async () => await database.ExecuteSqlAsync(AssignReading, CancellationToken.None));
        await Assert.That(await Read(database.Current)).IsEqualTo(Original);
        await Assert.ThrowsAsync<FormatException>(async () => await database.ExecuteSqlAsync("SET VARIABLE x = (SELECT 1 AS a, 2 AS b)", CancellationToken.None));
        await Assert.That(await Read(database.Current)).IsEqualTo(Original);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await database.ExecuteSqlAsync("SET VARIABLE x = (SELECT 3)", cancelled.Token));
        await Assert.That(await Read(database.Current)).IsEqualTo(Original);
    }

    /// <summary>A transaction scalar query observes its own staged rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TransactionSeesStagedRows()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateReadings, CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("INSERT INTO readings VALUES (73)", token);
                _ = await transaction.ExecuteSqlAsync(AssignReading, token);
                var result = await transaction.QuerySql("SELECT getvariable('x') AS value", token).SingleAsync(token);
                await Assert.That(result["value"]).IsEqualTo(StagedValue);
            },
            CancellationToken.None);
        await Assert.That(await Read(database.Current)).IsEqualTo(StagedValue);
    }

    /// <summary>A file-backed handle supports scalar reads and keeps variables session-local.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FileScalarAssignment()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "scalar.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync(CreateReadings, CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO readings VALUES (19)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync(AssignReading, CancellationToken.None);
                await Assert.That(await Read(database.Current)).IsEqualTo(FileValue);
                await Assert.ThrowsAsync<FormatException>(async () => await database.ExecuteSqlAsync("SET VARIABLE x = (SELECT value, value AS duplicate FROM readings)", CancellationToken.None));
                await Assert.That(await Read(database.Current)).IsEqualTo(FileValue);
                _ = await database.ExecuteSqlAsync("SET VARIABLE x = (SELECT value FROM readings WHERE value = 0)", CancellationToken.None);
                await Assert.That(await Read(database.Current)).IsNull();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await Read(reopened.Current)).IsNull();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Reads the assigned variable from its handle.</summary>
    /// <param name="snapshot">Handle snapshot.</param>
    /// <returns>Variable value.</returns>
    private static async Task<object?> Read(DatabaseSnapshot snapshot)
    {
        var row = await snapshot.QuerySql("SELECT getvariable('x') AS value", CancellationToken.None).SingleAsync();
        return row["value"];
    }
}
