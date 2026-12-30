// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>An immutable, server-side allowlist of parameterless named database operations.</summary>
[System.Diagnostics.DebuggerDisplay("Operations = {_operations.Count}")]
public sealed partial class DatabaseLinkServer
{
    /// <summary>Maximum materialized rows.</summary>
    private const int MaximumRows = 1024;

    /// <summary>Worst-case JSON bytes reserved for one bounded value and key.</summary>
    private const int ScalarReserve = 26_000;

    /// <summary>Maximum structural nesting accepted on the wire.</summary>
    private const int MaximumDepth = 16;

    /// <summary>Bounded result failure shared by scalar and structural encoders.</summary>
    private const string ResultLimitError = "Query result exceeds link limits.";

    /// <summary>Opaque denial response.</summary>
    private static readonly byte[] Denied = [1];

    /// <summary>The database protected by this endpoint.</summary>
    private readonly ISqlExecutor _database;

    /// <summary>Queries explicitly enabled for observation on this endpoint.</summary>
    private readonly HashSet<string> _subscriptions = [];

    /// <summary>Shares bounded results only within this endpoint and database.</summary>
    private readonly DatabaseLinkSubscriptionManager _manager = new();

    /// <summary>Captures the current snapshot for each named query.</summary>
    private readonly Func<DatabaseSnapshot> _snapshot;

    /// <summary>Locally registered SQL and operation kind.</summary>
    private readonly Dictionary<string, (string Sql, bool Query)> _operations;

