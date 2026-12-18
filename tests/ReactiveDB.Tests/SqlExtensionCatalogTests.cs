// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct extension catalog queries.</summary>
public sealed class SqlExtensionCatalogTests
{
    /// <summary>Checks projection, filtering, empty captures and invalid inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QueriesCapturedMetadata()
    {
        const string version = "1.0.0";
        ISqlSource source = new SqlExtensionCatalog([new("sample", version, true, true, false, ["base"], ["scalar"], version, "2.0.0", ExtensionCatalogFailure.None)]);
        var result = CatalogQuery.Execute("SELECT * FROM information_schema.extensions WHERE installed = TRUE", new(_ => source, 0), CancellationToken.None);
        var rows = await result.Rows.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var row = rows[0];
        await Assert.That(row["extension_name"]).IsEqualTo("sample");
        await Assert.That(row["extension_version"]).IsEqualTo(version);
        await Assert.That((bool)row["loaded"]!).IsFalse();
        await Assert.That(row["failure_code"]).IsEqualTo("None");
        var filtered = CatalogQuery.Execute("SELECT extension_name AS name FROM information_schema.extensions WHERE loaded = TRUE", new(_ => source, 0), CancellationToken.None);
        await Assert.That((await filtered.Rows.ToArrayAsync()).Length).IsEqualTo(0);
        ISqlSource empty = new SqlExtensionCatalog([]);
        var emptyRows = await CatalogQuery.Execute("SELECT * FROM information_schema.extensions", new(_ => empty, 0), CancellationToken.None).Rows.ToArrayAsync();
        await Assert.That(emptyRows.Length).IsEqualTo(0);
        await Assert.That(static () => new SqlExtensionCatalog(default)).Throws<ArgumentException>();
        await Assert.That(static () => new SqlExtensionCatalog([null!])).Throws<ArgumentNullException>();
        var statement = SqlGrammar.Parse("SELECT * FROM information_schema.extensions");
        var catalog = new SqlCatalog(_ => source, 0);
        await Assert.That(() => source.Query(null!, catalog, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => source.Query(statement, default, CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => source.Query(statement, catalog, cancellation.Token)).Throws<OperationCanceledException>();
    }
}
