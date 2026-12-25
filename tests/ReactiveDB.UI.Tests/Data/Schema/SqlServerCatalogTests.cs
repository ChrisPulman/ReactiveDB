// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the statements of the SQL Server catalog, which no server runs here.</summary>
public sealed class SqlServerCatalogTests
{
    /// <summary>Database whose name needs quoting.</summary>
    private const string Other = "other]db";

    /// <summary>Schema of the entries.</summary>
    private const string Schema = "dbo";

    /// <summary>Every marker has a value, and another database is read through its quoted name.</summary>
    /// <param name="database">Other database, or null for that of the connection.</param>
    /// <param name="prefix">Expected start of catalog views.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, " sys.")]
    [Arguments(Other, " [other]]db].sys.")]
    public async Task BindsEveryMarker(string? database, string prefix)
    {
        var query = new RecordingQuery(Other);
        var catalog = SqlServerCatalog.Create(query.RunAsync);
        var schema = new CatalogItem(CatalogKind.Schema, Schema, Schema, null, database);
        var table = new CatalogItem(CatalogKind.Table, "t", Schema, null, database);
        var path = database is null ? Schema : $"{database}.{Schema}";
        await Assert.That(CatalogText.Items(await CatalogText.ChildrenAsync(catalog, schema))).IsEqualTo($"Folder {path}.Sequences | 1\nFolder {path}.Functions | 1");
        await Assert.That(await catalog.DatabaseModelAsync(schema, null, CancellationToken.None)).IsEmpty();
        await Assert.That(async () => await catalog.DescribeAsync(table, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await catalog.DependentsAsync(table, CancellationToken.None)).IsEmpty();
        await Assert.That(await catalog.DependentsAsync(new(CatalogKind.Column, "c", Schema, null, database) { Owner = "t" }, CancellationToken.None)).IsEmpty();
        await Assert.That(async () => await catalog.SequenceAsync(new(CatalogKind.Sequence, "s", Schema, null, database), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await catalog.RoutineAsync(new(CatalogKind.Routine, "f", Schema, null, database), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(query.Missing).IsEmpty();
        foreach (var statement in query.Statements)
        {
            await Assert.That(statement).Contains(prefix);
        }
    }

    /// <summary>Other databases of the server follow the schemas, and a search binds its text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsOtherDatabases()
    {
        var query = new RecordingQuery(Other);
        var catalog = SqlServerCatalog.Create(query.RunAsync);
        var items = await CatalogText.ChildrenAsync(catalog, null);
        await Assert.That(items[^1].Name).IsEqualTo(Other);
        await Assert.That(items[^1].IsReadOnly).IsTrue();
        await Assert.That(await catalog.SearchAsync("a.b", 1, CancellationToken.None)).IsEmpty();
        await Assert.That(query.Missing).IsEmpty();
    }
}