    /// <summary>Explicit authorization evaluated for every request.</summary>
    private readonly Func<string, string, CancellationToken, ValueTask<bool>>? _authorize;

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class with reactive queries.</summary>
    /// <param name="database">Host-owned database.</param>
    /// <param name="queries">Trusted query names and SQL.</param>
    /// <param name="commands">Trusted command names and SQL.</param>
    /// <param name="authorize">Checks each operation and each update for a certificate identity.</param>
    /// <param name="subscriptions">Subset of the queries available for observation.</param>
    public DatabaseLinkServer(
        DatabaseFile database,
        IReadOnlyDictionary<string, string> queries,
        IReadOnlyDictionary<string, string> commands,
        Func<string, string, CancellationToken, ValueTask<bool>> authorize,
        IEnumerable<string> subscriptions)
        : this(database, queries, commands, authorize)
    {
        EnableSubscriptions(subscriptions);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class with reactive queries.</summary>
    /// <param name="database">Host-owned database.</param>
    /// <param name="queries">Trusted query names and SQL.</param>
    /// <param name="commands">Trusted command names and SQL.</param>
    /// <param name="authorize">Checks each operation and each update for a certificate identity.</param>
    /// <param name="subscriptions">Subset of the queries available for observation.</param>
    public DatabaseLinkServer(
        Database database,
        IReadOnlyDictionary<string, string> queries,
        IReadOnlyDictionary<string, string> commands,
        Func<string, string, CancellationToken, ValueTask<bool>> authorize,
        IEnumerable<string> subscriptions)
        : this(database, queries, commands, authorize)
    {
        EnableSubscriptions(subscriptions);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class denying every operation.</summary>
    /// <param name="database">Host-owned database.</param>
    /// <param name="queries">Trusted named queries.</param>
    /// <param name="commands">Trusted named commands.</param>
    public DatabaseLinkServer(DatabaseFile database, IReadOnlyDictionary<string, string> queries, IReadOnlyDictionary<string, string> commands)
        : this(database, queries, commands, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class denying every operation.</summary>
    /// <param name="database">Host-owned database.</param>
    /// <param name="queries">Trusted named queries.</param>
    /// <param name="commands">Trusted named commands.</param>
    public DatabaseLinkServer(Database database, IReadOnlyDictionary<string, string> queries, IReadOnlyDictionary<string, string> commands)
        : this(database, queries, commands, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class with explicit authorization.</summary>
    /// <param name="database">Database to expose.</param>
    /// <param name="queries">Names mapped to trusted, fixed SQL queries.</param>
    /// <param name="commands">Names mapped to trusted, fixed SQL commands.</param>
    /// <param name="authorize">Receives the authenticated client certificate SHA-256 fingerprint and operation name.</param>
    public DatabaseLinkServer(
        Database database,
        IReadOnlyDictionary<string, string> queries,
        IReadOnlyDictionary<string, string> commands,
        Func<string, string, CancellationToken, ValueTask<bool>>? authorize)
        : this(database, () => database.Current, queries, commands, authorize)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class for persistent storage.</summary>
    /// <param name="database">Persistent database, owned by the host.</param>
    /// <param name="queries">Trusted named queries.</param>
    /// <param name="commands">Trusted named commands.</param>
    /// <param name="authorize">Per-request certificate fingerprint authorization, or null to deny all.</param>
    public DatabaseLinkServer(
        DatabaseFile database,
        IReadOnlyDictionary<string, string> queries,
        IReadOnlyDictionary<string, string> commands,
        Func<string, string, CancellationToken, ValueTask<bool>>? authorize)
        : this(database, () => database.Current, queries, commands, authorize)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkServer"/> class by composing execution and snapshots.</summary>
    /// <param name="database">Mutation executor.</param>
    /// <param name="snapshot">Current snapshot provider.</param>
    /// <param name="queries">Trusted queries.</param>
    /// <param name="commands">Trusted commands.</param>
    /// <param name="authorize">Explicit authorization.</param>
    /// <exception cref="ArgumentException">An operation uses the reserved reactive capability name.</exception>
    private DatabaseLinkServer(
        ISqlExecutor database,
        Func<DatabaseSnapshot> snapshot,
        IReadOnlyDictionary<string, string> queries,
        IReadOnlyDictionary<string, string> commands,
        Func<string, string, CancellationToken, ValueTask<bool>>? authorize)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(commands);
        _database = database;
        _snapshot = snapshot;
        _authorize = authorize;
        _operations = [];
        foreach (var item in queries)
        {
            DatabaseLinkFrame.ValidateName(item.Key);
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Value);
            _operations.Add(item.Key, (item.Value, true));
        }

        foreach (var item in commands)
        {
            DatabaseLinkFrame.ValidateName(item.Key);
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Value);
            _operations.Add(item.Key, (item.Value, false));
        }

        // A capability probe must never accidentally execute an ordinary command.
        if (_operations.ContainsKey("reactivedb.subscribe"))
        {
            throw new ArgumentException("The protocol capability name is reserved.");
        }
    }

    /// <summary>Serves reactive V1 after a custom host receives the capability request on its authenticated server stream.</summary>
    /// <param name="stream">Mutually authenticated server transport owned by the host.</param>
    /// <param name="authorize">Checks the operation and whether it is a subscription for the current client.</param>
    /// <param name="execute">Executes an authorized operation.</param>
    /// <param name="watch">Provides committed snapshots for an authorized query.</param>
    /// <param name="cancellationToken">Connection lifetime.</param>
    /// <returns>Session completion.</returns>
    /// <exception cref="InvalidOperationException">The transport is not an authenticated TLS server stream.</exception>
    /// <remarks>The session closes the stream. The host must then dispose its <see cref="SslStream.RemoteCertificate"/>, which .NET does not release after it was read.</remarks>
    public static Task ServeReactiveAsync(
        SslStream stream,
        Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
        Func<string, CancellationToken, Task<byte[]>> execute,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(authorize);
        ArgumentNullException.ThrowIfNull(execute);
        ArgumentNullException.ThrowIfNull(watch);
        if (!stream.IsServer || !DatabaseLinkTls.IsSecure(stream))
        {
            throw new InvalidOperationException("Reactive links require an authenticated TLS 1.2 or later server stream.");
        }

        return DatabaseLinkSession.ServeAsync(stream, authorize, execute, watch, cancellationToken);
    }

    /// <summary>Authenticates and serves one owned duplex transport until cancellation, EOF or failure.</summary>
    /// <param name="transport">Connected stream, including same-process loopback.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="cancellationToken">Lifetime/deadline cancellation; caller must set an appropriate deadline.</param>
    /// <returns>Session completion. EOF and malformed requests terminate the session.</returns>
    /// <exception cref="InvalidDataException">Malformed request or result.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ServeAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        ServeAsync(transport, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Authenticates and serves one owned duplex transport until cancellation, EOF or failure.</summary>
    /// <param name="transport">Connected stream, including same-process loopback.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="revocationMode">Online by default.</param>
    /// <param name="cancellationToken">Lifetime/deadline cancellation; caller must set an appropriate deadline.</param>
    /// <returns>Session completion. EOF and malformed requests terminate the session.</returns>
    /// <exception cref="InvalidDataException">Malformed request or result.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ServeAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken) =>
        ServeOwnedAsync(DatabaseLinkTls.AcceptAsync(transport, certificate, trustedRoots, revocationMode, cancellationToken), cancellationToken);

    /// <summary>Writes supported scalar types after checking variable-size values before encoding.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="value">SQL scalar.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void WriteValue(Utf8JsonWriter writer, object? value) => WriteValue(writer, value, 0);

    /// <summary>Serves one owned authenticated stream until cancellation, EOF or failure.</summary>
    /// <param name="accepting">Provides the mutually authenticated server stream, which is released together with its client certificate.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Session completion. EOF and malformed requests terminate the session.</returns>
    /// <exception cref="InvalidDataException">Malformed request or result.</exception>
    internal async Task ServeOwnedAsync(Task<SslStream> accepting, CancellationToken cancellationToken)
    {
        var authenticated = await accepting.ConfigureAwait(false);

        // .NET does not dispose a remote certificate that was read. This order releases it after the stream.
        using var peer = authenticated.RemoteCertificate!;
        await using var stream = authenticated;
        var identity = peer.GetCertHashString(HashAlgorithmName.SHA256);
        while (true)
        {
            var request = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, cancellationToken).ConfigureAwait(false);
            if (request[0] != 1 || request.AsSpan(1).ContainsAnyExceptInRange((byte)0x20, (byte)0x7e))
            {
                throw new InvalidDataException("Invalid link protocol request.");
            }

            var name = Encoding.ASCII.GetString(request, 1, request.Length - 1);
            try
            {
                DatabaseLinkFrame.ValidateName(name);
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException("Invalid link operation.", error);
            }

            // A reactive session owns the stream until it ends, which also ends this loop with the reason.
            await (name == "reactivedb.subscribe" && _subscriptions.Count != 0
                ? ServeReactiveAsync(
                    stream,
                    (operationName, observing, token) => AuthorizeAsync(identity, operationName, observing, token),
                    ExecuteAsync,
                    (operationName, token) => _manager.WatchAsync(operationName, ct => ObserveAsync(operationName, ct), token),
                    cancellationToken)
                : RespondAsync(stream, identity, name, cancellationToken)).ConfigureAwait(false);
        }
    }

