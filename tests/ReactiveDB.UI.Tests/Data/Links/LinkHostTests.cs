// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks the server of the application with real clients over mutual TLS.</summary>
public sealed class LinkHostTests
{
    /// <summary>Script of the shared table.</summary>
    private const string Items = "CREATE TABLE items (id INTEGER, name VARCHAR); INSERT INTO items VALUES (1, 'Pen'), (2, 'Ink'), (3, 'Cap');";

    /// <summary>Name of the shared query.</summary>
    private const string ListName = "items.list";

    /// <summary>Name of the shared command.</summary>
    private const string ClearName = "items.clear";

    /// <summary>Name of an operation that cannot run.</summary>
    private const string BrokenName = "broken";

    /// <summary>Name of an operation that is not enabled.</summary>
    private const string HiddenName = "hidden";

    /// <summary>Name of the query with values of every type.</summary>
    private const string TypesName = "types";

    /// <summary>Rows of an answer that does not fit into a message.</summary>
    private const int ManyRows = 5000;

    /// <summary>Row limit of the restricted query.</summary>
    private const int Limit = 2;

    /// <summary>Name of a query with too much text.</summary>
    private const string LargeName = "large";

    /// <summary>Result of a request with a withdrawn certificate.</summary>
    private const string Withdrawn = "Refused: this certificate was withdrawn or never invited";

    /// <summary>Position of the binary column in the query with every type.</summary>
    private const int BytesColumn = 8;

    /// <summary>Shared query.</summary>
    private static readonly SharedOperation List = new(ListName, "SELECT id, name FROM items ORDER BY id", false, "All items") { Columns = [new("id", "INTEGER"), new("name", "VARCHAR")] };

    /// <summary>Shared command.</summary>
    private static readonly SharedOperation Clear = new(ClearName, "DELETE FROM items WHERE id = 1; DELETE FROM items WHERE id = 2;", true);

    /// <summary>A client sees and runs what it may, and the owner sees who did what.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RunsAllowedOperations()
    {
        await using var fixture = await LinkFixture.StartAsync(Items, List with { Rows = Limit }, Clear, new(HiddenName, "SELECT 1", false) { IsEnabled = false });
        var (_, identity) = fixture.Invite("Ada");
        var (_, limited) = fixture.Invite("Bob", [ListName]);
        fixture.Update(List with { Rows = Limit }, Clear, new(HiddenName, "SELECT 1", false) { IsEnabled = false });
        await using var ada = await fixture.ConnectAsync(identity);
        await using var bob = await fixture.ConnectAsync(limited);
        await Assert.That(string.Join(", ", Array.ConvertAll([.. (await SessionReader.ItemsAsync(ada, null)).Values], static item => $"{item.Name} {item.Detail}")))
            .IsEqualTo("items.list All items, items.clear command");
        await Assert.That((await SessionReader.ItemsAsync(bob, null)).Count).IsEqualTo(1);
        await Assert.That(ada.Find(ListName)!.Rows).IsEqualTo(Limit);
        await Assert.That(await SessionReader.TextAsync(bob, ListName)).IsEqualTo("1|Pen;2|Ink");
        await Assert.That(() => SessionReader.TextAsync(bob, ClearName)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SessionReader.TextAsync(bob, HiddenName)).Throws<UnauthorizedAccessException>();
        await Assert.That(await SessionReader.TextAsync(ada, ClearName)).IsEqualTo("affected 2");
        await Assert.That(await SessionReader.TextAsync(ada, ListName)).IsEqualTo("3|Cap");
        string[] expected =
        [
            "Ada|reactivedb.operations|2|OK",
            "Bob|reactivedb.operations|1|OK",
            "Bob|items.list|2|First 2 rows, the limit of this operation",
            "Bob|items.clear||Denied: not allowed for this client",
            "Bob|hidden||Denied: not shared",
            "Ada|items.clear|2|OK",
            "Ada|items.list|1|OK",
        ];
        await Assert.That((await fixture.RequestsAsync(expected)).Length).IsEqualTo(expected.Length);
    }

