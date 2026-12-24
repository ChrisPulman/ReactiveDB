// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks integrity diagnostics target the requested attached schema.</summary>
public sealed class LiveRealIntegrityAttachedTests
{
    /// <summary>Attached schema containing an embedded identifier quote.</summary>
    private const string Attached = "check\"schema";

    /// <summary>Separates an attached CHECK violation from a clean main database.</summary>
    /// <param name="quick">Whether to use the quick checker.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AttachedCheckViolationDoesNotContaminateMain(bool quick)
    {
        var database = SqliteLive.Connect(CreateConnection);
        const int maximumErrors = 10;
        var main = quick
            ? await SqliteLive.QuickCheckAsync(database, "main", maximumErrors, CancellationToken.None).ToArrayAsync()
            : await SqliteLive.IntegrityCheckAsync(database, "main", maximumErrors, CancellationToken.None).ToArrayAsync();
        await Assert.That(main.Length).IsEqualTo(1);
        await Assert.That(main[0]["message"]).IsEqualTo("ok");
        var attached = quick
            ? await SqliteLive.QuickCheckAsync(database, Attached, maximumErrors, CancellationToken.None).ToArrayAsync()
            : await SqliteLive.IntegrityCheckAsync(database, Attached, maximumErrors, CancellationToken.None).ToArrayAsync();
        await Assert.That(attached.Length).IsEqualTo(1);
        var message = (string)attached[0]["message"]!;
        await Assert.That(message.Contains("CHECK constraint failed", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(message.Contains("broken", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates an isolated connection with a clean main and a deliberately invalid attached table.</summary>
    /// <returns>Closed in-memory connection owned by the relational database.</returns>
    private static SqliteConnection CreateConnection()
    {
        var settings = new SqliteConnectionStringBuilder { DataSource = ":memory:" };
        var connection = new SqliteConnection(settings.ConnectionString);
        connection.StateChange += static (sender, args) =>
        {
            if (args.CurrentState == ConnectionState.Open)
            {
                Initialize((SqliteConnection)sender!);
            }
        };
        return connection;
    }

    /// <summary>Seeds the isolated schemas after provider opening.</summary>
    /// <param name="connection">Just-opened connection.</param>
    private static void Initialize(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "ATTACH DATABASE ':memory:' AS \"check\"\"schema\"; "
            + "CREATE TABLE main.clean(v INTEGER CHECK(v > 0)); INSERT INTO main.clean VALUES (1); "
            + "CREATE TABLE \"check\"\"schema\".broken(v INTEGER CHECK(v > 0)); "
            + "PRAGMA ignore_check_constraints=ON; INSERT INTO \"check\"\"schema\".broken VALUES (-1); "
            + "PRAGMA ignore_check_constraints=OFF;";
        _ = command.ExecuteNonQuery();
    }
}
