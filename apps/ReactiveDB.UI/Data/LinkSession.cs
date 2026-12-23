// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace ReactiveDB.UI.Data;

/// <summary>A remote ReactiveDB link that runs operations registered by its server.</summary>
internal sealed class LinkSession : IDataSession
{
    /// <summary>Connection settings.</summary>
    private readonly LinkDetails _details;

    /// <summary>Client certificate with its private key.</summary>
    private readonly X509Certificate2 _certificate;

    /// <summary>Optional private trust roots.</summary>
    private readonly X509Certificate2Collection? _roots;

    /// <summary>Initializes a new instance of the <see cref="LinkSession"/> class.</summary>
    /// <param name="details">Connection settings.</param>
    private LinkSession(LinkDetails details)
    {
        _details = details;
        _certificate = X509CertificateLoader.LoadPkcs12FromFile(details.Certificate, details.Password);
        _roots = details.Authority.Length == 0 ? null : [X509CertificateLoader.LoadCertificateFromFile(details.Authority)];
    }

    /// <inheritdoc/>
    public string Name => _details.Host;

    /// <inheritdoc/>
    public string Adapter => "Database link";

    /// <inheritdoc/>
    public string Location => $"{_details.Host}:{_details.Port}";

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => "-- Replace this line with the name of an operation registered by the server";

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => AsyncEnumerable.Empty<CatalogItem>();

    /// <inheritdoc/>
    public async ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var client = await ConnectAsync(cancellationToken).ConfigureAwait(false);
        var response = await client.ExecuteAsync(sql.Trim(), cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(response);
        if (document.RootElement.ValueKind is not JsonValueKind.Array)
        {
            return new(null, document.RootElement.GetInt64(), 1);
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>(document.RootElement.GetArrayLength());
        foreach (var row in document.RootElement.EnumerateArray())
        {
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var property in row.EnumerateObject())
            {
                values[property.Name] = Value(property.Value);
            }

            rows.Add(values);
        }

        return new(ResultSet.FromNamed(rows.ToAsyncEnumerable(), cancellationToken), 0, 1);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation, int limit) => StarterSql;

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A database link runs only the operations registered by its server.");

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _certificate.Dispose();
        foreach (var root in _roots ?? [])
        {
            root.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Loads the certificates and verifies the server before the session is shown.</summary>
    /// <param name="details">Connection settings.</param>
    /// <param name="cancellationToken">Stops the handshake.</param>
    /// <returns>The session.</returns>
    internal static async Task<LinkSession> OpenAsync(LinkDetails details, CancellationToken cancellationToken)
    {
        var session = new LinkSession(details);
        try
        {
            await using var client = await session.ConnectAsync(cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Converts a JSON value.</summary>
    /// <param name="value">Response value.</param>
    /// <returns>A scalar, or the JSON text of a nested value.</returns>
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => Number(value),
        _ => value.GetRawText(),
    };

    /// <summary>Selects the most precise numeric type.</summary>
    /// <param name="value">JSON number.</param>
    /// <returns>An integer, decimal or floating-point value.</returns>
    private static object Number(JsonElement value)
    {
        if (value.TryGetInt64(out var integer))
        {
            return integer;
        }

        return value.TryGetDecimal(out var number) ? number : value.GetDouble();
    }

    /// <summary>Opens an authenticated connection for one operation.</summary>
    /// <param name="cancellationToken">Stops the connection.</param>
    /// <returns>The owned client.</returns>
    private async Task<DatabaseLinkClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(_details.Host, _details.Port, cancellationToken).ConfigureAwait(false);
            var mode = _details.CheckRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
            return await DatabaseLinkClient.ConnectAsync(new NetworkStream(socket, true), _details.Host, _certificate, _roots, mode, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