    /// <summary>Every SQL type arrives, and types that JSON does not know are restored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SendsEveryType()
    {
        const string sql = """
            SELECT DATE '2026-01-31' AS day, TIME '12:30:00' AS clock, TIMESTAMP '2026-01-31 12:30:00' AS moment, 12345678901234567890123456789012345678::HUGEINT AS big,
            1.50::DECIMAL(10, 2) AS price, 'NaN'::DOUBLE AS nothing, [1, 2] AS list, {'a': 1} AS structure, 'ab'::BLOB AS bytes, NULL AS empty
            """;
        SharedColumn[] columns = [new("day", "DATE"), new("clock", "TIME"), new("moment", "TIMESTAMP"), new("big", "HUGEINT"), new("price", "DECIMAL(10,2)"), new("bytes", "BLOB")];
        await using var fixture = await LinkFixture.StartAsync(string.Empty, new SharedOperation(TypesName, sql, false) { Columns = columns });
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(new SharedOperation(TypesName, sql, false) { Columns = columns });
        await using var session = await fixture.ConnectAsync(identity);
        await Assert.That((await LinkRunner.RunAsync(fixture.Database, new(TypesName, sql, false), CancellationToken.None)).Rows).IsEqualTo(1);
        var row = await SessionReader.FirstAsync(session, TypesName);
        await Assert.That(string.Join(' ', Array.ConvertAll(row, static value => value?.GetType().Name ?? "null")))
            .IsEqualTo("DateOnly TimeOnly DateTime Int128 Decimal null String String Byte[] null");
        await Assert.That(string.Join('|', Array.ConvertAll(row[..BytesColumn], static value => CellText.Format(value ?? "null"))))
            .IsEqualTo("2026-01-31|12:30:00|2026-01-31 12:30:00|12345678901234567890123456789012345678|1.50|null|[1, 2]|{\"a\": 1}");
        await Assert.That((byte[])row[BytesColumn]!).IsEquivalentTo("ab"u8.ToArray());
    }

    /// <summary>The dates of a view keep their type, although the view has no declared types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresDatesOfViews()
    {
        const string sql = "SELECT * FROM months ORDER BY month";
        const string views = """
            CREATE TABLE sales (placed TIMESTAMP);
            INSERT INTO sales VALUES (TIMESTAMP '2026-01-31 12:30:00');
            CREATE VIEW months AS SELECT date_trunc('month', placed) AS month FROM sales;
            """;
        await using var fixture = await LinkFixture.StartAsync(views);
        var columns = await LinkCheck.ColumnsAsync(fixture.Database, sql, CancellationToken.None);
        await Assert.That(string.Join(", ", columns)).IsEqualTo("SharedColumn { Name = month, Type = TIMESTAMP }");
        var answer = await LinkRunner.RunAsync(fixture.Database, new(TypesName, sql, false), CancellationToken.None);
        var rows = LinkResponse.Read(TypesName, answer.Data.ToArray(), columns, CancellationToken.None).Rows!;
        await Assert.That((await rows.Rows.FirstAsync())[0]).IsTypeOf<DateTime>();
    }

    /// <summary>A withdrawn client loses its connection and cannot come back, while others continue.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RevokesAtOnce()
    {
        await using var fixture = await LinkFixture.StartAsync(Items, List);
        var (client, identity) = fixture.Invite("Ada");
        var (_, other) = fixture.Invite("Bob");
        fixture.Update(List);
        await using var ada = await fixture.ConnectAsync(identity);
        await using var bob = await fixture.ConnectAsync(other);
        fixture.Revoke(client, List);
        await Assert.That(() => SessionReader.TextAsync(ada, ListName)).Throws<AuthenticationException>().WithMessageContaining("refused the client certificate");
        await Assert.That(await SessionReader.TextAsync(bob, ListName)).IsEqualTo("1|Pen;2|Ink;3|Cap");
        await Assert.That((await fixture.RequestsAsync(Withdrawn)).Length).IsGreaterThan(Limit);
    }

    /// <summary>A running operation ends when its client is withdrawn or its time is over.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsRunningOperations()
    {
        const string endless = "SELECT count(*) AS n FROM range(100000000) a, range(100000) b";
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (client, identity) = fixture.Invite("Ada");
        var operation = new SharedOperation("slow", endless, false) { Seconds = 1 };
        fixture.Update(operation);
        await using var ada = await fixture.ConnectAsync(identity);
        await Assert.That(() => SessionReader.TextAsync(ada, operation.Name)).Throws<InvalidOperationException>().WithMessageContaining("failed on Shop");
        await Assert.That(await fixture.RequestsAsync(operation.Name)).Contains("Ada|slow||Failed: it took longer than the limit of 1 second");
        fixture.Update(operation with { Seconds = SharedOperation.DefaultSeconds });
        var running = Task.Run(() => SessionReader.TextAsync(ada, operation.Name));

        // An earlier connection can still be open, so only the work itself shows that the operation runs.
        await Eventually.HoldsAsync(() => fixture.Host.Running() == 1);
        fixture.Revoke(client, operation);
        await Assert.That(async () => await running).Throws<AuthenticationException>();
        const string withdrawn = "Ada|slow||Failed: the access was withdrawn while it was running";
        await Assert.That(await fixture.RequestsAsync(withdrawn)).Contains(withdrawn);
    }

