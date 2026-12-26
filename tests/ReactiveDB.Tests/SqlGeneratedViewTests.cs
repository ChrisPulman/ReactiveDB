// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks generated values and declared types through views.</summary>
public sealed class SqlGeneratedViewTests
{
    /// <summary>Expected read result.</summary>
    private const string ReadResult = "SELECT result FROM second_view";

    /// <summary>Expected result.</summary>
    private const string Result = "result";

    /// <summary>View chains expose current generated values and preserve captured snapshots.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ViewChainsReadGeneratedValues()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, amount INTEGER, computed INTEGER GENERATED ALWAYS AS (amount + 1) VIRTUAL)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW first_view AS SELECT id, computed FROM items", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW second_view AS SELECT computed AS result FROM first_view", token);
        var empty = await db.Current.QuerySql(ReadResult, token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (1, 1)", token);
        var before = db.Current;
        _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 2 WHERE id = 1", token);
        var oldRows = await before.QuerySql(ReadResult, token).ToArrayAsync(token);
        var newRows = await db.Current.QuerySql(ReadResult, token).ToArrayAsync(token);
        const int oldValue = 2;
        const int newValue = 3;
        await Assert.That(oldRows[0][Result]).IsEqualTo(oldValue);
        await Assert.That(newRows[0][Result]).IsEqualTo(newValue);
        var current = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE VIEW invalid_view AS SELECT absent FROM items", token)).Throws<ArgumentException>();
        await Assert.That(db.Current).IsSameReferenceAs(current);
    }

    /// <summary>Empty view declarations retain generated column types and reject missing dependencies.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyViewsKeepGeneratedTypes()
    {
        var table = new SqlTable("id INTEGER, amount BIGINT, computed BIGINT GENERATED ALWAYS AS (amount + 1) VIRTUAL");
        var view = new SqlView("SELECT computed FROM items", [Result]);
        var types = view.DeclaredTypes(name => name == "items" ? table : null);
        await Assert.That(types).IsNotNull();
        await Assert.That(types![0]).IsEqualTo("BIGINT");
        await Assert.That(view.DeclaredTypes(static _ => null)).IsNull();
    }
}
