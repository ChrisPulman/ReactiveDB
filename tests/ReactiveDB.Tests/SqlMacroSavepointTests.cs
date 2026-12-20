// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies transactional visibility of overloaded macro definitions.</summary>
public sealed class SqlMacroSavepointTests
{
    /// <summary>First Query fixture.</summary>
    private const string FirstQuery = "SELECT m(2)";

    /// <summary>Second Query fixture.</summary>
    private const string SecondQuery = "SELECT m(2, 4)";

    /// <summary>Initial Macro fixture.</summary>
    private const string InitialMacro = "CREATE MACRO m(x) AS x + 1, (x, y) AS x + y";

    /// <summary>Savepoint rollback restores every original overload and default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackRestoresOverloads()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE MACRO m(x) AS x + 1, (x, y, z := 3) AS x + y + z");
        await SetupAsync(database, "BEGIN; SAVEPOINT original; CREATE OR REPLACE MACRO m(x) AS x * 10; ROLLBACK TO original; RELEASE original; COMMIT");
        await Assert.That(await ReadAsync(database.Current, FirstQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, SecondQuery)).IsEqualTo("9");
        await Assert.That(await ReadAsync(database.Current, "SELECT m(2, 4, 5)")).IsEqualTo("11");
    }

    /// <summary>Replacement commits atomically while older snapshots retain their overloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacementCommits()
    {
        var database = new Database();
        await SetupAsync(database, InitialMacro);
        var original = database.Current;
        await SetupAsync(database, "BEGIN; CREATE OR REPLACE MACRO m(x, y := 10) AS x * y; COMMIT");
        await Assert.That(await ReadAsync(database.Current, FirstQuery)).IsEqualTo("20");
        await Assert.That(await ReadAsync(database.Current, SecondQuery)).IsEqualTo("8");
        await Assert.That(await ReadAsync(original, FirstQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(original, SecondQuery)).IsEqualTo("6");
    }

    /// <summary>Invalid replacement leaves all published overloads available.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedReplacementKeepsOverloads()
    {
        var database = new Database();
        await SetupAsync(database, InitialMacro);
        _ = await Assert.That(async () => await SetupAsync(database, "BEGIN; CREATE OR REPLACE MACRO m(x, y := 2) AS x + y, (x) AS x; COMMIT")).Throws<FormatException>();
        await Assert.That(await ReadAsync(database.Current, FirstQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, SecondQuery)).IsEqualTo("6");
    }

    /// <summary>Dropping a macro preserves old snapshots and rollback restores its signatures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeletionVisibility()
    {
        var database = new Database();
        await SetupAsync(database, InitialMacro);
        var original = database.Current;
        await SetupAsync(database, "BEGIN; SAVEPOINT retained; DROP MACRO m; ROLLBACK TO retained; COMMIT");
        await Assert.That(await ReadAsync(database.Current, SecondQuery)).IsEqualTo("6");
        await SetupAsync(database, "BEGIN; DROP MACRO m; COMMIT");
        _ = await Assert.That(async () => await ReadAsync(database.Current, FirstQuery)).Throws<Exception>();
        _ = await Assert.That(async () => await ReadAsync(database.Current, SecondQuery)).Throws<Exception>();
        await Assert.That(await ReadAsync(original, FirstQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(original, SecondQuery)).IsEqualTo("6");
    }
}
