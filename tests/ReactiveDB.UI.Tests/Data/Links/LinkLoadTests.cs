// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks the server with clients that leave early, break connections or ask at the same time.</summary>
public sealed class LinkLoadTests
{
    /// <summary>A query that runs until it is stopped.</summary>
    private const string Endless = "SELECT count(*) AS n FROM range(100000000) a, range(100000) b";

    /// <summary>A query that answers at once.</summary>
    private static readonly SharedOperation Quick = new("quick", "SELECT 1", false);

    /// <summary>Longest wait for a quick answer while other tests use the same processors.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>A client that cancels stops the work on the computer of the owner, so that others are not blocked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsWhenClientsLeave()
    {
        const int clients = 6;
        var slow = new SharedOperation("slow", Endless, false) { Seconds = SharedOperation.DefaultSeconds * SharedOperation.DefaultSeconds };
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(slow, Quick);
        await using var ada = await fixture.ConnectAsync(identity);
        using var leaving = new CancellationTokenSource();
        var running = Array.ConvertAll(new int[clients], _ => Task.Run(() => ada.RunAsync(slow.Name, leaving.Token)));
        await Eventually.HoldsAsync(() => fixture.Host.Running() != 0);

        await leaving.CancelAsync();
        foreach (var task in running)
        {
            await Assert.That(async () => await task).Throws<OperationCanceledException>();
        }

        await Assert.That(await SessionReader.TextAsync(ada, Quick.Name).WaitAsync(Limit)).IsEqualTo("1");
        await Assert.That(await fixture.RequestsAsync(slow.Name)).Contains("Ada|slow||Failed: the client closed the connection before the answer was complete");
    }

    /// <summary>The list of activities says that a command was completed exactly when it has changed the data, also when its client left meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsWhatWasCompleted()
    {
        const int requests = 60;
        const int moments = 12;
        var count = new SharedOperation("count", "UPDATE counters SET n = n + 1", true);
        await using var fixture = await LinkFixture.StartAsync("CREATE TABLE counters (n INTEGER); INSERT INTO counters VALUES (0);");
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(count);
        await using var ada = await fixture.ConnectAsync(identity);
        for (var index = 0; index < requests; index++)
        {
            using var leaving = new CancellationTokenSource(TimeSpan.FromMilliseconds(index % moments));
            try
            {
                _ = await ada.RunAsync(count.Name, leaving.Token);
            }
            catch (Exception error) when (error is OperationCanceledException or UncertainCommandException)
            {
                // The client left before it had an answer, at a different moment each time. After the request was sent, the end is uncertain.
            }
        }

        await fixture.Host.DisposeAsync();
        var completed = Array.FindAll(fixture.Activity.Latest(), call => call.Operation == count.Name && !call.Result.StartsWith("Failed", StringComparison.Ordinal)).Length;
        await Assert.That(await SessionReader.TextAsync(fixture.Database, "SELECT n FROM counters")).IsEqualTo($"{completed}");
    }

    /// <summary>A request that is canceled ends as canceled at every moment, and never says that the server cannot be reached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsWhileConnecting()
    {
        const int requests = 3000;
        const int moments = 100;
        const int spins = 20;
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(Quick);
        await using var ada = await fixture.ConnectAsync(identity);
        for (var index = 0; index < requests; index++)
        {
            using var leaving = new CancellationTokenSource();
            using var ready = new ManualResetEventSlim();
            var pause = index % moments * spins;
            var canceling = Task.Run(() =>
            {
                ready.Set();
                Thread.SpinWait(pause);
                leaving.Cancel();
            });
            ready.Wait(CancellationToken.None);
            try
            {
                _ = await ada.RunAsync(Quick.Name, leaving.Token);
            }
            catch (OperationCanceledException)
            {
                // The other requests were quicker than their cancellation.
            }

            await canceling;
        }

        await Assert.That(ada.IsReachable.Value).IsTrue();
    }

    /// <summary>A server that closes during TLS has not told the client whether it accepted the certificate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsInterruptedHandshake()
    {
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var connection = new LinkConnection(new("Shop", [LinkAddresses.Localhost], port), identity);
        using var limit = new CancellationTokenSource(Limit);
        var connecting = connection.ListAsync(limit.Token);
        using var peer = await listener.AcceptTcpClientAsync(limit.Token);
        var hello = new byte[1];
        await peer.GetStream().ReadExactlyAsync(hello, limit.Token);
        peer.Client.Shutdown(SocketShutdown.Send);

        var error = await Assert.That(async () => await connecting).Throws<IOException>();
        await Assert.That(error?.Message).Contains($"localhost:{port}");
        await Assert.That(error?.Message).Contains("Activity");
        await Assert.That(error?.InnerException).IsTypeOf<IOException>();
    }

    /// <summary>Connections that break before they are served do not stop the server.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SurvivesBrokenConnections()
    {
        const int connections = 300;
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(Quick);
        for (var index = 0; index < connections; index++)
        {
            using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { LingerState = new(true, 0) };
            await socket.ConnectAsync(IPAddress.Loopback, fixture.Host.Port);
        }

        await using var ada = await fixture.ConnectAsync(identity).WaitAsync(Limit);
        await Assert.That(await SessionReader.TextAsync(ada, Quick.Name).WaitAsync(Limit)).IsEqualTo("1");
    }

    /// <summary>An address that does not work on this computer does not hide the next one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TriesNextAddress()
    {
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(Quick);
        await using var ada = await LinkSession.OpenAsync(new("Shop", ["::1", LinkAddresses.Localhost], fixture.Host.Port), identity, CancellationToken.None).WaitAsync(Limit);
        await Assert.That(await SessionReader.TextAsync(ada, Quick.Name)).IsEqualTo("1");
    }

    /// <summary>A port that a program uses on one kind of address only is not suggested.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsReallyFreePort()
    {
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var used = ((IPEndPoint)other.LocalEndpoint).Port;
        await Assert.That(LinkAddresses.FreePort(used)).IsNotEqualTo(used);
    }
}
