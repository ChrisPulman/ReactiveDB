# Secure named database links

DatabaseLinkServer accepts both Database and DatabaseFile instances and exposes an immutable allowlist of parameterless queries and commands. Only an operation name crosses the wire; SQL is registered in the hosting process. Each request checks the authenticated client certificate SHA-256 fingerprint with the supplied authorization delegate. The default denies all operations. Register least-privilege operations and match the whole fingerprint using ordinal equality.

Application code is managed C# with no native database provider or custom cryptographic algorithm. TLS uses established .NET SslStream and the operating system TLS implementation, so this is not a standalone managed TLS stack.

## Hosting and calling

A client never resumes a TLS session. Each connection, including a reconnect, presents and checks both certificates.

Provision certificates with private keys accessible to the platform TLS provider, appropriate server/client authentication EKUs, and the server DNS SAN. On Windows, Schannel requires compatible key storage; some ephemeral key handles cannot be used for TLS. The hosting application owns key provisioning; the library never exports or reimports production keys. Keep private keys out of source control. Load them through your deployment's certificate service.

This program demonstrates both ends of one session on loopback. Pass the server and client PFX paths, server and client root certificate paths, and the approved client fingerprint as five arguments. Provide PFX passwords via the host's secret provider. The example reads them from the SERVER_PFX_PASSWORD and CLIENT_PFX_PASSWORD environment variables. The server certificate must cover localhost.

```csharp
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

if (args.Length != 5)
{
    throw new ArgumentException("Expected two PFX paths, two root certificate paths and a client fingerprint.");
}

using var clientCertificate = X509CertificateLoader.LoadPkcs12FromFile(args[1], Environment.GetEnvironmentVariable("CLIENT_PFX_PASSWORD"));
using var serverRoot = X509CertificateLoader.LoadCertificateFromFile(args[2]);
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var endpoint = new DatabaseLinkServer(
    new Database(),
    new Dictionary<string, string> { ["sensor.snapshot"] = "SELECT 42 AS reading" },
    new Dictionary<string, string>(),
    (fingerprint, operation, token) => ValueTask.FromResult(
        string.Equals(fingerprint, args[4], StringComparison.Ordinal)
        && operation == "sensor.snapshot"));

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
using var client = new TcpClient();
await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, deadline.Token);
var accepted = await listener.AcceptTcpClientAsync(deadline.Token);
await Task.WhenAll(
    ServeAsync(endpoint, accepted, args[0], args[3], deadline.Token),
    ReadAsync(client, clientCertificate, serverRoot, deadline.Token));

static async Task ReadAsync(TcpClient client, X509Certificate2 certificate, X509Certificate2 root, CancellationToken token)
{
    try
    {
        await using var link = await DatabaseLinkClient.ConnectAsync(client.GetStream(), "localhost", certificate, [root], token);
        var json = await link.ExecuteAsync("sensor.snapshot", token);
        Console.WriteLine(System.Text.Encoding.UTF8.GetString(json));
    }
    finally
    {
        client.Close();
    }
}

static async Task ServeAsync(DatabaseLinkServer endpoint, TcpClient accepted, string certificatePath, string rootPath, CancellationToken token)
{
    using (accepted)
    {
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, Environment.GetEnvironmentVariable("SERVER_PFX_PASSWORD"));
        using var clientRoot = X509CertificateLoader.LoadCertificateFromFile(rootPath);
        try
        {
            await endpoint.ServeAsync(accepted.GetStream(), certificate, [clientRoot], token);
        }
        catch (EndOfStreamException)
        {
            // The peer closed its side of the session.
        }
    }
}
```

The server runs concurrently with its client. For same-process use, connect a TcpClient to a loopback TcpListener and run the identical API; the tests demonstrate this. LAN and Internet use connected duplex streams with reachable endpoints. This feature does not open listening ports, configure firewall/NAT, or discover peers.

## Reactive query subscriptions

When hosting a shared query, construct a `DatabaseLinkUpdate` from the committed
version and a UTF-8 JSON array. For example, `new DatabaseLinkUpdate(version, "[]"u8.ToArray())`
captures an empty result. The constructor copies the bytes. Read the shared
snapshot with `Encoding.UTF8.GetString(update.Rows.Span)` or use
`update.Rows.ToArray()` for a private mutable copy.

The hosting allowlist also supports named query subscriptions over the existing mutual TLS transport. `DatabaseLinkClient.ConnectAsync` retains ordinary request/reply behavior. `ConnectReactiveAsync` opts into reactive mode within the same V1 protocol; `WatchQueryAsync` provides an async sequence and `ObserveQuery` an observable of versioned full query snapshots. Queries must be authorized and registered by the host. Commands cannot be subscribed to, and clients cannot submit SQL or parameters.

The reserved named operation `reactivedb.subscribe` negotiates reactive mode using the existing V1 framing; its success response body is `[0, 1]`. Ordinary operation names and request mode remain available. Reactive mode multiplexes operation replies and multiple subscriptions on one session. Each subscription starts with current state and follows committed versions. Delivery coalesces toward the latest snapshot when a consumer is slow; intermediate versions can be skipped. There is no durable replay, change log or exactly-once event delivery. Dispose or cancel a subscription when its view closes.

