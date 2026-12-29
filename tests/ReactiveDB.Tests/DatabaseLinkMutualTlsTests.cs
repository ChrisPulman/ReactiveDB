// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks reactive links over real mutual TLS with hostile, slow and interrupted peers.</summary>
public sealed class DatabaseLinkMutualTlsTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Registered query.</summary>
    private const string Read = "read";

    /// <summary>Registered command.</summary>
    private const string Write = "write";

    /// <summary>Frame that is not valid.</summary>
    public enum BadFrame
    {
        /// <summary>A complete frame with an unknown kind.</summary>
        Malformed = 0,

        /// <summary>A frame that ends before its announced length.</summary>
        Truncated = 1,

        /// <summary>A length above the limit.</summary>
        Oversized = 2,
    }

    /// <summary>An invalid frame behind the negotiation ends only its own session, and commands from it are never executed.</summary>
    /// <param name="frame">Invalid frame.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BadFrame.Malformed)]
    [Arguments(BadFrame.Truncated)]
    [Arguments(BadFrame.Oversized)]
    public async Task InvalidRequestEndsOnlyItsSession(BadFrame frame)
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = SecureLinkHost.Start(Endpoint(database));
        await using (var hostile = await host.ConnectTlsAsync(deadline.Token))
        {
            await DatabaseLinkFrame.WriteAsync(hostile, DatabaseLinkFrame.Request("reactivedb.subscribe"), deadline.Token);
            await Assert.That((await DatabaseLinkFrame.ReadAsync(hostile, DatabaseLinkFrame.MaximumLength, deadline.Token)).Length).IsEqualTo(sizeof(short));
            await hostile.WriteAsync(Encode(frame, DatabaseLinkKind.Execute), deadline.Token);
            if (frame == BadFrame.Truncated)
            {
                await hostile.ShutdownAsync();
                await Assert.That(async () => await host.Session(0).WaitAsync(deadline.Token)).Throws<EndOfStreamException>();
            }
            else
            {
                await Assert.That(async () => await host.Session(0).WaitAsync(deadline.Token)).Throws<InvalidDataException>();
            }
        }

        await using var client = await host.ConnectReactiveAsync(deadline.Token);
        await Assert.That(await CountAsync(client, deadline.Token)).IsEqualTo(0);
    }

    /// <summary>An invalid frame from a server is final for the client, and only the end of the connection is repeated.</summary>
    /// <param name="frame">Invalid frame.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BadFrame.Malformed)]
    [Arguments(BadFrame.Truncated)]
    [Arguments(BadFrame.Oversized)]
    public async Task InvalidAnswerEndsClient(BadFrame frame)
    {
        using var deadline = Deadline();
        var certificates = SharedLinkCertificates.Value;
        await using var host = SecureLinkHost.StartRaw(async (transport, token) =>
        {
            await using var stream = await DatabaseLinkTls.AcceptAsync(
                transport,
                certificates.Server,
                [certificates.Root],
                System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
                token);
            _ = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, token);
            await DatabaseLinkFrame.WriteAsync(stream, "\0\u0001"u8.ToArray(), token);
            _ = await DatabaseLinkWire.ReadAsync(stream, true, token);
            await stream.WriteAsync(Encode(frame, DatabaseLinkKind.Result), token);
            await stream.ShutdownAsync();
        });
        await using var client = await host.ConnectReactiveAsync(deadline.Token);
        var command = client.ExecuteAsync(Write, deadline.Token);
        Exception? failure = frame == BadFrame.Truncated
            ? await Assert.That(async () => await command).Throws<EndOfStreamException>()
            : await Assert.That(async () => await command).Throws<InvalidDataException>();
        await Assert.That(failure!.Message).Contains("may have completed");
    }

    /// <summary>A client that does not read costs the server only its latest snapshot, and a fast client beside it receives every commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SlowClientDoesNotDelayFastClient()
    {
        const int commits = 40;
        const int mostSnapshots = commits / 2;
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (0)", deadline.Token);

        // Each snapshot is much larger than all buffers of a connection.
        await using var host = SecureLinkHost.Start(Endpoint(database, "SELECT (SELECT max(id) FROM items) AS id, repeat('x', 4000) AS filler FROM range(100)"));
        await using var slow = await host.ConnectTlsAsync(deadline.Token);
        await DatabaseLinkFrame.WriteAsync(slow, DatabaseLinkFrame.Request("reactivedb.subscribe"), deadline.Token);
        _ = await DatabaseLinkFrame.ReadAsync(slow, DatabaseLinkFrame.MaximumLength, deadline.Token);
        await DatabaseLinkWire.WriteAsync(slow, DatabaseLinkKind.Subscribe, 1, 0, "read"u8.ToArray(), deadline.Token);
        await using var fast = await host.ConnectReactiveAsync(deadline.Token);
        await using var watch = fast.WatchQueryAsync(Read, deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        for (var commit = 1; commit <= commits; commit++)
        {
            _ = await database.ExecuteSqlAsync(string.Create(CultureInfo.InvariantCulture, $"INSERT INTO items VALUES ({commit})"), deadline.Token);
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            await Assert.That(watch.Current.Rows[0]["id"]).IsEqualTo((long)commit);
        }

        var received = 0;
        var version = 0L;
        while (version < database.Current.Version)
        {
            var snapshot = await DatabaseLinkWire.ReadAsync(slow, false, deadline.Token);
            await Assert.That(snapshot.Kind).IsEqualTo(received == 0 ? DatabaseLinkKind.Snapshot : DatabaseLinkKind.Update);
            await Assert.That(snapshot.Version).IsGreaterThan(version);
            version = snapshot.Version;
            received++;
        }

        await Assert.That(received).IsLessThanOrEqualTo(mostSnapshots);
    }

    /// <summary>A command commits, its answer is lost, and the client reports the unknown outcome without sending the command again.</summary>
    /// <param name="isWebSocket">Whether the link is a real wss connection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LostAnswerIsReportedOnce(bool isWebSocket)
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        SecureLinkHost? running = null;
        var executions = 0;
        async Task<byte[]> ExecuteAsync(string name, CancellationToken token)
        {
            if (name == Read)
            {
                var row = await database.Current.QuerySql("SELECT count(*) AS n FROM items", token).SingleAsync(token);
                return Encoding.ASCII.GetBytes(Convert.ToString(row["n"], CultureInfo.InvariantCulture)!);
            }

            _ = Interlocked.Increment(ref executions);
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);

            // The commit is complete, and its answer cannot leave the server any more.
            running!.CutConnections();
            return "1"u8.ToArray();
        }

        await using var host = running = isWebSocket
            ? SecureLinkHost.StartWebSocket((socket, principal, token) => DatabaseLinkServer.ServeReactiveWebSocketAsync(
                socket,
                principal,
                static (_, _, _, _) => ValueTask.FromResult(true),
                ExecuteAsync,
                static (_, _) => AsyncEnumerable.Empty<DatabaseLinkUpdate>(),
                token))
            : SecureLinkHost.StartRaw(async (transport, token) =>
            {
                var certificates = SharedLinkCertificates.Value;
                await using var stream = await DatabaseLinkTls.AcceptAsync(
                    transport,
                    certificates.Server,
                    [certificates.Root],
                    System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
                    token);
                _ = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, token);
                await DatabaseLinkServer.ServeReactiveAsync(
                    stream,
                    static (_, _, _) => ValueTask.FromResult(true),
                    ExecuteAsync,
                    static (_, _) => AsyncEnumerable.Empty<DatabaseLinkUpdate>(),
                    token);
            });
        await using var link = new ReconnectingDatabaseLink(isWebSocket ? host.ConnectWebSocketAsync : host.ConnectReactiveAsync);
        var failure = await Assert.That(async () => await link.ExecuteAsync(Write, deadline.Token)).Throws<IOException>();
        await Assert.That(failure!.Message).Contains("may have completed");
        await Assert.That(Encoding.ASCII.GetString(await link.ExecuteAsync(Read, deadline.Token))).IsEqualTo("1");
        await Assert.That(Volatile.Read(ref executions)).IsEqualTo(1);
    }

    /// <summary>The client stream releases the peer certificate object it exposes when the stream is disposed.</summary>
    /// <param name="asynchronously">Whether to dispose the client asynchronously.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ClientStreamDisposesExposedRemoteCertificate(bool asynchronously)
    {
        using var deadline = Deadline();
        var certificates = SharedLinkCertificates.Value;
        await using var host = SecureLinkHost.StartRaw(async (transport, token) =>
        {
            var server = await DatabaseLinkTls.AcceptAsync(
                transport,
                certificates.Server,
                [certificates.Root],
                System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
                token);
            using var peerCertificate = server.RemoteCertificate;
            await using (server)
            {
                _ = await server.ReadAsync(new byte[1], token);
            }
        });

        var client = await host.ConnectTlsAsync(deadline.Token);
        var remoteCertificate = client.RemoteCertificate!;
        if (asynchronously)
        {
            await client.DisposeAsync();
        }
        else
        {
            DisposeClient(client);
        }

        await Assert.That(() => remoteCertificate.GetRawCertData()).Throws<CryptographicException>();
    }

    /// <summary>Exercises synchronous disposal without applying it to the async test method.</summary>
    /// <param name="client">Owned client stream.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void DisposeClient(Stream client) => client.Dispose();

    /// <summary>Builds an invalid frame.</summary>
    /// <param name="frame">Kind of the defect.</param>
    /// <param name="kind">Message kind of a frame whose content is not the defect.</param>
    /// <returns>Bytes for the wire.</returns>
    private static byte[] Encode(BadFrame frame, DatabaseLinkKind kind)
    {
        const int header = 13;
        const int announced = header + 5;
        var bytes = new byte[sizeof(int) + header];
        BinaryPrimitives.WriteInt32BigEndian(bytes, frame switch
        {
            BadFrame.Malformed => header,
            BadFrame.Truncated => announced,
            _ => DatabaseLinkFrame.MaximumLength + 1,
        });
        bytes[sizeof(int)] = frame == BadFrame.Malformed ? byte.MaxValue : (byte)kind;
        bytes[sizeof(int) + sizeof(int)] = 1;
        return bytes;
    }

    /// <summary>Creates the served table.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>The database.</returns>
    private static async Task<Database> CreateAsync(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", token);
        return database;
    }

    /// <summary>Creates operations for the shared client certificate.</summary>
    /// <param name="database">Served database.</param>
    /// <param name="query">Registered query.</param>
    /// <returns>The endpoint.</returns>
    private static DatabaseLinkServer Endpoint(Database database, string query = "SELECT count(*) AS n FROM items")
    {
        var client = SharedLinkCertificates.Value.Client.GetCertHashString(HashAlgorithmName.SHA256);
        return new(
            database,
            new Dictionary<string, string> { [Read] = query },
            new Dictionary<string, string> { [Write] = "INSERT INTO items VALUES (1)" },
            (identity, _, _) => ValueTask.FromResult(identity == client),
            [Read]);
    }

    /// <summary>Counts the rows of the served table.</summary>
    /// <param name="client">Connected client.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Number of rows.</returns>
    private static async Task<int> CountAsync(DatabaseLinkClient client, CancellationToken token)
    {
        using var json = System.Text.Json.JsonDocument.Parse(await client.ExecuteAsync(Read, token));
        return json.RootElement[0].GetProperty("n").GetInt32();
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));
}