    /// <summary>Writes bounded structural values without reflection or runtime serializers.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="value">SQL value.</param>
    /// <param name="depth">Current structural nesting depth.</param>
    /// <exception cref="InvalidDataException">The result exceeds structural or frame limits.</exception>
    private static void WriteValue(Utf8JsonWriter writer, object? value, int depth)
    {
        if (depth > MaximumDepth || writer.BytesCommitted + writer.BytesPending > DatabaseLinkFrame.MaximumLength - ScalarReserve)
        {
            throw new InvalidDataException(ResultLimitError);
        }

        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case string text when text.Length <= 4096:
            {
                writer.WriteStringValue(text);
                break;
            }

            case byte[] bytes when bytes.Length <= 4096:
            {
                writer.WriteBase64StringValue(bytes);
                break;
            }

            case bool boolean:
            {
                writer.WriteBooleanValue(boolean);
                break;
            }

            case DateTime date:
            {
                writer.WriteStringValue(date);
                break;
            }

            case DateTimeOffset date:
            {
                writer.WriteStringValue(date);
                break;
            }

            case Guid identifier:
            {
                writer.WriteStringValue(identifier);
                break;
            }

            default:
            {
                WriteStructure(writer, value, depth);
                break;
            }
        }
    }

    /// <summary>Writes bounded collections or delegates scalar numeric encoding.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="value">Non-null value.</param>
    /// <param name="depth">Current structural depth.</param>
    /// <exception cref="InvalidDataException">The collection exceeds its bounds.</exception>
    private static void WriteStructure(Utf8JsonWriter writer, object value, int depth)
    {
        switch (value)
        {
            case IReadOnlyDictionary<string, object?> fields:
            {
                if (fields.Count > 128)
                {
                    throw new InvalidDataException(ResultLimitError);
                }

                writer.WriteStartObject();
                foreach (var field in fields)
                {
                    if (field.Key.Length > 128)
                    {
                        throw new InvalidDataException(ResultLimitError);
                    }

                    writer.WritePropertyName(field.Key);
                    WriteValue(writer, field.Value, depth + 1);
                }

                writer.WriteEndObject();
                break;
            }

            case System.Collections.IList items when value is not byte[]:
            {
                if (items.Count > MaximumRows)
                {
                    throw new InvalidDataException(ResultLimitError);
                }

                writer.WriteStartArray();
                foreach (var item in items)
                {
                    WriteValue(writer, item, depth + 1);
                }

                writer.WriteEndArray();
                break;
            }

            default:
            {
                WriteNumber(writer, value);
                break;
            }
        }
    }

    /// <summary>Writes exact integral/decimal values or floating-point values without string conversion.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="value">Scalar numeric value.</param>
    /// <exception cref="InvalidDataException">Unsupported or oversized scalar.</exception>
    private static void WriteNumber(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case byte or sbyte or short or ushort or int or uint or long or ulong or decimal:
            {
                writer.WriteNumberValue(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
                break;
            }

            case float number:
            {
                writer.WriteNumberValue(number);
                break;
            }

            case double number:
            {
                writer.WriteNumberValue(number);
                break;
            }

            default:
            {
                throw new InvalidDataException("Unsupported scalar type or oversized link value.");
            }
        }
    }

    /// <summary>Materializes a bounded query as UTF-8 JSON without reflection.</summary>
    /// <param name="snapshot">Committed version to read.</param>
    /// <param name="sql">Trusted registered SQL.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Bounded UTF-8 JSON array.</returns>
    /// <exception cref="InvalidDataException">Result exceeds limits.</exception>
    private static async Task<byte[]> QueryAsync(DatabaseSnapshot snapshot, string sql, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();
        var rows = 0;
        var cursor = snapshot.QuerySql(sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                rows++;
                if (rows > MaximumRows || row.Count > 128)
                {
                    throw new InvalidDataException(ResultLimitError);
                }

                writer.WriteStartObject();
                foreach (var cell in row)
                {
                    if (cell.Key.Length > 128 || writer.BytesCommitted + writer.BytesPending > DatabaseLinkFrame.MaximumLength - ScalarReserve)
                    {
                        throw new InvalidDataException(ResultLimitError);
                    }

                    writer.WritePropertyName(cell.Key);
                    WriteValue(writer, cell.Value);
                }

                writer.WriteEndObject();
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return output.ToArray();
    }

    /// <summary>Rejects operations outside the selected capability before checking the identity.</summary>
    /// <param name="identity">Authenticated client fingerprint.</param>
    /// <param name="name">Requested operation.</param>
    /// <param name="observing">Whether subscription permission is needed.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>The authorization decision.</returns>
    private ValueTask<bool> AuthorizeAsync(string identity, string name, bool observing, CancellationToken cancellationToken)
    {
        var registered = observing ? _subscriptions.Contains(name) : _operations.ContainsKey(name);
        return registered ? _authorize!(identity, name, cancellationToken) : ValueTask.FromResult(false);
    }

    /// <summary>Validates opt-in names before accepting any connections.</summary>
    /// <param name="subscriptions">Requested query names.</param>
    /// <exception cref="ArgumentException">A name does not identify a query.</exception>
    private void EnableSubscriptions(IEnumerable<string> subscriptions)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(_authorize);
        foreach (var name in subscriptions)
        {
            if (!_operations.TryGetValue(name, out var operation) || !operation.Query)
            {
                throw new ArgumentException("Subscriptions require registered queries.", nameof(subscriptions));
            }

            _ = _subscriptions.Add(name);
        }
    }

    /// <summary>Authorizes and answers one ordinary request.</summary>
    /// <param name="stream">Authenticated transport.</param>
    /// <param name="identity">Certificate fingerprint of the client.</param>
    /// <param name="name">Requested operation.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Completion when the response is written.</returns>
    private async Task RespondAsync(Stream stream, string identity, string name, CancellationToken cancellationToken)
    {
        if (!_operations.ContainsKey(name) || _authorize is null
            || !await _authorize(identity, name, cancellationToken).ConfigureAwait(false))
        {
            await DatabaseLinkFrame.WriteAsync(stream, Denied, cancellationToken).ConfigureAwait(false);
            return;
        }

        var response = await ExecuteAsync(name, cancellationToken).ConfigureAwait(false);
        var frame = new byte[response.Length + 1];
        response.CopyTo(frame, 1);
        await DatabaseLinkFrame.WriteAsync(stream, frame, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Executes one authorized operation using the same limits on both protocols.</summary>
    /// <param name="name">Registered operation.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Encoded rows or affected count.</returns>
    private async Task<byte[]> ExecuteAsync(string name, CancellationToken cancellationToken)
    {
        var operation = _operations[name];
        return operation.Query
            ? await QueryAsync(_snapshot(), operation.Sql, cancellationToken).ConfigureAwait(false)
            : Encoding.UTF8.GetBytes((await _database.ExecuteSqlAsync(operation.Sql, cancellationToken).ConfigureAwait(false)).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Encodes each observed snapshot once, preserving the exact version used by the query.</summary>
    /// <param name="name">Registered query.</param>
    /// <param name="cancellationToken">Shared watch cancellation.</param>
    /// <returns>Latest versioned results.</returns>
    private IAsyncEnumerable<DatabaseLinkUpdate> ObserveAsync(string name, CancellationToken cancellationToken)
    {
        var sql = _operations[name].Sql;
        var snapshots = _database is Database database ? database.WatchAsync(cancellationToken) : ((DatabaseFile)_database).WatchAsync(cancellationToken);
        return snapshots.Select(async (snapshot, token) =>
            new DatabaseLinkUpdate(snapshot.Version, await QueryAsync(snapshot, sql, token).ConfigureAwait(false)));
    }
}
