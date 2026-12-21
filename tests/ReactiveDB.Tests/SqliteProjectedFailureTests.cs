// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks failure and validation boundaries for projected live imports.</summary>
public sealed class SqliteProjectedFailureTests
{
    /// <summary>Number of source columns.</summary>
    private const int SourceColumns = 2;

    /// <summary>Source table name.</summary>
    private const string SourceTable = "source_rows";

    /// <summary>Destination key and row definition.</summary>
    private static readonly TableDefinition<long, long> Keys = new("projected_keys", static row => row);

    /// <summary>Validates the physical width before invoking the projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongWidthDoesNotInvokeConverter()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        var calls = 0;
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            row =>
            {
                calls++;
                return row.GetInt64(0);
            },
            new() { ExpectedColumns = SourceColumns + 1 },
            CancellationToken.None)).Throws<FormatException>();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>A conversion exception rolls back atomic work and retains previously committed nonatomic batches.</summary>
    /// <param name="atomic">Whether all rows share a transaction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ConversionFailureRespectsPublicationBoundary(bool atomic)
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => row.GetInt64(0) == SourceColumns ? throw new FormatException("Rejected projection.") : row.GetInt64(0),
            new() { Atomic = atomic, BatchRows = 1, ExpectedColumns = SourceColumns },
            CancellationToken.None)).Throws<FormatException>();
        await Assert.That(destination.Current.Version).IsEqualTo(atomic ? 0L : 1L);
        if (atomic)
        {
            return;
        }

        await Assert.That(destination.Current.Open(Keys).Current.Rows.Count).IsEqualTo(1);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey(1L)).IsTrue();
    }

    /// <summary>Cancellation requested by the converter prevents atomic publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringConversionRollsBack()
    {
        using var cancellation = new CancellationTokenSource();
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        var calls = 0;
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            row =>
            {
                calls++;
                cancellation.Cancel();
                return row.GetInt64(0);
            },
            new() { BatchRows = 1 },
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Source database nulls remain visible to the converter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullSourceValueIsVisible()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        var nulls = 0;
        var result = await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            row =>
            {
                if (row.IsDBNull(1))
                {
                    nulls++;
                }

                return row.GetInt64(0);
            },
            new() { ExpectedColumns = SourceColumns },
            CancellationToken.None);
        await Assert.That(nulls).IsEqualTo(1);
        await Assert.That(result.Rows).IsEqualTo((long)SourceColumns);
    }

    /// <summary>Rejects a null projected row without publishing its transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullProjectedRowIsRejected()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        var definition = new TableDefinition<int, string>("projected_text", static row => row.Length);
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            definition,
            static _ => null!,
            null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>A source row-count mismatch aborts atomic publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongRowCountRollsBack()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => row.GetInt64(0),
            new() { ExpectedRows = 1, BatchRows = 1 },
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Invalid batch and expected-count settings are rejected.</summary>
    /// <param name="scenario">The invalid setting to exercise.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InvalidOptionsAreRejected(int scenario)
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        var options = scenario switch
        {
            0 => new SqliteMigrationOptions { BatchRows = 0 },
            1 => new SqliteMigrationOptions { ExpectedRows = -1 },
            _ => new SqliteMigrationOptions { ExpectedColumns = 0 },
        };
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => row.GetInt64(0),
            options,
            CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Rejects missing required references before an import can publish.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        Func<IDataRecord, long> convert = static row => row.GetInt64(0);
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            (Database)null!,
            source,
            ("main", SourceTable),
            Keys,
            convert,
            null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            null!,
            ("main", SourceTable),
            Keys,
            convert,
            null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync<long, long>(
            destination,
            source,
            ("main", SourceTable),
            null!,
            convert,
            null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            null!,
            null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Creates two typed records, one with a database null.</summary>
    /// <returns>A recording source connection.</returns>
    private static RecordingConnection Source()
    {
        var table = new DataTable();
        _ = table.Columns.Add("id", typeof(long));
        _ = table.Columns.Add("text", typeof(string));
        _ = table.Rows.Add(1L, DBNull.Value);
        _ = table.Rows.Add((long)SourceColumns, "value");
        return new RecordingConnection { Results = table };
    }
}
