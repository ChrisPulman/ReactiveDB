// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks typed live SQLite projection and literal identifier handling.</summary>
public sealed class SqliteLiveProjectionTests
{
    /// <summary>Schema with embedded punctuation and a quote.</summary>
    private const string Schema = "odd\".schema";

    /// <summary>Table with embedded punctuation and a quote.</summary>
    private const string Table = "items\".table";

    /// <summary>A projected integer column name.</summary>
    private const string IdColumn = "id\".part";

    /// <summary>A projected text column name.</summary>
    private const string NameColumn = "name, value";

    /// <summary>First fixture value.</summary>
    private const string FirstName = "first";

    /// <summary>Second fixture value.</summary>
    private const string SecondName = "second";

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 2;

    /// <summary>First fixture identifier.</summary>
    private const int FirstId = 7;

    /// <summary>Second fixture identifier.</summary>
    private const int SecondId = 9;

    /// <summary>Column with a prohibited terminator.</summary>
    private static readonly string[] InvalidColumn = ["bad\0column"];

    /// <summary>Projects typed rows when selecting all columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadAllProjectsTypedRows()
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        var rows = await SqliteLive.ReadTableAsync(database, Table, Schema, Project, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]).IsEqualTo(new(FirstId, FirstName));
        await Assert.That(rows[1]).IsEqualTo(new(SecondId, SecondName));
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo("SELECT * FROM \"odd\"\".schema\".\"items\"\".table\"");
        await Assert.That(connection.Commands[0].Parameters.Count).IsEqualTo(0);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Quotes each selected column and keeps the requested order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadSelectedColumnsQuotesIdentifiers()
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        string[] columns = [NameColumn, IdColumn];
        var rows = await SqliteLive.ReadTableAsync(database, Table, Schema, columns, Project, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]).IsEqualTo(new(FirstId, FirstName));
        await Assert.That(rows[1]).IsEqualTo(new(SecondId, SecondName));
        const string expected = "SELECT \"odd\"\".schema\".\"items\"\".table\".\"name, value\", "
            + "\"odd\"\".schema\".\"items\"\".table\".\"id\"\".part\" FROM \"odd\"\".schema\".\"items\"\".table\"";
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo(expected);
    }

    /// <summary>Rejects null delegates, invalid identifiers, and invalid selections before execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArgumentsAreRejected()
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        Func<IDataRecord, ProjectedRow> project = Project;
        string[] columns = [IdColumn];
        await Assert.That(() => SqliteLive.ReadTableAsync(null!, Table, Schema, project, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ReadTableAsync<ProjectedRow>(database, Table, Schema, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, string.Empty, Schema, project, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, Table, "bad\0schema", project, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, Table, Schema, null!, project, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, Table, Schema, [], project, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, Table, Schema, [string.Empty], project, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ReadTableAsync(database, Table, Schema, InvalidColumn, project, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ReadTableAsync<ProjectedRow>(database, Table, Schema, columns, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Creates a provider result with two typed rows.</summary>
    /// <returns>The recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var results = new DataTable();
        _ = results.Columns.Add(IdColumn, typeof(int));
        _ = results.Columns.Add(NameColumn, typeof(string));
        _ = results.Rows.Add(FirstId, FirstName);
        _ = results.Rows.Add(SecondId, SecondName);
        return new() { Results = results };
    }

    /// <summary>Reads a typed projection by column name.</summary>
    /// <param name="record">Provider record.</param>
    /// <returns>The projected row.</returns>
    private static ProjectedRow Project(IDataRecord record) => new(record.GetInt32(record.GetOrdinal(IdColumn)), record.GetString(record.GetOrdinal(NameColumn)));

    /// <summary>A small immutable projection result.</summary>
    /// <param name="Id">Identifier.</param>
    /// <param name="Name">Display name.</param>
    private sealed record ProjectedRow(int Id, string Name);
}