    /// <summary>A request that arrives between the new rules and the end of its connection is refused like a withdrawn certificate, not like a missing permission.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesWithdrawnClientBeforeItsConnectionCloses()
    {
        await using var fixture = await LinkFixture.StartAsync(Items);
        var (client, identity) = fixture.Invite("Ada");
        var port = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stopping = new CancellationTokenSource();

        var serving = ServeWithdrawingAsync(fixture, client, port, stopping.Token);
        using var connection = new LinkConnection(new("Shop", [LinkAddresses.Localhost], await port.Task), identity);
        await Assert.That(() => connection.RunAsync(new(ListName, false, null), CancellationToken.None)).Throws<AuthenticationException>().WithMessageContaining("refused the client certificate");
        await stopping.CancelAsync();
        await serving;
        await Assert.That(await fixture.RequestsAsync(ListName)).Contains($"Ada|{ListName}||{Withdrawn}");
    }

    /// <summary>A failed operation, an answer that is too large and a wrong kind have clear reasons for the owner and none for the client.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecordsFailures()
    {
        await using var fixture = await LinkFixture.StartAsync(Items);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(
            new(BrokenName, "SELECT * FROM missing", false),
            new(LargeName, "SELECT repeat('x', 1000) AS text FROM range(5000)", false) { Rows = ManyRows },
            new("empty", "DELETE FROM items WHERE id = 9", false));
        await using var ada = await fixture.ConnectAsync(identity);
        await Assert.That(() => SessionReader.TextAsync(ada, BrokenName)).Throws<InvalidOperationException>();
        await Assert.That(() => SessionReader.TextAsync(ada, LargeName)).Throws<InvalidOperationException>().WithMessageContaining("1 MiB");
        var results = string.Join('\n', await fixture.RequestsAsync(LargeName));
        await Assert.That(results).Contains("missing");
        await Assert.That(results).Contains("larger than 1 MiB");
        await Assert.That(() => LinkRunner.RunAsync(fixture.Database, new("empty", "CREATE TABLE other (id INTEGER)", false), CancellationToken.None))
            .Throws<InvalidOperationException>().WithMessageContaining("Share it as a command");
    }

    /// <summary>Several statements of a command succeed or fail together, and a trial changes nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangesEverythingOrNothing()
    {
        await using var fixture = await LinkFixture.StartAsync(Items);
        var broken = new SharedOperation(BrokenName, "DELETE FROM items; INSERT INTO missing VALUES (1);", true);
        await Assert.That(() => LinkRunner.RunAsync(fixture.Database, broken, CancellationToken.None)).ThrowsException();
        await Assert.That(await LinkRunner.TryAsync(fixture.Database, Clear.Sql, CancellationToken.None)).IsEqualTo(Limit);
        await Assert.That(await LinkRunner.TryAsync(fixture.Database, $"BEGIN; {Clear.Sql} COMMIT;", CancellationToken.None)).IsEqualTo(Limit);
        await Assert.That(await SessionReader.TextAsync(fixture.Database, "SELECT count(*) FROM items")).IsEqualTo("3");
        await Assert.That((await LinkRunner.RunAsync(fixture.Database, Clear with { Sql = "DELETE FROM items WHERE id < 3 RETURNING id" }, CancellationToken.None)).Rows).IsEqualTo(Limit);
        await Assert.That(await SessionReader.TextAsync(fixture.Database, "SELECT count(*) FROM items")).IsEqualTo("1");
    }

