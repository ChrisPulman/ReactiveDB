// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies typed bulk migration transaction boundaries using real SQLite snapshot bytes.</summary>
public sealed class SqliteMigrationTests
{
    /// <summary>Reference fixture BatchSize value.</summary>
    private const int BatchSize = 10;

    /// <summary>Reference fixture CountHighOffset value.</summary>
    private const int CountHighOffset = 515;

    /// <summary>Reference fixture TextColumn value.</summary>
    private const int TextColumn = 5;

    /// <summary>Reference fixture RootOffset value.</summary>
    private const int RootOffset = 512;

    /// <summary>Reference fixture LeafTableKind value.</summary>
    private const int LeafTableKind = 13;

    /// <summary>Reference fixture StoredDouble value.</summary>
    private const double StoredDouble = 3.25;

    /// <summary>Reference fixture CommittedBeforeCancellation value.</summary>
    private const int CommittedBeforeCancellation = 20;

    /// <summary>Reference fixture LastKey value.</summary>
    private const int LastKey = 70;

    /// <summary>Reference fixture SecondCommit value.</summary>
    private const int SecondCommit = 2;

    /// <summary>Reference fixture ContentHighOffset value.</summary>
    private const int ContentHighOffset = 517;

    /// <summary>Reference fixture CountLowOffset value.</summary>
    private const int CountLowOffset = 516;

    /// <summary>Reference fixture ContentLowOffset value.</summary>
    private const int ContentLowOffset = 518;

    /// <summary>Reference fixture PhysicalColumns value.</summary>
    private const int PhysicalColumns = 6;

    /// <summary>Reference fixture BlobLength value.</summary>
    private const int BlobLength = 1500;

    /// <summary>Reference fixture CancellationKey value.</summary>
    private const int CancellationKey = 25;

    /// <summary>Reference fixture BlobColumn value.</summary>
    private const int BlobColumn = 3;

    /// <summary>Reference fixture BatchCount value.</summary>
    private const int BatchCount = 8;

    /// <summary>Reference source row count.</summary>
    private const int RowCount = 71;

    /// <summary>Physical reference table name.</summary>
    private const string SourceTable = "sample";

    /// <summary>Typed key binding.</summary>
    private static readonly TableDefinition<long, long> Keys = new("keys", static row => row);

