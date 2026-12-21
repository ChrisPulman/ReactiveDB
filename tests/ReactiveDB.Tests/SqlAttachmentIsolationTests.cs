// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates attachment write isolation and SQL token preservation.</summary>
public sealed class SqlAttachmentIsolationTests
{
    /// <summary>Create items used by the fixture.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT)";

    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "borrowed";

    /// <summary>Rejects mutations against a borrowed read-only catalog.</summary>
    /// <param name="sql">The attempted mutation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INSERT INTO borrowed.items VALUES (2)")]
    [Arguments("DROP TABLE borrowed.items")]
    [Arguments("CREATE TABLE borrowed.other_items (id INT)")]
    public async Task ReadOnlyBorrowedRejectsMutation(string sql)
    {
        var attached = new Database();
        await attached.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        await attached.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        var before = attached.Current;
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(Alias, attached, true, CancellationToken.None);

        await Assert.That(async () => await connection.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(attached.Current).IsSameReferenceAs(before);
    }

    /// <summary>Rejects returning mutations against a read-only catalog.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadOnlyBorrowedRejectsReturning()
    {
        var attached = new Database();
        await attached.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        var before = attached.Current;
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(Alias, attached, true, CancellationToken.None);

        await Assert.That(async () => await connection.ExecuteReturningAsync("INSERT INTO borrowed.items VALUES (1) RETURNING *", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(attached.Current).IsSameReferenceAs(before);
    }

    /// <summary>Rejects write statements with dependencies spanning catalogs.</summary>
    /// <param name="sql">The cross-catalog insertion.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT id FROM borrowed.items")]
    [Arguments("INSERT INTO borrowed.items SELECT id FROM items")]
    public async Task MixedCatalogInsertSelectIsRejected(string sql)
    {
        var primary = new Database();
        var attached = new Database();
        await primary.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        await primary.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        await attached.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        await attached.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
        var primaryBefore = primary.Current;
        var attachedBefore = attached.Current;
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(Alias, attached, false, CancellationToken.None);

        await Assert.That(async () => await connection.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(primary.Current).IsSameReferenceAs(primaryBefore);
        await Assert.That(attached.Current).IsSameReferenceAs(attachedBefore);
    }

    /// <summary>Preserves catalog-like text in string literals and comments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LiteralAndCommentCatalogNamesRemainText()
    {
        var primary = new Database();
        await primary.ExecuteSqlAsync("CREATE TABLE items (note TEXT)", CancellationToken.None);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(Alias, new Database(), true, CancellationToken.None);
        await connection.ExecuteSqlAsync("INSERT INTO items VALUES ('borrowed.items') /* borrowed.missing */ -- borrowed.other\n", CancellationToken.None);
        var rows = await connection.QuerySql("SELECT note FROM items /* borrowed.missing */ -- borrowed.other\n", CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["note"]).IsEqualTo("borrowed.items");
    }
}
