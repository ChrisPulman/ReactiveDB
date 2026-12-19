# Secure named database links

DatabaseLinkServer accepts both Database and DatabaseFile instances and exposes an immutable allowlist of parameterless queries and commands. Only an operation name crosses the wire; SQL is registered in the hosting process. Each request checks the authenticated client certificate SHA-256 fingerprint with the supplied authorization delegate. The default denies all operations. Register least-privilege operations and match the whole fingerprint using ordinal equality.

Application code is managed C# with no native database provider or custom cryptographic algorithm. TLS uses established .NET SslStream and the operating system TLS implementation, so this is not a standalone managed TLS stack.

## Hosting and calling

Provision certificates with private keys accessible to the platform TLS provider, appropriate server/client authentication EKUs, and the server DNS SAN. On Windows, Schannel requires compatible key storage; some ephemeral key handles cannot be used for TLS. The hosting application owns key provisioning; the library never exports or reimports production keys. Keep private keys out of source control. Load them through your deployment's certificate service.

The following assumes provisioned serverCertificate, clientCertificate, clientRoot, serverRoot, approvedClientFingerprint and a connected TcpClient on each side:

```csharp
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));

var endpoint = new DatabaseLinkServer(
    database,
    new Dictionary<string, string> { ["sensor.snapshot"] = "SELECT id FROM sensors" },
    new Dictionary<string, string> { ["sensor.clear"] = "DELETE FROM sensors" },
    (fingerprint, operation, token) => ValueTask.FromResult(
        string.Equals(fingerprint, approvedClientFingerprint, StringComparison.Ordinal)
        && operation == "sensor.snapshot"));

// Server: run per accepted connection, under a host connection limit.
await endpoint.ServeAsync(
    acceptedClient.GetStream(), serverCertificate, [clientRoot], deadline.Token);

// Client (in the calling process):
await using var link = await DatabaseLinkClient.ConnectAsync(
    connectedClient.GetStream(), "db.example.internal",
    clientCertificate, [serverRoot], deadline.Token);
byte[] json = await link.ExecuteAsync("sensor.snapshot", deadline.Token);
```

The server runs concurrently with its client. For same-process use, connect a TcpClient to a loopback TcpListener and run the identical API; the tests demonstrate this. LAN and Internet use connected duplex streams with reachable endpoints. This feature does not open listening ports, configure firewall/NAT, or discover peers.

## Security and resource contract

- Hostname and chain validation use SslStream defaults plus strict per-connection chain policy. No validation callback bypass is installed. A null roots argument uses platform trust; an explicit collection uses only those roots, including rejection when empty.
- Both peers require mutual authentication, signing and encryption, and reject negotiated protocols older than TLS 1.2 before sending application messages. OS policy chooses protocols/ciphers.
- Revocation defaults to Online. Do not disable it to make production connectivity work. Private PKI tests explicitly use NoCheck because their ephemeral CA has no revocation service. Hosts must provision usable revocation infrastructure or explicitly accept that tradeoff.
- The request is a big-endian 32-bit body length, version byte 1, then a restricted ASCII operation name (1–128 characters). Responses use the same length prefix and a status byte (0 success, 1 denied), followed by data. Body length is capped at 1 MiB and checked before allocation.
- Queries return a JSON array of objects with scalar JSON values (numbers, booleans, strings and null), base64 for byte arrays, and standard JSON date/GUID strings, at most 1,024 rows, 128 columns per row, 128 characters per column name, and 4,096 characters per string or bytes per binary value. Oversized results fail the session. Serialization buffers remain bounded by these checks. Commands return an invariant affected-row count.
- Requests on one client are serialized. Cancellation or an I/O/protocol failure closes that client to prevent response desynchronization. Dispose only after outstanding requests finish.
- Pass bounded deadlines for handshake and session/operation lifetimes. Transport reads/writes, authorization and database calls receive cancellation. Hosts must also limit concurrent connections, enforce rate limits, monitor denials, and dispose failed transports.
- EOF, malformed frames, query limits and database errors end the server session with an exception; the owning host should catch and log it locally. SQL error details are never sent to peers.

## Limitations

This first version supports fixed parameterless operations. It does not provide remote arbitrary SQL, parameters, transactions spanning requests, subscriptions, federated joins, schema synchronization, or distributed commit. Cancellation or loss after a command commits leaves its outcome uncertain to the caller: there is no retry, deduplication, or exactly-once guarantee. Reconnect and reconcile using application state before retrying non-idempotent commands.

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