    /// <summary>A command counts the changed rows of all its statements, also of those that return rows, and a trial tells the same number.</summary>
    /// <param name="sql">Command.</param>
    /// <param name="expected">Changed rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UPDATE items SET name = 'A' WHERE id < 3 RETURNING id; UPDATE items SET name = 'B' WHERE id = 3 RETURNING id", 3)]
    [Arguments("BEGIN; UPDATE items SET name = 'A' RETURNING id; DELETE FROM items WHERE id = 1; COMMIT", 4)]
    [Arguments("DELETE FROM items WHERE id = 1; SELECT id FROM items; INSERT INTO items VALUES (4, 'Nib') RETURNING id", 2)]
    public async Task CountsRowsOfEveryStatement(string sql, long expected)
    {
        await using var fixture = await LinkFixture.StartAsync(Items);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(new SharedOperation(ClearName, sql, true));
        await using var ada = await fixture.ConnectAsync(identity);
        await Assert.That(await LinkRunner.TryAsync(fixture.Database, sql, CancellationToken.None)).IsEqualTo(expected);
        await Assert.That((await ada.RunAsync(ClearName, CancellationToken.None)).Affected).IsEqualTo(expected);
        _ = await fixture.RequestsAsync($"Ada|{ClearName}|{expected}|OK");
    }

    /// <summary>A server that stops abruptly makes the client unreachable until it runs again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComesBackAfterInterruption()
    {
        await using var fixture = await LinkFixture.StartAsync(Items, List);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(List);
        await using var ada = await fixture.ConnectAsync(identity);
        var port = fixture.Host.Port;
        await fixture.Host.DisposeAsync();
        await Assert.That(() => SessionReader.TextAsync(ada, ListName)).Throws<IOException>().WithMessageContaining("cannot be reached");
        await Assert.That(ada.IsReachable.Value).IsFalse();
        fixture.Start(port, List);
        await Assert.That(await SessionReader.TextAsync(ada, ListName)).IsEqualTo("1|Pen;2|Ink;3|Cap");
        await Assert.That(ada.IsReachable.Value).IsTrue();
    }

    /// <summary>A strange certificate and a program without a certificate are refused and recorded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesStrangers()
    {
        await using var fixture = await LinkFixture.StartAsync(Items, List);
        await using var other = await LinkFixture.StartAsync(string.Empty);
        var (_, stranger) = other.Invite("Eve");
        var (_, known) = fixture.Invite("Ada");
        using var mixed = new LinkIdentity(stranger.Certificate, known.Authorities);
        await Assert.That(() => fixture.ConnectAsync(mixed)).Throws<AuthenticationException>().WithMessageContaining("refused");
        await Assert.That((await fixture.RequestsAsync("Refused"))[0]).Contains("Refused");
        using var client = new TcpClient();
        await client.ConnectAsync(LinkAddresses.Localhost, fixture.Host.Port);
        await client.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        await Eventually.HoldsAsync(() => fixture.Activity.Total > 1);
        await Assert.That(() => LinkHost.Start(fixture.Database, new(IPAddress.Loopback, fixture.Host.Port), stranger.Certificate, [], new([], []), fixture.Activity))
            .Throws<IOException>().WithMessageContaining("is used by another program");
    }

    /// <summary>A denied port is explained: small ports need rights on Linux and macOS, and Windows reserves others.</summary>
    /// <param name="port">Port.</param>
    /// <param name="message">Expected message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(80, "Port 80 is not allowed for this account. Choose a port above 1023.")]
    [Arguments(5480, "Port 5480 is reserved on this computer. Choose another port.")]
    public async Task DeniedPortIsExplained(int port, string message) =>
        await Assert.That(LinkHost.Explain(new((int)SocketError.AccessDenied), port)).IsEqualTo(message);

    /// <summary>Serves connections without a host, which would close them after new rules. The access of the client is withdrawn after it was recognized and before its request is read.</summary>
    /// <param name="fixture">Shared database.</param>
    /// <param name="client">Client that loses its access.</param>
    /// <param name="port">Receives the port.</param>
    /// <param name="stopping">Ends the wait for connections.</param>
    /// <returns>Completion after the end was requested.</returns>
    private static async Task ServeWithdrawingAsync(LinkFixture fixture, SharedClient client, TaskCompletionSource<int> port, CancellationToken stopping)
    {
        using var context = fixture.CreateContext(new([List], [client]));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port.SetResult(((IPEndPoint)listener.LocalEndpoint).Port);
        while (!stopping.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptSocketAsync(stopping);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            using var conversation = new LinkConversation(context, socket, stopping);
            await conversation.RunAsync(() => context.Rules = new([List], [client with { IsRevoked = true }]));
        }
    }
}
