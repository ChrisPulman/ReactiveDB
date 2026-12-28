// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises authenticated links without changing machine trust stores.</summary>
public sealed class DatabaseLinkTests
{
    /// <summary>Expected server certificate DNS name.</summary>
    private const string Localhost = "localhost";

    /// <summary>Registered mutation operation.</summary>
    private const string WriteOperation = "write";

    /// <summary>Minimal registered query.</summary>
    private const string SimpleQuery = "SELECT 1";

    /// <summary>Per-test deadline in seconds.</summary>
    private const int TestTimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Handshake failure deadline in seconds.</summary>
    private const int HandshakeTimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>First invalid operation name length.</summary>
    private const int OversizedName = 129;

    /// <summary>Maximum operation name length.</summary>
    private const int MaximumName = 128;

    /// <summary>First invalid string/binary value length.</summary>
    private const int OversizedValue = 4097;

    /// <summary>Maximum bounded scalar length.</summary>
    private const int MaximumValue = 4096;

    /// <summary>Expected inserted key.</summary>
    private const int ExpectedId = 42;

    /// <summary>Committed schema plus insert version.</summary>
    private const long ExpectedVersion = 2L;

    /// <summary>Invalid protocol version.</summary>
    private const byte InvalidProtocol = 2;

    /// <summary>Verifies real query and mutation operations with certificate-based authorization.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExecutesNamedDatabaseOperations()
    {
        var certificates = SharedLinkCertificates.Value;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TestTimeoutSeconds));
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE link_items (id INTEGER PRIMARY KEY)", timeout.Token);
        var identity = certificates.Client.GetCertHashString(HashAlgorithmName.SHA256);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT id, NULL AS empty FROM link_items" },
            new Dictionary<string, string> { [WriteOperation] = "INSERT INTO link_items VALUES (42)" },
            (peer, _, _) => ValueTask.FromResult(peer == identity));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        var serving = endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
        await using (var client = await DatabaseLinkClient.ConnectAsync(socket.GetStream(), Localhost, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token))
        {
            await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync(WriteOperation, timeout.Token))).IsEqualTo("1");
            await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", timeout.Token))).IsEqualTo("[{\"id\":42,\"empty\":null}]");
            await Assert.That(async () => await client.ExecuteAsync("SELECT * FROM link_items", timeout.Token)).Throws<ArgumentException>();
        }

        await Assert.That(async () => await serving).Throws<EndOfStreamException>();
        await Assert.That(database.Current.Version).IsEqualTo(ExpectedVersion);
    }

    /// <summary>Checks default denial and unknown operation denial before any mutation.</summary>
    /// <param name="mode">Authorization rejection mode.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("default")]
    [Arguments("unknown")]
    [Arguments("rejected")]
    public async Task DeniesUnauthorizedOperations(string mode)
    {
        var certificates = SharedLinkCertificates.Value;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TestTimeoutSeconds));
        var database = new Database();
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string>(),
            new Dictionary<string, string> { ["create"] = "CREATE TABLE forbidden (id INTEGER)" },
            mode == "default" ? null : (_, _, _) => ValueTask.FromResult(mode == "unknown"));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        var serving = endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
        var clientTransport = socket.GetStream();
        await using (var client = await DatabaseLinkClient.ConnectAsync(clientTransport, Localhost, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token))
        {
            await Assert.That(async () => await client.ExecuteAsync(mode == "unknown" ? "missing" : "create", timeout.Token)).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(async () => await serving).Throws<EndOfStreamException>();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Checks hostname, server trust and client trust failures without executing operations.</summary>
    /// <param name="failure">Validation failure to introduce.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("hostname")]
    [Arguments("server-trust")]
    [Arguments("client-trust")]
    [Arguments("expired")]
    public async Task RejectsInvalidPeer(string failure)
    {
        var certificates = SharedLinkCertificates.Value;
        using var other = new Certificates(TimeProvider.System);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(HandshakeTimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        var server = DatabaseLinkTls.AcceptAsync(
            accepted.GetStream(),
            failure == "expired" ? certificates.Expired : certificates.Server,
            [certificates.Root],
            X509RevocationMode.NoCheck,
            timeout.Token);
        var client = DatabaseLinkTls.ConnectAsync(
            socket.GetStream(),
            failure == "hostname" ? "wrong.example" : Localhost,
            failure == "client-trust" ? other.Client : certificates.Client,
            failure == "server-trust" ? [other.Root] : [certificates.Root],
            X509RevocationMode.NoCheck,
            timeout.Token);

        // A TLS peer can observe the other peer's alert on its next I/O rather than during its handshake.
        await Assert.That(async () =>
        {
            await using var connected = await client;
            await using var authenticated = await server;
        }).Throws<AuthenticationException>();

        // Observe the second handshake even when the first one failed.
        try
        {
            await using var authenticated = await server;
        }
        catch (AuthenticationException)
        {
            // Expected peer rejection already asserted above.
        }
    }

    /// <summary>A client that connects again with the same identity proves it again, instead of resuming the previous session.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatedConnectionsStayMutuallyAuthenticated()
    {
        const int connections = 5;
        var certificates = SharedLinkCertificates.Value;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(HandshakeTimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        for (var connection = 0; connection < connections; connection++)
        {
            using var socket = new TcpClient();
            await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
            using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
            var accepting = DatabaseLinkTls.AcceptAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
            await using var client = await DatabaseLinkTls.ConnectAsync(
                socket.GetStream(),
                Localhost,
                certificates.Client,
                [certificates.Root],
                X509RevocationMode.NoCheck,
                timeout.Token);
            await using var server = await accepting;

            // The client receives the data for a later resumption together with the first message.
            await server.WriteAsync(new byte[1], timeout.Token);
            await client.ReadExactlyAsync(new byte[1], timeout.Token);
            await Assert.That(client.IsMutuallyAuthenticated && server.IsMutuallyAuthenticated).IsTrue();
        }
    }

    /// <summary>Checks validation and framing bounds before allocation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInvalidFramesAndRegistration()
    {
        await Assert.That(static () => DatabaseLinkFrame.Request("bad name")).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkFrame.Request(new('x', OversizedName))).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkFrame.Request(string.Empty)).Throws<ArgumentException>();
        await Assert.That(static () => new DatabaseLinkServer((Database)null!, new Dictionary<string, string>(), new Dictionary<string, string>())).Throws<ArgumentNullException>();
        await Assert.That(static () => new DatabaseLinkServer(new Database(), new Dictionary<string, string> { ["same"] = SimpleQuery }, new Dictionary<string, string> { ["same"] = SimpleQuery }))
            .Throws<ArgumentException>();
        foreach (var length in new[] { -1, 0, DatabaseLinkFrame.MaximumLength + 1 })
        {
            var header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, length);
            await using var stream = new MemoryStream(header);
            await Assert.That(async () => await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, CancellationToken.None)).Throws<InvalidDataException>();
        }

        await using var output = new MemoryStream();
        await using var unauthenticated = new System.Net.Security.SslStream(new MemoryStream());
        await Assert.That(() => DatabaseLinkTls.CheckSession(unauthenticated)).Throws<AuthenticationException>();
        await Assert.That(async () => await DatabaseLinkFrame.WriteAsync(output, new byte[DatabaseLinkFrame.MaximumLength + 1], CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(async () => await DatabaseLinkFrame.WriteAsync(output, ReadOnlyMemory<byte>.Empty, CancellationToken.None)).Throws<InvalidDataException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await DatabaseLinkFrame.ReadAsync(output, MaximumName, canceled.Token)).Throws<OperationCanceledException>();
        var certificate = SharedLinkCertificates.Value;
        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.Client.RawData);
        await Assert.That(async () => await DatabaseLinkTls.ConnectAsync(output, Localhost, publicOnly, null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseLinkTls.ConnectAsync(output, string.Empty, certificate.Client, null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseLinkTls.AcceptAsync(output, publicOnly, null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseLinkClient.ConnectAsync(output, Localhost, publicOnly, null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseLinkClient.ConnectReactiveAsync(output, Localhost, publicOnly, null, CancellationToken.None)).Throws<ArgumentException>();
        var closedEndpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await Assert.That(async () => await closedEndpoint.ServeAsync(output, publicOnly, null, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a TLS client that presents no certificate.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RequiresClientCertificate()
    {
        var certificates = SharedLinkCertificates.Value;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(HandshakeTimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        var server = DatabaseLinkTls.AcceptAsync(accepted.GetStream(), certificates.Root, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
        await using var anonymous = new System.Net.Security.SslStream(socket.GetStream());
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust };
        _ = policy.CustomTrustStore.Add(certificates.Root);
        var client = anonymous.AuthenticateAsClientAsync(new System.Net.Security.SslClientAuthenticationOptions { TargetHost = Localhost, CertificateChainPolicy = policy }, timeout.Token);
        await Assert.That(async () => await Task.WhenAll(client, server)).Throws<AuthenticationException>();
    }

    /// <summary>Rejects malformed requests and results exceeding the materialization limits.</summary>
    /// <param name="scenario">Failure scenario.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("cancel")]
    [Arguments("protocol")]
    [Arguments("ascii")]
    [Arguments("unnamed")]
    [Arguments("spaced")]
    [Arguments("rows")]
    [Arguments("value")]
    [Arguments("name")]
    [Arguments("bytes")]
    [Arguments("columns")]
    public async Task TerminatesInvalidSessions(string scenario)
    {
        var certificates = SharedLinkCertificates.Value;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TestTimeoutSeconds));
        var sql = scenario switch
        {
            "rows" => "SELECT i FROM range(1025) r(i)",
            "value" => $"SELECT '{new string('x', OversizedValue)}' AS value",
            "name" => $"SELECT 1 AS {new string('x', OversizedName)}",
            "bytes" => $"SELECT '{new string('x', MaximumValue)}' AS value FROM range(300)",
            "columns" => ColumnLimitQuery(),
            _ => SimpleQuery,
        };
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["read"] = sql },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        var serving = endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
        await using var client = await DatabaseLinkTls.ConnectAsync(socket.GetStream(), Localhost, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
        if (scenario == "cancel")
        {
            await timeout.CancelAsync();
            await Assert.That(async () => await serving).Throws<OperationCanceledException>();
            return;
        }

        var request = scenario switch
        {
            "protocol" => new byte[] { InvalidProtocol, (byte)'r' },
            "ascii" => new byte[] { 1, 0xff },
            "unnamed" => new byte[] { 1 },
            "spaced" => new byte[] { 1, (byte)'a', (byte)' ' },
            _ => DatabaseLinkFrame.Request("read"),
        };
        await DatabaseLinkFrame.WriteAsync(client, request, timeout.Token);
        await Assert.That(async () => await serving).Throws<InvalidDataException>();
        await Assert.That(async () => await DatabaseLinkFrame.ReadAsync(client, DatabaseLinkFrame.MaximumLength, timeout.Token)).Throws<EndOfStreamException>();
    }

    /// <summary>Verifies persistent database commands remain durable through a link.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExecutesPersistentOperations()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        var path = Path.Combine(directory, "links.dbrx");
        try
        {
            var certificates = SharedLinkCertificates.Value;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TestTimeoutSeconds));
            await using (var database = await DatabaseFile.OpenAsync(path, new(), timeout.Token))
            {
                _ = new DatabaseLinkServer(database, new Dictionary<string, string>(), new Dictionary<string, string>());
                _ = await database.ExecuteSqlAsync("CREATE TABLE link_items (id INTEGER PRIMARY KEY)", timeout.Token);
                var endpoint = new DatabaseLinkServer(
            database,
                    new Dictionary<string, string> { ["read"] = "SELECT id FROM link_items" },
                    new Dictionary<string, string> { [WriteOperation] = "INSERT INTO link_items VALUES (42)" },
                    static (_, _, _) => ValueTask.FromResult(true));
                using var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                using var socket = new TcpClient();
                await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
                using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
                var serving = endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token);
                await using (var client = await DatabaseLinkClient.ConnectAsync(socket.GetStream(), Localhost, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, timeout.Token))
                {
                    await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync(WriteOperation, timeout.Token))).IsEqualTo("1");
                    await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", timeout.Token))).IsEqualTo("[{\"id\":42}]");
                }

                await Assert.That(async () => await serving).Throws<EndOfStreamException>();
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), timeout.Token);
            var row = await recovered.Current.QuerySql("SELECT id FROM link_items", timeout.Token).SingleAsync();
            await Assert.That(row["id"]).IsEqualTo(ExpectedId);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies lossless supported scalar JSON and rejects unbounded or unsupported values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SerializesScalarsWithoutStringification()
    {
        const byte secondByte = 2;
        const byte thirdByte = 3;
        const sbyte signedByte = 2;
        const short shortValue = 3;
        const ushort unsignedShort = 4;
        const int integerValue = 5;
        const uint unsignedInteger = 6U;
        const long longValue = 7L;
        const ulong unsignedLong = 8UL;
        const decimal decimalValue = 9M;
        const float floatValue = 10F;
        const double doubleValue = 11D;
        (object? Value, string Json)[] values =
        [
            (null, "null"), ("text", "\"text\""), (new byte[] { 1, secondByte, thirdByte }, "\"AQID\""), (true, "true"),
            ((byte)1, "1"), (signedByte, "2"), (shortValue, "3"), (unsignedShort, "4"), (integerValue, "5"), (unsignedInteger, "6"),
            (longValue, "7"), (unsignedLong, "8"), (decimalValue, "9"), (floatValue, "10"), (doubleValue, "11"),
            (new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), "\"2026-01-02T00:00:00Z\""),
            (new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), "\"2026-01-02T00:00:00+00:00\""),
            (Guid.Empty, "\"00000000-0000-0000-0000-000000000000\""),
        ];
        foreach (var item in values)
        {
            await using var output = new MemoryStream();
            await using var writer = new System.Text.Json.Utf8JsonWriter(output);
            DatabaseLinkServer.WriteValue(writer, item.Value);
            await writer.FlushAsync();
            await Assert.That(Encoding.UTF8.GetString(output.ToArray())).IsEqualTo(item.Json);
        }

        foreach (var invalid in new[] { new string('x', OversizedValue), new byte[OversizedValue], new object() })
        {
            await using var output = new MemoryStream();
            await using var writer = new System.Text.Json.Utf8JsonWriter(output);
            await Assert.That(() => DatabaseLinkServer.WriteValue(writer, invalid)).Throws<InvalidDataException>();
            await Assert.That(output.Length).IsEqualTo(0L);
        }
    }

    /// <summary>Builds a query with too many columns without iterator allocations.</summary>
    /// <returns>Oversized projection.</returns>
    private static string ColumnLimitQuery()
    {
        var columns = new string[OversizedName];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = $"1 AS c{index}";
        }

        return $"SELECT {string.Join(",", columns)}";
    }

    /// <summary>Disposable private PKI used only by tests.</summary>
    internal sealed class Certificates : IDisposable
    {
        /// <summary>Root validity margin in days.</summary>
        private const int RootMarginDays = 3;

        /// <summary>Leaf validity backdate in days.</summary>
        private const int LeafBackdateDays = 2;

        /// <summary>Certificate serial byte count.</summary>
        private const int SerialBytes = 16;

        /// <summary>PKI issuance time source.</summary>
        private readonly TimeProvider _clock;

        /// <summary>Initializes a new instance of the <see cref="Certificates"/> class.</summary>
        /// <param name="clock">Certificate issuance clock.</param>
        internal Certificates(TimeProvider clock)
        {
            _clock = clock;

            // Keep independent trust roots without generating four RSA key pairs per loopback host.
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=Link test root", key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.DigitalSignature, true));
            var rootNames = new SubjectAlternativeNameBuilder();
            rootNames.AddDnsName(Localhost);
            request.CertificateExtensions.Add(rootNames.Build());
            using var root = request.CreateSelfSigned(_clock.GetUtcNow().AddDays(-RootMarginDays), _clock.GetUtcNow().AddDays(RootMarginDays));
            Root = ImportForTls(root);
            Server = Leaf(Localhost, true, false);
            Client = Leaf("device", false, false);
            Expired = Leaf(Localhost, true, true);
        }

        /// <summary>Gets test root.</summary>
        internal X509Certificate2 Root { get; }

        /// <summary>Gets test server.</summary>
        internal X509Certificate2 Server { get; }

        /// <summary>Gets test client.</summary>
        internal X509Certificate2 Client { get; }

        /// <summary>Gets expired server.</summary>
        internal X509Certificate2 Expired { get; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Root.Dispose();
            Server.Dispose();
            Client.Dispose();
            Expired.Dispose();
        }

        /// <summary>Imports fixture keys with platform-compatible temporary storage and clears exported key bytes.</summary>
        /// <param name="certificate">Generated fixture certificate.</param>
        /// <returns>A separately owned certificate; DefaultKeySet storage is cleaned on disposal.</returns>
        private static X509Certificate2 ImportForTls(X509Certificate2 certificate)
        {
            var bytes = certificate.Export(X509ContentType.Pkcs12);
            try
            {
                return X509CertificateLoader.LoadPkcs12(bytes, null);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        /// <summary>Issues a short-lived test leaf.</summary>
        /// <param name="name">Subject DNS name.</param>
        /// <param name="server">Server usage.</param>
        /// <param name="expired">Past validity interval.</param>
        /// <returns>Certificate with key.</returns>
        private X509Certificate2 Leaf(string name, bool server, bool expired)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new(server ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, true));
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(name);
            request.CertificateExtensions.Add(names.Build());
            using var issued = request.Create(Root, _clock.GetUtcNow().AddDays(-LeafBackdateDays), _clock.GetUtcNow().AddDays(expired ? -1 : 1), RandomNumberGenerator.GetBytes(SerialBytes));
            using var leaf = issued.CopyWithPrivateKey(key);
            return ImportForTls(leaf);
        }
    }
}
