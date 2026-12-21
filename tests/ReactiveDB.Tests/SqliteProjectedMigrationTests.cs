// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Exercises projected live migration into an in-memory catalog.</summary>
public sealed class SqliteProjectedMigrationTests
{
    /// <summary>Source relation.</summary>
    private const string SourceTable = "source_rows";

    /// <summary>Number of source records.</summary>
    private const int SourceRows = 3;

    /// <summary>Number of source columns.</summary>
    private const int SourceColumns = 3;

    /// <summary>Rows in each full batch.</summary>
    private const int BatchSize = 2;

    /// <summary>Expected number of batches.</summary>
    private const long Batches = 2;

    /// <summary>Ordinal of the nullable label.</summary>
    private const int LabelOrdinal = 1;

    /// <summary>Ordinal of the nullable score.</summary>
    private const int ScoreOrdinal = 2;

    /// <summary>Second fixture key.</summary>
    private const long Second = 2;

    /// <summary>Third fixture key.</summary>
    private const long Third = 3;

    /// <summary>Fixture score.</summary>
    private const double FirstScore = 1.5;

    /// <summary>Second fixture score.</summary>
    private const double ThirdScore = -2.25;

    /// <summary>Typed destination table.</summary>
    private static readonly TableDefinition<long, ProjectedRow> Rows = new("projected_rows", static row => row.Id);

    /// <summary>Projects typed and nullable provider values in atomic and batch publication modes.</summary>
    /// <param name="atomic">Whether the import publishes one transaction.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ProjectsRows(bool atomic)
    {
        var source = new RelationalDatabase(static () => Source());
        var destination = new Database();
        var result = await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Rows,
            Project,
            new() { Atomic = atomic, BatchRows = BatchSize, ExpectedRows = SourceRows, ExpectedColumns = SourceColumns },
            default);

        await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
        await Assert.That(result.Batches).IsEqualTo(Batches);
        await Assert.That(result.Version).IsEqualTo(atomic ? 1L : Batches);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        var imported = destination.Current.Open(Rows).Current.Rows;
        await Assert.That(imported.Count).IsEqualTo(SourceRows);
        await Assert.That(imported[1L]).IsEqualTo(new(1L, null, FirstScore));
        await Assert.That(imported[Second]).IsEqualTo(new(Second, string.Empty, null));
        await Assert.That(imported[Third]).IsEqualTo(new(Third, "third", ThirdScore));
    }

    /// <summary>An empty source creates a destination without invoking the converter or publishing a batch.</summary>
    /// <param name="atomic">Whether the import publishes one transaction.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EmptySource(bool atomic)
    {
        var connection = Source();
        connection.Results.Rows.Clear();
        var source = new RelationalDatabase(() => connection);
        var destination = new Database();
        var result = await SqliteLiveMigration.ImportProjectedAsync(
            destination,
            source,
            ("main", SourceTable),
            Rows,
            static _ => throw new InvalidOperationException("An empty source has no records to project."),
            new() { Atomic = atomic, BatchRows = BatchSize, ExpectedRows = 0 },
            default);

        await Assert.That(result.Rows).IsEqualTo(0L);
        await Assert.That(result.Batches).IsEqualTo(0L);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        await Assert.That(destination.Current.Open(Rows).Current.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Reads an independent typed row from the current provider record.</summary>
    /// <param name="record">Current source record.</param>
    /// <returns>Detached destination row.</returns>
    private static ProjectedRow Project(IDataRecord record) => new(
        record.GetInt64(0),
        record.IsDBNull(LabelOrdinal) ? null : record.GetString(LabelOrdinal),
        record.IsDBNull(ScoreOrdinal) ? null : record.GetDouble(ScoreOrdinal));

    /// <summary>Creates a provider double containing typed SQLite-shaped rows.</summary>
    /// <returns>Recording provider connection.</returns>
    private static RecordingConnection Source()
    {
        var table = new DataTable();
        _ = table.Columns.Add("id", typeof(long));
        _ = table.Columns.Add("label", typeof(string));
        _ = table.Columns.Add("score", typeof(double));
        _ = table.Rows.Add(1L, DBNull.Value, FirstScore);
        _ = table.Rows.Add(Second, string.Empty, DBNull.Value);
        _ = table.Rows.Add(Third, "third", ThirdScore);
        return new RecordingConnection { Results = table };
    }

    /// <summary>Independent immutable projected row.</summary>
    /// <param name="Id">Primary key.</param>
    /// <param name="Label">Optional text.</param>
    /// <param name="Score">Optional numeric value.</param>
    private sealed record ProjectedRow(long Id, string? Label, double? Score);
}
