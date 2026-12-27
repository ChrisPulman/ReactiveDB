// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Grants SQL bounded HTTP object reads and optional manifest-based publication.</summary>
[System.Diagnostics.DebuggerDisplay("SQL HTTP grant ({MaxPublicationBytes} bytes)")]
public sealed class HttpSqlFileAccess : ISqlRemoteFileAccess, IDisposable
{
    /// <summary>Authorizes individual outbound requests.</summary>
    private readonly Func<HttpMethod, Uri, bool> _authorize;

    /// <summary>Resolves optional completion markers.</summary>
    private readonly Func<Uri, Uri?>? _manifest;

    /// <summary>Routes HTTP object operations through the host policy.</summary>
    private readonly HttpClient _client;

    /// <summary>Initializes a new instance of the <see cref="HttpSqlFileAccess"/> class.</summary>
    /// <param name="authorize">Host policy for each GET. The URI may contain credentials.</param>
    /// <param name="maxBytes">Maximum accepted object size.</param>
    public HttpSqlFileAccess(Func<HttpMethod, Uri, bool> authorize, long maxBytes)
        : this(authorize, maxBytes, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HttpSqlFileAccess"/> class.</summary>
    /// <param name="authorize">Host policy for each GET and PUT. The URI may contain credentials.</param>
    /// <param name="maxBytes">Maximum accepted object size for reads and writes.</param>
    /// <param name="manifest">Optional host resolver for a data URL's completion marker. A null result permits direct reads only.</param>
    /// <exception cref="ArgumentNullException">The host policy is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The byte limit is not positive.</exception>
    public HttpSqlFileAccess(Func<HttpMethod, Uri, bool> authorize, long maxBytes, Func<Uri, Uri?>? manifest)
        : this(authorize, maxBytes, manifest, HttpObject.SendAuthorizedAsync)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HttpSqlFileAccess"/> class with a controlled transport.</summary>
    /// <param name="authorize">Per-request host policy.</param>
    /// <param name="maxBytes">Maximum accepted object size.</param>
    /// <param name="manifest">Optional completion marker resolver.</param>
    /// <param name="send">Transport with redirects disabled.</param>
    /// <exception cref="ArgumentNullException">The host policy is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The byte limit is not positive.</exception>
    internal HttpSqlFileAccess(
        Func<HttpMethod, Uri, bool> authorize,
        long maxBytes,
        Func<Uri, Uri?>? manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        ArgumentNullException.ThrowIfNull(authorize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        _authorize = authorize;
        _manifest = manifest;
        MaxPublicationBytes = maxBytes;
        _client = new(new RequestPolicy(authorize, send));
    }

    /// <inheritdoc/>
    public long MaxPublicationBytes { get; }

    /// <inheritdoc/>
    public async ValueTask<ISqlRemoteFile> OpenAsync(string location, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var address = Address(location);
        var marker = Manifest(address);
        if (marker is null)
        {
            return await HttpObject.OpenAsync(_client, address, MaxPublicationBytes, cancellationToken).ConfigureAwait(false);
        }

        RequireAllowed(_authorize, HttpMethod.Get, address);
        return await HttpObject.OpenPublishedAsync(_client, address, marker, MaxPublicationBytes, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask PublishAsync(string location, Stream source, long length, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (length > MaxPublicationBytes)
        {
            throw new InvalidDataException("The remote SQL output exceeds the configured byte limit.");
        }

        var address = Address(location);
        var marker = Manifest(address) ?? throw new UnauthorizedAccessException("Remote SQL publication requires a host-configured manifest.");
        RequireAllowed(_authorize, HttpMethod.Put, marker);
        await HttpObject.PublishAsync(_client, address, marker, source, length, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _client.Dispose();

    /// <summary>Parses without reproducing the input in the failure.</summary>
    /// <param name="location">Remote URL.</param>
    /// <returns>The parsed URL.</returns>
    /// <exception cref="ArgumentException">The URL is invalid.</exception>
    private static Uri Address(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var address)
            ? address
            : throw new ArgumentException("A valid remote SQL object address is required.", nameof(location));

    /// <summary>Checks the host policy without propagating any callback details.</summary>
    /// <param name="authorize">Host policy callback.</param>
    /// <param name="method">HTTP request method.</param>
    /// <param name="address">Outbound destination.</param>
    /// <exception cref="UnauthorizedAccessException">The host denies access or the policy fails.</exception>
    private static void RequireAllowed(Func<HttpMethod, Uri, bool> authorize, HttpMethod method, Uri address)
    {
        bool allowed;
        try
        {
            allowed = authorize(method, address);
        }
        catch (Exception)
        {
            throw new UnauthorizedAccessException("The host could not authorize the remote SQL request.");
        }

        if (!allowed)
        {
            throw new UnauthorizedAccessException("The host denied the remote SQL request.");
        }
    }

    /// <summary>Resolves a marker without forwarding host callback exceptions.</summary>
    /// <param name="address">Remote object address.</param>
    /// <returns>The trusted resolver's marker, when configured.</returns>
    /// <exception cref="UnauthorizedAccessException">The resolver fails.</exception>
    private Uri? Manifest(Uri address)
    {
        try
        {
            return _manifest?.Invoke(address);
        }
        catch (Exception)
        {
            throw new UnauthorizedAccessException("The host could not resolve a remote SQL publication manifest.");
        }
    }

    /// <summary>Authorizes each request immediately before sending it.</summary>
    /// <param name="authorize">Host policy callback.</param>
    /// <param name="send">Transport with redirects disabled.</param>
    private sealed class RequestPolicy(
        Func<HttpMethod, Uri, bool> authorize,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireAllowed(authorize, request.Method, request.RequestUri!);
            return send(request, cancellationToken);
        }
    }
}
