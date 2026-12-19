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
public sealed class DatabaseLinkServer
{
    /// <summary>Maximum materialized rows.</summary>
    private const int MaximumRows = 1024;

    /// <summary>Worst-case JSON bytes reserved for one bounded value and key.</summary>
    private const int ScalarReserve = 26_000;

    /// <summary>Opaque denial response.</summary>
    private static readonly byte[] Denied = [1];

    /// <summary>The database protected by this endpoint.</summary>
    private readonly ISqlExecutor _database;

    /// <summary>Captures the current snapshot for each named query.</summary>
    private readonly Func<DatabaseSnapshot> _snapshot;

    /// <summary>Locally registered SQL and operation kind.</summary>
    private readonly Dictionary<string, (string Sql, bool Query)> _operations;

    /// <summary>Explicit authorization evaluated for every request.</summary>
    private readonly Func<string, string, CancellationToken, ValueTask<bool>>? _authorize;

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
    public async Task ServeAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        await using var stream = await DatabaseLinkTls.AcceptAsync(transport, certificate, trustedRoots, revocationMode, cancellationToken).ConfigureAwait(false);
        using var peer = X509CertificateLoader.LoadCertificate(stream.RemoteCertificate!.GetRawCertData());
        var identity = peer.GetCertHashString(HashAlgorithmName.SHA256);
        while (true)
        {
            var request = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, cancellationToken).ConfigureAwait(false);
            if (request[0] != 1 || request.AsSpan(1).ContainsAnyExceptInRange((byte)0x20, (byte)0x7e))
            {
                throw new InvalidDataException("Invalid link protocol request.");
            }

            var name = Encoding.ASCII.GetString(request, 1, request.Length - 1);
            DatabaseLinkFrame.ValidateName(name);
            if (!_operations.TryGetValue(name, out var operation) || _authorize is null
                || !await _authorize(identity, name, cancellationToken).ConfigureAwait(false))
            {
                await DatabaseLinkFrame.WriteAsync(stream, Denied, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var response = operation.Query
                ? await QueryAsync(operation.Sql, cancellationToken).ConfigureAwait(false)
                : Encoding.UTF8.GetBytes((await _database.ExecuteSqlAsync(operation.Sql, cancellationToken).ConfigureAwait(false)).ToString(CultureInfo.InvariantCulture));
            var frame = new byte[response.Length + 1];
            response.CopyTo(frame, 1);
            await DatabaseLinkFrame.WriteAsync(stream, frame, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes supported scalar types after checking variable-size values before encoding.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="value">SQL scalar.</param>
    internal static void WriteValue(Utf8JsonWriter writer, object? value)
    {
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
    /// <param name="sql">Trusted registered SQL.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Bounded UTF-8 JSON array.</returns>
    /// <exception cref="InvalidDataException">Result exceeds limits.</exception>
    private async Task<byte[]> QueryAsync(string sql, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();
        var rows = 0;
        var cursor = _snapshot().QuerySql(sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                rows++;
                if (rows > MaximumRows || row.Count > 128)
                {
                    throw new InvalidDataException("Query result exceeds link limits.");
                }

                writer.WriteStartObject();
                foreach (var cell in row)
                {
                    if (cell.Key.Length > 128 || writer.BytesCommitted + writer.BytesPending > DatabaseLinkFrame.MaximumLength - ScalarReserve)
                    {
                        throw new InvalidDataException("Query result exceeds link limits.");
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
}
