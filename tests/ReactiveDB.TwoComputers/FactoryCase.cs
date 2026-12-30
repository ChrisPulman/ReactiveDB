// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ReactiveDB.TwoComputers;

/// <summary>Runs the FactorySites sample as separate processes: central on the host and factory A on the checker.</summary>
internal static class FactoryCase
{
    /// <summary>Central role name.</summary>
    private const string Central = "central";

    /// <summary>Factory role name.</summary>
    private const string Factory = "a";

    /// <summary>Operator command that ends a site.</summary>
    private const string Quit = "quit";

    /// <summary>Operator command that approves the next recipe revision.</summary>
    private const string Approve = "approve a";

    /// <summary>Operator command that adds one unit.</summary>
    private const string Produce = "produce";

    /// <summary>State of a new central site.</summary>
    private const string EmptyRow = "Site 1  units=0  revision=6";

    /// <summary>State of central after the first total of factory A.</summary>
    private const string FirstTotalRow = "Site 1  units=42  revision=6";

    /// <summary>State after the first approval.</summary>
    private const string RecipeRow = "Site 1  units=42  revision=7";

    /// <summary>State after one more unit.</summary>
    private const string ProducedRow = "Site 1  units=43  revision=7";

    /// <summary>State after the unit that factory A produces while central is stopped.</summary>
    private const string OutageRow = "Site 1  units=44  revision=7";

    /// <summary>State after the second approval.</summary>
    private const string FinalRow = "Site 1  units=44  revision=8";

    /// <summary>Case time limit in minutes.</summary>
    private const int TimeoutMinutes = 4;

    /// <summary>Registers the factory acceptance scenario.</summary>
    /// <param name="cases">Destination cases.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Register(List<AcceptanceCase> cases) =>
        cases.Add(new("8 FactorySites", HostAsync, CheckAsync, TimeSpan.FromMinutes(TimeoutMinutes)));

