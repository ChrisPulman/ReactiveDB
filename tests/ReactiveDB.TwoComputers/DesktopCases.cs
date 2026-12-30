// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.TwoComputers;

/// <summary>Exercises production desktop adapters without opening a desktop window.</summary>
internal static class DesktopCases
{
    /// <summary>Published operation name.</summary>
    private const string Query = "desktop.items";

    /// <summary>Rows after the first pushed commit.</summary>
    private const int UpdatedRows = 2;

    /// <summary>Rows after restarting the host.</summary>
    private const int RecoveredRows = 3;

    /// <summary>Maximum duration in minutes.</summary>
    private const int TimeoutMinutes = 3;

    /// <summary>Registers the desktop acceptance scenario.</summary>
    /// <param name="cases">Destination cases.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Register(List<AcceptanceCase> cases) =>
        cases.Add(new("7 desktop sharing and dashboard", HostAsync, CheckAsync, TimeSpan.FromMinutes(TimeoutMinutes)));

    /// <summary>Publishes, changes, restarts and revokes a desktop database link.</summary>
    /// <param name="context">Participant resources.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Host evidence.</returns>
    private static async Task<string> HostAsync(CaseContext context, CancellationToken token)
    {
        await using var database = SourceFactory.CreateMemory(1);
        _ = await database.ExecuteAsync("CREATE TABLE items (id INTEGER); INSERT INTO items VALUES (1);", token);
        var operation = new SharedOperation(Query, "SELECT id FROM items ORDER BY id", false) { Columns = [new("id", "INTEGER")] };
        var client = new SharedClient(
            "Acceptance dashboard",
            context.PeerClientFingerprint,
            TimeProvider.System.GetUtcNow(),
            context.PeerClientCertificate.NotAfter) { Allowed = [Query] };
        using var activity = new LinkActivity();
        LinkHost Start() => LinkHost.Start(
            database,
            new(context.BindAddress, context.Port),
            Clone(context.ServerCertificate),
            [X509CertificateLoader.LoadCertificate(context.PeerClientCertificate.RawData)],
            new([operation], [client]),
            activity);
        var host = Start();
        try
        {
            await context.Control.SendAsync("ready", token);
            await ExpectAsync(context, "initial", token);
            _ = await database.ExecuteAsync("INSERT INTO items VALUES (2)", token);
            await ExpectAsync(context, "updated", token);
            var started = Stopwatch.GetTimestamp();
            await host.DisposeAsync();
            var shutdown = Stopwatch.GetElapsedTime(started);
            await context.Control.SendAsync("stopped", token);
            await ExpectAsync(context, "unreachable", token);
            host = Start();
            _ = await database.ExecuteAsync("INSERT INTO items VALUES (3)", token);
            await context.Control.SendAsync("restarted", token);
            await ExpectAsync(context, "recovered", token);
            host.Update(new([operation], [client with { IsRevoked = true }]));
            await context.Control.SendAsync("revoked", token);
            await ExpectAsync(context, "refused", token);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"LinkHost pushed two commits; shutdown drained in {shutdown.TotalMilliseconds:F0} ms; same-port restart and revocation completed.");
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    /// <summary>Imports a local invitation and observes the production dashboard across failures.</summary>
    /// <param name="context">Participant resources.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Checker evidence.</returns>
    /// <exception cref="InvalidOperationException">The desktop session does not publish the live query.</exception>
    private static async Task<string> CheckAsync(CaseContext context, CancellationToken token)
    {
        await ExpectAsync(context, "ready", token);
        var imported = await ImportAsync(context, token);
        await using var session = await LinkSession.OpenAsync(imported.Target, imported.Identity(), token);
        if (!session.SupportsLiveQueries || session.Find(Query) is null)
        {
            throw new InvalidOperationException("Desktop invitation did not expose the published live query.");
        }

        var updates = Channel.CreateUnbounded<TileState>();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), TimeProvider.System);
        feed.Replace([new("acceptance", "Remote items", TileKind.Table, TileSource.Of(session), Query, Seconds: DashboardTile.MostSeconds)]);
        feed.Resume();
        await RowsAsync(updates.Reader, 1, token);
        await context.Control.SendAsync("initial", token);
        var started = Stopwatch.GetTimestamp();
        await RowsAsync(updates.Reader, UpdatedRows, token);
        var push = Stopwatch.GetElapsedTime(started);
        await context.Control.SendAsync("updated", token);
        await CheckInterruptionAsync(context, session, updates.Reader, token);
        await RowsAsync(updates.Reader, RecoveredRows, token);
        await context.Control.SendAsync("recovered", token);
        await CheckRevocationAsync(context, session, updates.Reader, token);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Invitation imported; dashboard received 1/2/3 rows with {DashboardTile.MostSeconds}s refresh; push in {push.TotalMilliseconds:F0} ms; recovery and revocation verified.");
    }

    /// <summary>Assembles and imports an encrypted invitation entirely on its recipient.</summary>
    /// <param name="context">Local identity and public host metadata.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Imported production invitation.</returns>
    private static async Task<LinkInvitation> ImportAsync(CaseContext context, CancellationToken token)
    {
        var invitation = new LinkInvitation(
            "Acceptance desktop",
            "Acceptance dashboard",
            [context.HostName],
            context.Port,
            context.PeerDnsName,
            LinkFingerprint.Of(context.PeerServerCertificate),
            context.PeerServerCertificate.RawData,
            context.ClientCertificate.Export(X509ContentType.Pkcs12),
            context.ClientCertificate.NotAfter);
        var password = LinkInvitationFile.CreatePassword();
        var path = Path.Combine(context.WorkDirectory, "desktop-acceptance.rdblink");
        await File.WriteAllBytesAsync(path, LinkInvitationFile.Write(invitation, password), token);
        try
        {
            return LinkInvitationFile.Read(path, password);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks retained rows and failed requests before allowing the host to restart.</summary>
    /// <param name="context">Coordination channel.</param>
    /// <param name="session">Production remote session.</param>
    /// <param name="updates">Dashboard states.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after restart notification.</returns>
    /// <exception cref="InvalidOperationException">The interrupted dashboard loses its rows or the stopped host answers.</exception>
    private static async Task CheckInterruptionAsync(CaseContext context, LinkSession session, ChannelReader<TileState> updates, CancellationToken token)
    {
        await ExpectAsync(context, "stopped", token);
        var interrupted = await ErrorAsync(updates, token);
        if (interrupted.Result?.Rows.Length != UpdatedRows)
        {
            throw new InvalidOperationException("Disconnected dashboard did not retain its last committed rows.");
        }

        try
        {
            await session.ReconnectAsync(token);
            throw new InvalidOperationException("Stopped desktop host still answered.");
        }
        catch (IOException)
        {
            await context.Control.SendAsync("unreachable", token);
        }

        await ExpectAsync(context, "restarted", token);
    }

    /// <summary>Requires both authentication refusal and a dashboard error after revocation.</summary>
    /// <param name="context">Coordination channel.</param>
    /// <param name="session">Production remote session.</param>
    /// <param name="updates">Dashboard states.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after refusal acknowledgement.</returns>
    /// <exception cref="InvalidOperationException">The revoked invitation retains access.</exception>
    private static async Task CheckRevocationAsync(CaseContext context, LinkSession session, ChannelReader<TileState> updates, CancellationToken token)
    {
        await ExpectAsync(context, "revoked", token);
        try
        {
            await session.ReconnectAsync(token);
            throw new InvalidOperationException("Revoked desktop invitation retained access.");
        }
        catch (AuthenticationException)
        {
            _ = await ErrorAsync(updates, token);
            await context.Control.SendAsync("refused", token);
        }
    }

    /// <summary>Waits for a visible dashboard failure.</summary>
    /// <param name="updates">Dashboard states.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>The failed state.</returns>
    private static async Task<TileState> ErrorAsync(ChannelReader<TileState> updates, CancellationToken token)
    {
        while (true)
        {
            var state = await updates.ReadAsync(token);
            if (state.Error is not null)
            {
                return state;
            }
        }
    }

    /// <summary>Waits for a successful dashboard snapshot and validates all row values.</summary>
    /// <param name="updates">Dashboard states.</param>
    /// <param name="count">Required row count.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after matching rows.</returns>
    /// <exception cref="InvalidOperationException">A dashboard row contains an unexpected value.</exception>
    private static async Task RowsAsync(ChannelReader<TileState> updates, int count, CancellationToken token)
    {
        while (true)
        {
            var state = await updates.ReadAsync(token);
            if (state.Error is not null || state.Result is not { } result || result.Rows.Length != count)
            {
                continue;
            }

            for (var index = 0; index < count; index++)
            {
                if (Convert.ToInt32(result.Rows[index][0], CultureInfo.InvariantCulture) != index + 1)
                {
                    throw new InvalidOperationException("Dashboard rows contained unexpected values.");
                }
            }

            return;
        }
    }

    /// <summary>Creates an independently owned identity using platform key storage.</summary>
    /// <param name="certificate">Local private identity.</param>
    /// <returns>Owned certificate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static X509Certificate2 Clone(X509Certificate2 certificate) =>
        X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);

    /// <summary>Requires the next coordination message to match the expected phase.</summary>
    /// <param name="context">Coordination channel.</param>
    /// <param name="expected">Required phase.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after a valid message.</returns>
    /// <exception cref="InvalidOperationException">The coordination message does not match the expected phase.</exception>
    private static async Task ExpectAsync(CaseContext context, string expected, CancellationToken token)
    {
        var actual = await context.Control.ReceiveAsync<string>(token);
        if (actual != expected)
        {
            throw new InvalidOperationException($"Desktop control expected {expected}, received {actual}.");
        }
    }
}
