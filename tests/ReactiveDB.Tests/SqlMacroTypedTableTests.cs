// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies typed parameters in table macro expansion.</summary>
public sealed class SqlMacroTypedTableTests
{
    /// <summary>Stored input rows and a macro that uses its typed argument in a predicate.</summary>
    private const string Setup = "CREATE TABLE items (i INTEGER); INSERT INTO items VALUES (1), (2), (3), (4); "
        + "CREATE MACRO after_value(x INTEGER := '2') AS TABLE (SELECT i FROM items WHERE i > x)";

    /// <summary>Typed arguments and defaults filter the same rows as explicit casts.</summary>
    /// <param name="query">Query invoking the macro.</param>
    /// <param name="control">Equivalent query using an explicit cast.</param>
    /// <param name="expected">Expected ordered values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM after_value() ORDER BY i", "SELECT i FROM items WHERE i > CAST('2' AS INTEGER) ORDER BY i", "3,4")]
    [Arguments("SELECT i FROM after_value('1') ORDER BY i", "SELECT i FROM items WHERE i > CAST('1' AS INTEGER) ORDER BY i", "2,3,4")]
    [Arguments("SELECT i FROM after_value(x := '3') ORDER BY i", "SELECT i FROM items WHERE i > CAST('3' AS INTEGER) ORDER BY i", "4")]
    [Arguments("SELECT i FROM after_value(NULL) ORDER BY i", "SELECT i FROM items WHERE i > CAST(NULL AS INTEGER) ORDER BY i", "")]
    public async Task TypedFilterMatchesCast(string query, string control, string expected)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var actual = await ReadAsync(database.Current, query);
        await Assert.That(actual).IsEqualTo(expected);
        await Assert.That(actual).IsEqualTo(await ReadAsync(database.Current, control));
    }

    /// <summary>A typed argument is converted when projected from a table macro.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedProjectionMatchesCast()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE items (i INTEGER); INSERT INTO items VALUES (1); "
            + "CREATE MACRO projected(x INTEGER) AS TABLE (SELECT x AS value FROM items)");
        var actual = await ReadAsync(database.Current, "SELECT typeof(value) FROM projected('2')");
        await Assert.That(actual).IsEqualTo("INTEGER");
        await Assert.That(actual).IsEqualTo(await ReadAsync(database.Current, "SELECT typeof(CAST('2' AS INTEGER)) FROM items"));
        await Assert.That(await ReadAsync(database.Current, "SELECT value FROM projected('2')")).IsEqualTo("2");
    }

    /// <summary>Invalid typed arguments fail like explicit casts over the same rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidTypedArgumentMatchesCastFailure()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var actual = await Assert.That(async () => await ReadAsync(database.Current, "SELECT i FROM after_value('bad')")).Throws<Exception>();
        var control = await Assert.That(async () => await ReadAsync(database.Current, "SELECT i FROM items WHERE i > CAST('bad' AS INTEGER)")).Throws<Exception>();
        await Assert.That(actual!.GetType()).IsEqualTo(control!.GetType());
    }
}