    /// <summary>Runs central, stops it while factory A continues, and restarts it.</summary>
    /// <param name="context">Participant resources.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Host evidence.</returns>
    /// <exception cref="InvalidOperationException">Central started with one factory without the explicit choice.</exception>
    private static async Task<string> HostAsync(CaseContext context, CancellationToken token)
    {
        var directory = Path.Combine(context.WorkDirectory, Central);
        var password = CreatePassword();
        try
        {
            await EnrollAsync(context, directory, Central, password, context.Port, token);
            await using (var refused = SiteProcess.Start(context.Processes, Central, password, "run", directory))
            {
                var message = await refused.ExitAsync(1, token);
                if (!message.Contains("Missing site peer b", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Central gave no clear message for the missing factory. {message}");
                }
            }

            await ConfigureAsync(directory, context.BindAddress, Factory, token);
            await using (var central = SiteProcess.Start(context.Processes, Central, password, "run", directory))
            {
                await central.RowAsync(EmptyRow, token);
                await context.Control.SendAsync("central started", token);
                await central.RowAsync(FirstTotalRow, token);
                await central.EnterAsync(Approve, token);
                await central.RowAsync(RecipeRow, token);
                await ExpectAsync(context, "recipe received", token);
                await central.RowAsync(ProducedRow, token);
                await central.EnterAsync(Quit, token);
                _ = await central.ExitAsync(0, token);
            }

            await context.Control.SendAsync("central stopped", token);
            await ExpectAsync(context, "worked alone", token);
            var started = Stopwatch.GetTimestamp();
            await using var restarted = SiteProcess.Start(context.Processes, Central, password, "run", directory);

            // The first row is the stored state, so the next one can only come from factory A.
            await restarted.RowAsync(ProducedRow, token);
            await restarted.RowAsync(OutageRow, token);
            context.Measurements["catchUpMs"] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            await restarted.EnterAsync(Approve, token);
            await restarted.RowAsync(FinalRow, token);
            await ExpectAsync(context, "factory finished", token);
            await restarted.EnterAsync(Quit, token);
            _ = await restarted.ExitAsync(0, token);
            return "Central created its own keys and refused to start without factory B until site.json named only A. "
                + "It received totals 42 and 43, and after its restart the total 44 from the outage.";
        }
        finally
        {
            DeleteSite(directory);
        }
    }

    /// <summary>Runs factory A before, during and after the outage of central.</summary>
    /// <param name="context">Participant resources.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Checker evidence.</returns>
    private static async Task<string> CheckAsync(CaseContext context, CancellationToken token)
    {
        var directory = Path.Combine(context.WorkDirectory, Factory);
        var password = CreatePassword();
        try
        {
            await EnrollAsync(context, directory, Factory, password, context.SitePort, token);
            await ConfigureAsync(directory, context.Control.LocalIpAddress, null, token);
            await ExpectAsync(context, "central started", token);
            await using var factory = SiteProcess.Start(context.Processes, Factory, password, "run", directory);
            await factory.StatusAsync("central link Connected", token);
            await factory.RowAsync(RecipeRow, token);
            await context.Control.SendAsync("recipe received", token);
            await factory.EnterAsync(Produce, token);
            await factory.RowAsync(ProducedRow, token);
            await ExpectAsync(context, "central stopped", token);
            await factory.StatusAsync("central link Reconnecting", token);
            await factory.EnterAsync(Produce, token);
            await factory.RowAsync(OutageRow, token);
            await context.Control.SendAsync("worked alone", token);
            await factory.StatusAsync("central link Connected", token);
            await factory.RowAsync(FinalRow, token);
            await factory.EnterAsync(Quit, token);
            _ = await factory.ExitAsync(0, token);
            await context.Control.SendAsync("factory finished", token);
            return "Factory A created its own keys, and only public files were exchanged. It received recipe 7, "
                + "committed unit 44 while central was stopped, and received recipe 8 after the restart.";
        }
        finally
        {
            DeleteSite(directory);
        }
    }

    /// <summary>Creates the local keys, exchanges the public files and imports the file of the peer.</summary>
    /// <param name="context">Participant resources.</param>
    /// <param name="directory">New site directory.</param>
    /// <param name="role">Local site.</param>
    /// <param name="password">Local key password.</param>
    /// <param name="port">Listener port of the local site.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the import.</returns>
    private static async Task EnrollAsync(CaseContext context, string directory, string role, string password, int port, CancellationToken token)
    {
        await using (var enroll = SiteProcess.Start(context.Processes, role, password, "enroll", directory, role, context.LocalDnsName, port.ToString(CultureInfo.InvariantCulture)))
        {
            _ = await enroll.ExitAsync(0, token);
        }

        var content = await File.ReadAllBytesAsync(Path.Combine(directory, $"{role}.public.json"), token);
        await context.Control.SendAsync(new PublicFile(content, Convert.ToHexString(SHA256.HashData(content))), token);
        var peer = await context.Control.ReceiveAsync<PublicFile>(token);
        var path = Path.Combine(directory, "peer.public.json");
        await File.WriteAllBytesAsync(path, peer.Content, token);
        await using var import = SiteProcess.Start(context.Processes, role, password, "import", directory, path, peer.Sha256);
        _ = await import.ExitAsync(0, token);
    }

    /// <summary>Edits site.json as the operator does: the listener address and, for central, the only factory.</summary>
    /// <param name="directory">Site directory.</param>
    /// <param name="bind">Local listener address.</param>
    /// <param name="factory">Only factory of central, or null for a factory site.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the file was written.</returns>
    private static async Task ConfigureAsync(string directory, IPAddress bind, string? factory, CancellationToken token)
    {
        var path = Path.Combine(directory, "site.json");
        var site = JsonNode.Parse(await File.ReadAllBytesAsync(path, token))!;
        site[nameof(bind)] = bind.ToString();
        if (factory is not null)
        {
            site["factories"] = new JsonArray(factory);
        }

        await File.WriteAllTextAsync(path, site.ToJsonString(), token);
    }

    /// <summary>Creates a random password that exists only during the case.</summary>
    /// <returns>The password.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string CreatePassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(SHA256.HashSizeInBytes));

    /// <summary>Deletes the private keys and the database of a finished site.</summary>
    /// <param name="directory">Site directory of this case.</param>
    private static void DeleteSite(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Requires the next coordination message to match the expected phase.</summary>
    /// <param name="context">Coordination channel.</param>
    /// <param name="expected">Required phase.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after a valid message.</returns>
    /// <exception cref="InvalidOperationException">The message names another phase.</exception>
    private static async Task ExpectAsync(CaseContext context, string expected, CancellationToken token)
    {
        var actual = await context.Control.ReceiveAsync<string>(token);
        if (actual != expected)
        {
            throw new InvalidOperationException($"Factory control expected {expected}, received {actual}.");
        }
    }
}
