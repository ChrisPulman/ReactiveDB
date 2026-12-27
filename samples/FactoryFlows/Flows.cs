// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB;

namespace FactoryFlows;

/// <summary>Five network flows. Each waits for actual subscriptions before writing.</summary>
internal static class Flows
{
    /// <summary>Published count for the current shift.</summary>
    private const string Total = "shift.total";

    /// <summary>Factory A's initial count.</summary>
    private const long FirstCount = 42;

    /// <summary>Factory B's initial count.</summary>
    private const long SecondCount = 38;

    /// <summary>Updated count.</summary>
    private const long NextCount = 43;

    /// <summary>Count after the outage.</summary>
    private const long RecoveredCount = 46;

    /// <summary>Approved revision for line A.</summary>
    private const long Approved = 7;

    /// <summary>Collects the shift counts and distributes each site's settings over separate links.</summary>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion after writes in both directions.</returns>
    internal static async Task FactoriesAsync(CancellationToken token)
    {
        const string settingsA = "settings.a";
        const string settingsB = "settings.b";
        await using var collection = new DemoNetwork();
        await using var network = new DemoNetwork();
        var central = new Database();
        await central.ExecuteSqlAsync("CREATE TABLE sites (site INTEGER PRIMARY KEY, units INTEGER, revision INTEGER)", token).ConfigureAwait(false);
        await central.ExecuteSqlAsync("INSERT INTO sites VALUES (1, 0, 6), (2, 0, 8)", token).ConfigureAwait(false);
        var settings = new DatabaseLinkServer(
            central,
            new Dictionary<string, string> { [settingsA] = "SELECT site, revision FROM sites WHERE site = 1", [settingsB] = "SELECT site, revision FROM sites WHERE site = 2" },
            new Dictionary<string, string>(),
            (id, name, _) => ValueTask.FromResult((id == network.A && name == settingsA) || (id == network.B && name == settingsB)),
            subscriptions: [settingsA, settingsB]);

        var first = await FactoryAsync(FirstCount, token).ConfigureAwait(false);
        var second = await FactoryAsync(SecondCount, token).ConfigureAwait(false);
        await using var a = await collection.ConnectAsync(Publish(first, collection.A), collection.A, token).ConfigureAwait(false);
        await using var b = await collection.ConnectAsync(Publish(second, collection.A), collection.A, token).ConfigureAwait(false);
        await using var toA = await network.ConnectAsync(settings, network.A, token).ConfigureAwait(false);
        await using var toB = await network.ConnectAsync(settings, network.B, token).ConfigureAwait(false);
        await using var countsA = a.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
        await using var countsB = b.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
        await using var plansA = toA.WatchQueryAsync(settingsA, token).GetAsyncEnumerator(token);
        await using var plansB = toB.WatchQueryAsync(settingsB, token).GetAsyncEnumerator(token);

        var unitsA = await ReadAsync(countsA, FirstCount).ConfigureAwait(false);
        var unitsB = await ReadAsync(countsB, SecondCount).ConfigureAwait(false);
        await central.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"UPDATE sites SET units = {unitsA} WHERE site = 1"), token).ConfigureAwait(false);
        await central.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"UPDATE sites SET units = {unitsB} WHERE site = 2"), token).ConfigureAwait(false);
        var totals = central.Current.QuerySql("SELECT site, units FROM sites ORDER BY site", token);
        await foreach (var row in totals.ConfigureAwait(false))
        {
            await Console.Out.WriteLineAsync($"Central site received {row["units"]} units from site {row["site"]}.".AsMemory(), token).ConfigureAwait(false);
        }

        // Deliver a new count without sending another read request.
        await first.ExecuteSqlAsync("UPDATE production SET units = units + 1", token).ConfigureAwait(false);
        unitsA = await ReadAsync(countsA, NextCount).ConfigureAwait(false);
        var update = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"UPDATE sites SET units = {unitsA} WHERE site = 1");
        await central.ExecuteSqlAsync(update, token).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Factory A advanced to {unitsA} units.".AsMemory(), token).ConfigureAwait(false);

        const long siteB = 2;
        await ApplyAsync(first, plansA, 1, token).ConfigureAwait(false);
        await ApplyAsync(second, plansB, siteB, token).ConfigureAwait(false);
    }

    /// <summary>Runs different commands from two terminals watching the same line.</summary>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion after both observers see both commits.</returns>
    internal static async Task LanAsync(CancellationToken token)
    {
        const string status = "line.status";
        const string resume = "line.resume";
        const string pause = "line.pause";
        await using var network = new DemoNetwork();
        var db = new Database();
        await db.ExecuteSqlAsync("CREATE TABLE line (paused INTEGER)", token).ConfigureAwait(false);
        await db.ExecuteSqlAsync("INSERT INTO line VALUES (0)", token).ConfigureAwait(false);
        var server = new DatabaseLinkServer(
            db,
            new Dictionary<string, string> { [status] = "SELECT paused FROM line" },
            new Dictionary<string, string> { [pause] = "UPDATE line SET paused = 1", [resume] = "UPDATE line SET paused = 0" },
            (id, name, _) => ValueTask.FromResult(
                (id == network.A && name is status or pause)
                || (id == network.B && name is status or resume)),
            subscriptions: [status]);

        await using var a = await network.ConnectAsync(server, network.A, token).ConfigureAwait(false);
        await using var b = await network.ConnectAsync(server, network.B, token).ConfigureAwait(false);
        var initial = await a.ExecuteAsync(status, token).ConfigureAwait(false);
        await Console.Out.WriteLineAsync(Encoding.UTF8.GetString(initial).AsMemory(), token).ConfigureAwait(false);
        await using var left = a.WatchQueryAsync(status, token).GetAsyncEnumerator(token);
        await using var right = b.WatchQueryAsync(status, token).GetAsyncEnumerator(token);
        await BothAsync(0).ConfigureAwait(false);
        _ = await a.ExecuteAsync(pause, token).ConfigureAwait(false);
        await BothAsync(1).ConfigureAwait(false);
        _ = await b.ExecuteAsync(resume, token).ConfigureAwait(false);
        await BothAsync(0).ConfigureAwait(false);

        async Task BothAsync(long paused)
        {
            _ = await ReadAsync(left, paused, "paused").ConfigureAwait(false);
            _ = await ReadAsync(right, paused, "paused").ConfigureAwait(false);
            await Console.Out.WriteLineAsync($"Both terminals see paused = {paused}.".AsMemory(), token).ConfigureAwait(false);
        }
    }

    /// <summary>Maintains two independent dashboard tiles.</summary>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion after factory A updates.</returns>
    internal static async Task RemoteAsync(CancellationToken token)
    {
        await using var network = new DemoNetwork();
        var first = await FactoryAsync(FirstCount, token).ConfigureAwait(false);
        var second = await FactoryAsync(SecondCount, token).ConfigureAwait(false);
        await using var a = await network.ConnectAsync(Publish(first, network.A), network.A, token).ConfigureAwait(false);
        await using var b = await network.ConnectAsync(Publish(second, network.A), network.A, token).ConfigureAwait(false);
        await using var left = a.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
        await using var right = b.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
        var unitsA = await ReadAsync(left, FirstCount).ConfigureAwait(false);
        var unitsB = await ReadAsync(right, SecondCount).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"A = {unitsA}, B = {unitsB}".AsMemory(), token).ConfigureAwait(false);
        await first.ExecuteSqlAsync("UPDATE production SET units = units + 1", token).ConfigureAwait(false);
        unitsA = await ReadAsync(left, NextCount).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"A = {unitsA}, B = {unitsB}".AsMemory(), token).ConfigureAwait(false);
    }

    /// <summary>Applies an approved recipe to the right site and shows its local revision.</summary>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion after local confirmation.</returns>
    /// <exception cref="InvalidDataException">The local recipe did not change.</exception>
    internal static async Task ConfigAsync(CancellationToken token)
    {
        const string recipe = "recipe.a";
        await using var network = new DemoNetwork();
        var central = new Database();
        await central.ExecuteSqlAsync("CREATE TABLE plans (site INTEGER, revision INTEGER)", token).ConfigureAwait(false);
        await central.ExecuteSqlAsync("INSERT INTO plans VALUES (1, 6)", token).ConfigureAwait(false);
        var server = new DatabaseLinkServer(
            central,
            new Dictionary<string, string> { [recipe] = "SELECT site, revision FROM plans WHERE site = 1" },
            new Dictionary<string, string>(),
            (id, name, _) => ValueTask.FromResult(id == network.A && name == recipe),
            subscriptions: [recipe]);
        var factory = await FactoryAsync(FirstCount, token).ConfigureAwait(false);
        await using var link = await network.ConnectAsync(server, network.A, token).ConfigureAwait(false);
        await using var plans = link.WatchQueryAsync(recipe, token).GetAsyncEnumerator(token);
        await ApplyAsync(factory, plans, 1, token).ConfigureAwait(false);
        await central.ExecuteSqlAsync("UPDATE plans SET revision = 7 WHERE site = 1", token).ConfigureAwait(false);
        await ApplyAsync(factory, plans, 1, token).ConfigureAwait(false);
        var row = await factory.Current.QuerySql("SELECT revision FROM production", token).SingleAsync(token).ConfigureAwait(false);
        if (Convert.ToInt64(row["revision"], System.Globalization.CultureInfo.InvariantCulture) != Approved)
        {
            throw new InvalidDataException("The new recipe was not applied.");
        }
    }

    /// <summary>Forces an outage and blocks the replacement connection until the offline write commits.</summary>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion after the restored subscription receives current state.</returns>
    internal static async Task ReconnectAsync(CancellationToken token)
    {
        await using var network = new DemoNetwork();
        var db = await FactoryAsync(FirstCount, token).ConfigureAwait(false);
        var server = Publish(db, network.A);
        var online = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(async stop =>
        {
            attempts++;
            if (attempts > 1)
            {
                await online.Task.WaitAsync(stop).ConfigureAwait(false);
            }

            return await network.ConnectAsync(server, network.A, stop).ConfigureAwait(false);
        });

        await using var watch = link.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
        var last = await ReadAsync(watch, FirstCount).ConfigureAwait(false);
        network.Disconnect();
        await Console.Out.WriteLineAsync($"Offline. Last known count {last} is stale.".AsMemory(), token).ConfigureAwait(false);
        await db.ExecuteSqlAsync("UPDATE production SET units = 46", token).ConfigureAwait(false);
        online.SetResult();
        var current = await ReadAsync(watch, RecoveredCount).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Live again with {current} units.".AsMemory(), token).ConfigureAwait(false);
    }

    /// <summary>Creates the local shift record and settings.</summary>
    /// <param name="units">Starting total.</param>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Host-owned local database.</returns>
    private static async Task<Database> FactoryAsync(long units, CancellationToken token)
    {
        var db = new Database();
        await db.ExecuteSqlAsync("CREATE TABLE production (units BIGINT, revision BIGINT)", token).ConfigureAwait(false);
        await db.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"INSERT INTO production VALUES ({units}, 0)"), token).ConfigureAwait(false);
        return db;
    }

    /// <summary>Registers the current shift query for one client.</summary>
    /// <param name="db">Factory database.</param>
    /// <param name="reader">Allowed client fingerprint.</param>
    /// <returns>Reusable host endpoint.</returns>
    private static DatabaseLinkServer Publish(Database db, string reader) => new(
        db,
        new Dictionary<string, string> { [Total] = "SELECT units FROM production" },
        new Dictionary<string, string>(),
        (id, name, _) => ValueTask.FromResult(id == reader && name == Total),
        subscriptions: [Total]);

    /// <summary>Waits for a pushed single-row result and checks the demo value.</summary>
    /// <param name="watch">Active cursor.</param>
    /// <param name="expected">Expected value.</param>
    /// <param name="column">Result column.</param>
    /// <returns>Observed integer.</returns>
    /// <exception cref="InvalidDataException">Unexpected snapshot.</exception>
    private static async Task<long> ReadAsync(IAsyncEnumerator<QueryObservation> watch, long expected, string column = "units")
    {
        if (!await watch.MoveNextAsync().ConfigureAwait(false) || watch.Current.Rows.Single()[column] is not long value || value != expected)
        {
            throw new InvalidDataException($"Expected {column} = {expected}.");
        }

        return value;
    }

    /// <summary>Validates and applies a newer revision without accepting remote SQL.</summary>
    /// <param name="factory">Receiving database.</param>
    /// <param name="plans">Settings subscription.</param>
    /// <param name="site">Expected site number.</param>
    /// <param name="token">Demo deadline.</param>
    /// <returns>Completion of the local write.</returns>
    /// <exception cref="InvalidDataException">Missing or misdirected settings.</exception>
    private static async Task ApplyAsync(Database factory, IAsyncEnumerator<QueryObservation> plans, long site, CancellationToken token)
    {
        if (!await plans.MoveNextAsync().ConfigureAwait(false)
            || plans.Current.Rows.Single() is not { } row
            || row["site"] is not long target || target != site
            || row["revision"] is not long revision || revision <= 0)
        {
            throw new InvalidDataException("Invalid settings snapshot.");
        }

        var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"UPDATE production SET revision = {revision} WHERE revision < {revision}");
        var changed = await factory.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Site {site} received revision {revision}. Rows updated = {changed}.".AsMemory(), token).ConfigureAwait(false);
    }
}