    /// <summary>Preserves physical nulls, empty strings, signed keys and blobs across bounded batches.</summary>
    /// <param name="atomic">Transaction mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TypedRows(bool atomic)
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var definition = new TableDefinition<long, SqliteRow>("readings", static row => row.RowId);
        var database = new Database();
        var result = await SqliteMigration.ImportAsync(
            database,
            source,
            SourceTable,
            definition,
            static row => row,
            new() { BatchRows = BatchSize, Atomic = atomic, ExpectedRows = RowCount, ExpectedColumns = PhysicalColumns },
            CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(RowCount);
        await Assert.That(result.Batches).IsEqualTo(BatchCount);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        await Assert.That(result.Version).IsEqualTo(atomic ? 1 : BatchCount);
        var rows = database.Current.Open(definition).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(RowCount);
        await Assert.That(rows[long.MinValue].Values[0]).IsNull();
        await Assert.That(rows[long.MinValue].Values[TextColumn]).IsEqualTo(string.Empty);
        await Assert.That(((byte[])rows[long.MinValue].Values[BlobColumn]!).Length).IsEqualTo(BlobLength);
        await Assert.That(rows[1].Values[1]).IsEqualTo(StoredDouble);
        await Assert.That((await source.ReadTableAsync(SourceTable, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(RowCount);
    }

    /// <summary>Conversion, width, count and duplicate-key failures roll back all atomic writes.</summary>
    /// <param name="failure">Validation to reject.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SecondCommit)]
    [Arguments(BlobColumn)]
    public async Task AtomicFailures(int failure)
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var options = new SqliteMigrationOptions { BatchRows = BatchSize, ExpectedRows = failure == 1 ? 0 : RowCount, ExpectedColumns = failure == SecondCommit ? 1 : PhysicalColumns };
        var failed = false;
        try
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                Keys,
                row =>
            {
                if (failure == 0 && row.RowId == CancellationKey)
                {
                    throw new FormatException("Unsupported conversion.");
                }

                return failure == BlobColumn ? 0L : row.RowId;
            },
                options,
                CancellationToken.None);
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException or InvalidOperationException)
        {
            failed = true;
        }

        await Assert.That(failed).IsTrue();
        await Assert.That(database.Current.Version).IsEqualTo(0);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
        {
            _ = database.Current.Open(Keys);
            return Task.CompletedTask;
        });
    }

    /// <summary>Cancellation aborts atomic mode and preserves only acknowledged chunks in batch mode.</summary>
    /// <param name="atomic">Transaction mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Cancellation(bool atomic)
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var database = new Database();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                Keys,
                row =>
            {
                if (row.RowId == CancellationKey)
                {
                    cancellation.Cancel();
                }

                return row.RowId;
            },
                new() { Atomic = atomic, BatchRows = BatchSize },
                cancellation.Token);
        });
        await Assert.That(database.Current.Version).IsEqualTo(atomic ? 0 : SecondCommit);
        if (!atomic)
        {
            await Assert.That(database.Current.Open(Keys).Current.Rows.Count).IsEqualTo(CommittedBeforeCancellation);
        }
    }

    /// <summary>Row reconciliation withholds the last chunk after earlier chunk publication.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PartialCountFailure()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                Keys,
                static row => row.RowId,
                new() { Atomic = false, BatchRows = BatchSize, ExpectedRows = 0 },
                CancellationToken.None);
        });
        await Assert.That(database.Current.Open(Keys).Current.Rows.Count).IsEqualTo(LastKey);
    }

    /// <summary>Append uses the existing schema and duplicate keys never overwrite existing rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AppendConflict()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Keys).InsertAsync([LastKey], token);
            },
            CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                Keys,
                static row => row.RowId,
                new() { Append = true, BatchRows = BatchSize },
                CancellationToken.None);
        });
        await Assert.That(database.Current.Version).IsEqualTo(1);
        await Assert.That(database.Current.Open(Keys).Current.Rows.Count).IsEqualTo(1);
    }

    /// <summary>Creates an empty table once and permits an empty append in either commit mode.</summary>
    /// <param name="atomic">Transaction mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EmptyTable(bool atomic)
    {
        var bytes = SqliteFixtureData.Utf8();
        bytes[RootOffset] = LeafTableKind;
        bytes[CountHighOffset] = 0;
        bytes[CountLowOffset] = 0;
        bytes[ContentHighOffset] = SecondCommit;
        bytes[ContentLowOffset] = 0;
        await using var stream = new MemoryStream(bytes);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var options = new SqliteMigrationOptions { Atomic = atomic, ExpectedRows = 0 };
        var result = await SqliteMigration.ImportAsync(
            database,
            source,
            SourceTable,
            Keys,
            static row => row.RowId,
            options,
            CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(0);
        await Assert.That(result.Batches).IsEqualTo(0);
        await Assert.That(result.Version).IsEqualTo(1);
        result = await SqliteMigration.ImportAsync(
            database,
            source,
            SourceTable,
            Keys,
            static row => row.RowId,
            options with { Append = true },
            CancellationToken.None);
        await Assert.That(result.Version).IsEqualTo(SecondCommit);
        await Assert.That(database.Current.Open(Keys).Current.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Rejects invalid transfer settings before publishing a destination table.</summary>
    /// <param name="invalid">Invalid option selector.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SecondCommit)]
    public async Task InvalidOptions(int invalid)
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var options = new SqliteMigrationOptions { BatchRows = invalid == 0 ? 0 : BatchSize, ExpectedRows = invalid == 1 ? -1 : null, ExpectedColumns = invalid == SecondCommit ? 0 : null };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                Keys,
                static row => row.RowId,
                options,
                CancellationToken.None);
        });
        await Assert.That(database.Current.Version).IsEqualTo(0);
    }

    /// <summary>A missing source and a null conversion result cannot publish a destination.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SourceAndConverterValidation()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                "missing",
                Keys,
                static row => row.RowId,
                new(),
                CancellationToken.None);
        });
        var definition = new TableDefinition<long, SqliteRow>("nulls", static row => row.RowId);
        await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            _ = await SqliteMigration.ImportAsync(
                database,
                source,
                SourceTable,
                definition,
                static _ => null!,
                new(),
                CancellationToken.None);
        });
        await Assert.That(database.Current.Version).IsEqualTo(0);
    }

    /// <summary>Durable migration is recoverable through the registered source-generated codec.</summary>
    /// <param name="atomic">Transaction mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DurableRoundTrip(bool atomic)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "migration.dbrx");
            var schema = new DatabaseSchema().Register(Keys, SqliteMigrationJson.Default.Int64Array);
            await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
            await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.ThrowsAsync<FormatException>(async () =>
                {
                    _ = await SqliteMigration.ImportAsync(
                        database,
                        source,
                        SourceTable,
                        Keys,
                        static row => row.RowId == CancellationKey ? throw new FormatException("Invalid typed row.") : row.RowId,
                        new() { BatchRows = BatchSize },
                        CancellationToken.None);
                });
                await Assert.That(database.Current.Version).IsEqualTo(0);
                var result = await SqliteMigration.ImportAsync(
                    database,
                    source,
                    SourceTable,
                    Keys,
                    static row => row.RowId,
                    new() { Atomic = atomic, BatchRows = BatchSize, ExpectedRows = RowCount },
                    CancellationToken.None);
                await Assert.That(result.Rows).IsEqualTo(RowCount);
                await Assert.That(result.Version).IsEqualTo(atomic ? 1 : BatchCount);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Open(Keys).Current.Rows.Count).IsEqualTo(RowCount);
            await Assert.That(reopened.Current.Open(Keys).Current.Rows.ContainsKey(long.MinValue)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