`ReconnectingDatabaseLink` can establish a new authenticated session and restore active query subscriptions. Restored subscriptions receive current full snapshots rather than replaying the outage. Commands are never automatically retried: reconcile state after an uncertain write outcome. See [reactive links](ReactiveLinks.md) for API usage and [connectivity diagrams](Connectivity.md#reactive-updates-and-remote-refresh).

## Security and resource contract

- Hostname and chain validation use SslStream defaults plus strict per-connection chain policy. No validation callback bypass is installed. A null roots argument uses platform trust; an explicit collection uses only those roots, including rejection when empty.
- Both peers require mutual authentication, signing and encryption, and reject negotiated protocols older than TLS 1.2 before sending application messages. OS policy chooses protocols/ciphers.
- Revocation defaults to Online. Do not disable it to make production connectivity work. Private PKI tests explicitly use NoCheck because their ephemeral CA has no revocation service. Hosts must provision usable revocation infrastructure or explicitly accept that tradeoff.
- In ordinary request mode, the request is a big-endian 32-bit body length, version byte 1, then a restricted ASCII operation name (1–128 characters). Responses use the same length prefix and a status byte (0 success, 1 denied), followed by data. Body length is capped at 1 MiB and checked before allocation.
- Ordinary request-mode queries return a JSON array of objects with scalar JSON values (numbers, booleans, strings and null), base64 for byte arrays, and standard JSON date/GUID strings, at most 1,024 rows, 128 columns per row, 128 characters per column name, and 4,096 characters per string or bytes per binary value. Oversized results fail the session. Serialization buffers remain bounded by these checks. Commands return an invariant affected-row count.
- Ordinary request-mode requests on one client are serialized. Cancellation or an I/O/protocol failure closes that client to prevent response desynchronization. Dispose only after outstanding requests finish.
- Pass bounded deadlines for handshake and session/operation lifetimes. Transport reads/writes, authorization and database calls receive cancellation. Hosts must also limit concurrent connections, enforce rate limits, monitor denials, and dispose failed transports.
- EOF and malformed frames end the server session with an exception. In ordinary request mode, query limits and database errors do so too. A reactive session reports them as an error of that request and continues. A disconnect cancels the running command, and a command that reached its commit stays committed. The owning host should catch and log the exception locally. SQL error details are never sent to peers.

## Limitations

V1 supports fixed parameterless operations and opt-in named query subscriptions. It does not provide remote arbitrary SQL, parameters, transactions spanning requests, federated joins, schema synchronization, or distributed commit. Cancellation or loss after a command commits leaves its outcome uncertain to the caller: there is no retry, deduplication, or exactly-once guarantee. Reconnect and reconcile using application state before retrying non-idempotent commands.

A trusted SQL registration can be expensive or destructive. The allowlist is a host security boundary, not a SQL sandbox; inspect each registered statement. Result limits bound serialization, not query computation or the existing database's memory. Unsupported complex values fail the session without calling ToString. Scalar JSON preserves primitive values, but does not retain all CLR/SQL type metadata. Certificates and their private keys remain owned by the caller and must remain valid for active handshakes.

## Verification and performance

DatabaseLinkTests checks actual loopback mutual TLS, named mutation/query, default and unknown-operation denial, invalid server hostname, untrusted server/client, expired server, framing and cancellation. Tests use an isolated temporary private CA and never modify system trust. The test and benchmark fixtures reimport generated keys with the platform default temporary key storage (without PersistKeySet or EphemeralKeySet), dispose all certificates, and clear temporary exported key bytes.

DatabaseLinkBenchmarks.NamedOperationFrame measures managed framing allocation and latency only:

```powershell
dotnet run -c Release --project benchmarks/ReactiveDB.Benchmarks -f net10.0 -- --filter '*DatabaseLinkBenchmarks*' --job short
```

It excludes TLS handshake, certificate validation, database execution and network latency; do not treat it as a LAN throughput benchmark. Deployment-specific TLS/database latency must be measured with real certificates, revocation services, representative registered operations, payload sizes and connection limits.

Implementation reviewed against [Microsoft SslStream guidance](https://learn.microsoft.com/en-us/dotnet/core/extensions/sslstream-best-practices), [chain policy precedence](https://learn.microsoft.com/en-us/dotnet/api/system.net.security.sslclientauthenticationoptions.certificatechainpolicy), and [authentication state checks](https://learn.microsoft.com/en-us/dotnet/api/system.net.security.sslstream.authenticateasclient). The implementation uses OS protocol selection and custom root policies while retaining hostname checks.

DatabaseLinkLoopbackBenchmarks.NamedQuery measures a real fixed query and JSON result over an established loopback mTLS connection. Its setup provisions ephemeral private certificates with explicit NoCheck for benchmark use only. It excludes handshake/PKI setup from the measured operation and does not predict Internet latency:

```powershell
dotnet run -c Release --project benchmarks/ReactiveDB.Benchmarks -f net10.0 -- --filter '*DatabaseLinkLoopbackBenchmarks*' --job short
```

See [recorded verification and sampled benchmarks](SecureDatabaseLinksEvidence.md) for exact test/coverage counts and measurement limits.
