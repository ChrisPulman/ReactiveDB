// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks that a command without an answer is called uncertain exactly when it can have been sent.</summary>
public sealed class LinkUncertaintyTests
{
    /// <summary>Shared command.</summary>
    private const string Add = "items.add";

    /// <summary>Turns the listed query into a command.</summary>
    private const string BecomesCommand = "UPDATE listed SET kind = 'command'";

    /// <summary>What the user has to know about a command without an answer.</summary>
    private const string Warning = "The command may have been executed, so check the data before you run it again.";

    /// <summary>Part of the status line for such a command.</summary>
    private const string Uncertain = "may have been executed";

    /// <summary>Start of the status line after a cancellation.</summary>
    private const string Canceled = "Canceled after ";

    /// <summary>Longest wait for a step.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>A command that is canceled before it was sent is only canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsBeforeSending()
    {
        await using var server = await StartAsync();
        await using var session = await ConnectAsync(server);
        var (reached, release) = (Signal(), Signal());
        server.Accepted = () => PauseAsync(reached, release);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await reached.Task.WaitAsync(Limit);
        run.Cancel();
        await run.Completion.WaitAsync(Limit);
        release.SetResult();
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Canceled);
        await Assert.That(RunText.Outcome(run)).StartsWith(Canceled);
        await Assert.That(await CountAsync(server)).IsEqualTo(0);
    }

    /// <summary>A command that is canceled after it was sent, or while the client asks why no answer came, may have been executed.</summary>
    /// <param name="losses">Connections without an answer. The last one waits until the user has canceled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task WarnsWhenCanceledAfterSending(int losses)
    {
        await using var server = await StartAsync();
        await using var session = await ConnectAsync(server);
        var (reached, release, lost) = (Signal(), Signal(), 0);
        server.Losing = _ =>
        {
            lost++;
            return lost == losses ? PauseAsync(reached, release) : Task.CompletedTask;
        };
        server.LoseAnswers(losses);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await reached.Task.WaitAsync(Limit);
        run.Cancel();
        await run.Completion.WaitAsync(Limit);
        release.SetResult();
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Failed);
        await Assert.That(run.Error).IsEqualTo($"You stopped waiting before Shop confirmed '{Add}'. {Warning}");
        await Assert.That(RunText.Outcome(run)).Contains(Uncertain);
        await Assert.That(session.IsReachable.Value).IsTrue();
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>A command whose answer has arrived is certain, also when the user cancels then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsAnswersThatArrivedBeforeTheCancellation()
    {
        await using var server = await StartAsync();
        await using var session = await ConnectAsync(server);
        var (answered, release) = (Signal(), Signal());
        await using var run = new QueryRun(
            session.OpenChannel(),
            Add,
            ExecutionOptions.Everything,
            track: async (receive, token) =>
            {
                await receive(token);
                await PauseAsync(answered, release);
            });
        await answered.Task.WaitAsync(Limit);
        run.Cancel();
        release.SetResult();
        await run.Completion.WaitAsync(Limit);
        await Assert.That(run.Failure).IsNull();
        await Assert.That(run.Affected).IsEqualTo(1);
        await Assert.That(run.Outcomes).HasSingleItem();
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Completed);
        await Assert.That(RunText.Outcome(run)).StartsWith("1 row changed in ");
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>A command whose answer makes no sense may have been executed.</summary>
    /// <param name="answer">Answer after the byte for success, or null for a message with an impossible length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("no")]
    [Arguments("\"1\"")]
    [Arguments("1.5")]
    [Arguments(null)]
    public async Task WarnsAboutInvalidAnswers(string? answer)
    {
        await using var server = await StartAsync();
        await using var session = await ConnectAsync(server);
        server.Losing = async stream => await stream.WriteAsync(Frame(answer));
        server.LoseAnswers(1);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await run.Completion.WaitAsync(Limit);
        await Assert.That(run.Error).IsEqualTo($"The answer of Shop to '{Add}' cannot be read. {Warning}");
        await Assert.That(RunText.Outcome(run)).Contains(Uncertain);
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>A command may have been executed when the server disappears before its answer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WarnsWhenTheServerDisappears()
    {
        await using var server = await StartAsync();
        await using var session = await ConnectAsync(server);
        server.Losing = _ =>
        {
            // The port stays in use, so that no other test answers there. Later connections end before the server shows who it is.
            server.Accepted = static () => throw new IOException();
            return Task.CompletedTask;
        };
        server.LoseAnswers(1);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await run.Completion.WaitAsync(Limit);
        await Assert.That(run.Error).StartsWith($"The connection to Shop was lost while '{Add}' was running. {Warning}");
        await Assert.That(RunText.Outcome(run)).Contains(Uncertain);
        await Assert.That(session.IsReachable.Value).IsFalse();
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>A query that the owner has replaced by a command, or removed, may have been executed as a command when its answer is missing.</summary>
    /// <param name="change">Change of the list after the client has read it.</param>
    /// <param name="answer">Unreadable answer, or null when none comes.</param>
    /// <param name="message">Beginning of the explanation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BecomesCommand, null, $"Shop did not confirm '{Add}'. {Warning}")]
    [Arguments("DELETE FROM listed", null, $"Shop did not confirm '{Add}'. {Warning}")]
    [Arguments(BecomesCommand, "no", $"The answer of Shop to '{Add}' cannot be read. {Warning}")]
    public async Task WarnsWhenAQueryBecameACommand(string change, string? answer, string message)
    {
        await using var server = await StartChangingAsync();
        await using var session = await ConnectAsync(server);
        _ = await server.Database.ExecuteSqlAsync(change, CancellationToken.None);
        server.Losing = async stream =>
        {
            if (answer is not null)
            {
                await stream.WriteAsync(Frame(answer));
            }
        };
        server.LoseAnswers(1);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await run.Completion.WaitAsync(Limit);
        await Assert.That(run.Error).StartsWith(message);
        await Assert.That(RunText.Outcome(run)).Contains(Uncertain);
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>A query that is canceled after it was sent can still run on the server, and the text does not hide this.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsThatACanceledQueryCanGoOn()
    {
        await using var server = await StartChangingAsync();
        await using var session = await ConnectAsync(server);
        var (reached, release) = (Signal(), Signal());
        server.Losing = _ => PauseAsync(reached, release);
        server.LoseAnswers(1);
        await using var run = new QueryRun(session.OpenChannel(), Add, ExecutionOptions.Everything);
        await reached.Task.WaitAsync(Limit);
        run.Cancel();
        await run.Completion.WaitAsync(Limit);
        release.SetResult();
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Canceled);
        await Assert.That(RunText.Outcome(run)).StartsWith(Canceled).And.EndsWith("The server may still finish the request.");
    }

    /// <summary>An export or a chart asks for the rows of a query again without a question, so it never runs a command that has taken its name.</summary>
    /// <param name="isChart">Whether a chart asks instead of an export.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsNoRowsFromACommand(bool isChart)
    {
        await using var server = await StartChangingAsync();
        await using var session = await ConnectAsync(server);
        _ = await server.Database.ExecuteSqlAsync(BecomesCommand, CancellationToken.None);
        var rows = isChart
            ? ChartSource.ReadAsync(session, Add, CancellationToken.None)
            : TransferSource.ReadAsync(session, Add, null, new(), CancellationToken.None);
        var error = await Assert.That(async () => await rows.CountAsync()).Throws<InputException>();
        await Assert.That(error!.Message).IsEqualTo($"'{Add}' is a command now, so it was not run. To run it, open it from the explorer.");
        await Assert.That(await CountAsync(server)).IsEqualTo(0);
    }

    /// <summary>When the connection was lost during a request, the refusal to repeat it tells that the first request may have changed the data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemembersALostRequest()
    {
        await using var server = await StartChangingAsync();
        await using var session = await ConnectAsync(server);
        server.Losing = _ =>
        {
            server.Accepted = static () => throw new IOException();
            return Task.CompletedTask;
        };
        server.LoseAnswers(1);
        await Assert.That(() => session.RunAsync(Add, CancellationToken.None)).Throws<IOException>().WithMessageContaining("was lost while");
        server.Accepted = null;
        _ = await server.Database.ExecuteSqlAsync(BecomesCommand, CancellationToken.None);
        await Assert.That(() => ReadAsync(session)).Throws<InputException>().WithMessageContaining("An earlier request got no answer. It may have been executed as a command, so check the data.");
        await Assert.That(await CountAsync(server)).IsEqualTo(1);
    }

    /// <summary>Asks for the rows of the operation like an export.</summary>
    /// <param name="session">Remote session.</param>
    /// <returns>Number of rows.</returns>
    private static async Task<int> ReadAsync(LinkSession session) => await TransferSource.ReadAsync(session, Add, null, new(), CancellationToken.None).CountAsync();

    /// <summary>Starts a server that lists its command as a query, as a client sees it that read the list before a change.</summary>
    /// <returns>The running server, whose list is a table.</returns>
    private static async Task<LinkServer> StartChangingAsync()
    {
        var server = LinkServer.Start(new() { [LinkProtocol.ListOperation] = "SELECT name, kind FROM listed" }, new() { [Add] = "INSERT INTO items VALUES (1)" });
        _ = await server.Database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
        _ = await server.Database.ExecuteSqlAsync("CREATE TABLE listed (name VARCHAR, kind VARCHAR)", CancellationToken.None);
        _ = await server.Database.ExecuteSqlAsync($"INSERT INTO listed VALUES ('{Add}', 'query')", CancellationToken.None);
        return server;
    }

    /// <summary>Creates a signal.</summary>
    /// <returns>The signal.</returns>
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Tells that a step was reached, and waits until the test continues.</summary>
    /// <param name="reached">Set at once.</param>
    /// <param name="release">Ends the wait.</param>
    /// <returns>Completion of the wait.</returns>
    private static Task PauseAsync(TaskCompletionSource reached, TaskCompletionSource release)
    {
        _ = reached.TrySetResult();
        return release.Task.WaitAsync(Limit);
    }

    /// <summary>Writes an answer as the protocol does.</summary>
    /// <param name="answer">Answer, or null for a message with an impossible length.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Frame(string? answer)
    {
        var text = Encoding.UTF8.GetBytes(answer ?? string.Empty);
        var frame = new byte[sizeof(int) + 1 + text.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, answer is null ? int.MaxValue : 1 + text.Length);
        text.CopyTo(frame, sizeof(int) + 1);
        return frame;
    }

    /// <summary>Starts a server with one command.</summary>
    /// <returns>The running server.</returns>
    private static async Task<LinkServer> StartAsync()
    {
        var list = new Dictionary<string, string> { [LinkProtocol.ListOperation] = $"SELECT '{Add}' AS name, 'command' AS kind" };
        var server = LinkServer.Start(list, new() { [Add] = "INSERT INTO items VALUES (1)" });
        _ = await server.Database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
        return server;
    }

    /// <summary>Connects a client.</summary>
    /// <param name="server">Server.</param>
    /// <returns>The remote session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<LinkSession> ConnectAsync(LinkServer server) => LinkSession.OpenAsync(
        new("Shop", [LinkAddresses.Localhost], server.Port),
        new(
            X509CertificateLoader.LoadPkcs12(server.Certificates.Client.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable),
            [X509CertificateLoader.LoadCertificate(server.Certificates.Root.RawData)]),
        CancellationToken.None);

    /// <summary>Counts how often the command was executed.</summary>
    /// <param name="server">Server.</param>
    /// <returns>Number of rows.</returns>
    private static async Task<long> CountAsync(LinkServer server) => await server.Database.Current.QuerySql("SELECT id FROM items", CancellationToken.None).LongCountAsync();
}
