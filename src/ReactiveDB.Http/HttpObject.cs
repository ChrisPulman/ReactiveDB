// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB;

/// <summary>Opens a bounded remote object at a single validated representation.</summary>
/// <remarks>Use only trusted addresses. Ranged reads require strong entity tags. Redirects are rejected.</remarks>
[System.Diagnostics.DebuggerDisplay("HTTP object ({Length} bytes)")]
public sealed partial class HttpObject : ISqlRemoteFile
{
    /// <summary>Maximum size retained when a server ignores ranges.</summary>
    private const int BufferLimit = 16 * 1024 * 1024;

    /// <summary>Per-request timeout in seconds, including response body reads.</summary>
    private const int DeadlineSeconds = 30;

    /// <summary>Failure text intentionally omits the address, headers and response body.</summary>
    private const string Failure = "Remote object unavailable, invalid, changed or over the configured limit.";

    /// <summary>Transport without ambient cookies or redirect handling.</summary>
    private static readonly SocketsHttpHandler Handler = new() { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None };

    /// <summary>Client shared across explicitly trusted object APIs.</summary>
    private static readonly HttpClient Transport = new(Handler, disposeHandler: false);

    /// <summary>Shares the handler for requests already submitted by a policy client.</summary>
    private static readonly HttpMessageInvoker AuthorizedTransport = new(Handler, disposeHandler: false);

    /// <summary>Transport used for requests.</summary>
    private readonly HttpClient _client;

    /// <summary>Trusted source address.</summary>
    private readonly Uri _address;

    /// <summary>Entity tag for conditional range requests.</summary>
    private readonly EntityTagHeaderValue? _tag;

    /// <summary>Materialized bytes when ranges are unavailable.</summary>
    private readonly byte[]? _buffer;

    /// <summary>Initializes a new instance of the <see cref="HttpObject"/> class.</summary>
    /// <param name="client">Transport.</param>
    /// <param name="address">Object location.</param>
    /// <param name="length">Representation length.</param>
    /// <param name="tag">Strong entity tag.</param>
    /// <param name="buffer">Complete local copy when available.</param>
    private HttpObject(HttpClient client, Uri address, long length, EntityTagHeaderValue? tag, byte[]? buffer)
    {
        _client = client;
        _address = address;
        Length = length;
        _tag = tag;
        _buffer = buffer;
    }

    /// <summary>Gets the validated representation length in bytes.</summary>
    public long Length { get; }

    /// <summary>Opens a trusted remote object without caller cancellation.</summary>
    /// <param name="address">Absolute source URI.</param>
    /// <param name="maxBytes">Maximum representation length.</param>
    /// <returns>The validated object.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<HttpObject> OpenAsync(Uri address, long maxBytes) => OpenAsync(address, maxBytes, CancellationToken.None);

    /// <summary>Probes a trusted HTTPS address or loopback HTTP address.</summary>
    /// <param name="address">Absolute URI without user information or a fragment.</param>
    /// <param name="maxBytes">Positive maximum object length. Full-body fallback also requires at most 16 MiB.</param>
    /// <param name="cancellationToken">Cancels the probe and any sequential download.</param>
    /// <returns>An immutable source of asynchronous byte ranges.</returns>
    /// <exception cref="ArgumentException">Invalid address or byte limit.</exception>
    /// <exception cref="InvalidDataException">The object cannot be validated or retrieved.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<HttpObject> OpenAsync(Uri address, long maxBytes, CancellationToken cancellationToken) =>
        OpenAsync(Transport, address, maxBytes, cancellationToken);

    /// <summary>Reads a range without caller cancellation.</summary>
    /// <param name="offset">First byte position.</param>
    /// <param name="destination">Caller buffer.</param>
    /// <returns>Number of bytes read.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ReadAsync(long offset, Memory<byte> destination) => ReadAsync(offset, destination, CancellationToken.None);

    /// <summary>Reads the requested range, clamped at the end of the object.</summary>
    /// <param name="offset">Zero-based byte position through the end of the object.</param>
    /// <param name="destination">Caller buffer. Discard its contents if the operation fails.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Number of bytes read.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Invalid offset.</exception>
    /// <exception cref="InvalidDataException">The object changed or the range could not be validated.</exception>
    public async ValueTask<int> ReadAsync(long offset, Memory<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Length);
        cancellationToken.ThrowIfCancellationRequested();
        var count = (int)Math.Min(destination.Length, Length - offset);
        if (count == 0)
        {
            return 0;
        }

        if (_buffer is not null)
        {
            _buffer.AsMemory((int)offset, count).CopyTo(destination);
            return count;
        }

        using var deadline = Deadline(cancellationToken);
        try
        {
            using var request = Request(_address, offset, offset + count - 1);
            request.Headers.IfMatch.Add(_tag!);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            ValidateRange(response, offset, count, Length, _tag!);
            await ReadBodyAsync(response.Content, destination[..count], deadline.Token).ConfigureAwait(false);
            return count;
        }
        catch (Exception error) when (IsTransferError(error))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Sends one request with redirect and cookie handling disabled.</summary>
    /// <param name="request">Already authorized request.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The response before reading its body.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<HttpResponseMessage> SendAuthorizedAsync(HttpRequestMessage request, CancellationToken token) =>
        AuthorizedTransport.SendAsync(request, token);

    /// <summary>Opens an object over an explicitly controlled transport.</summary>
    /// <param name="client">Transport with redirects and decompression disabled.</param>
    /// <param name="address">Trusted address.</param>
    /// <param name="maxBytes">Maximum representation size.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>The validated object.</returns>
    /// <exception cref="ArgumentException">Invalid object location.</exception>
    /// <exception cref="InvalidDataException">The transfer failed.</exception>
    internal static async Task<HttpObject> OpenAsync(HttpClient client, Uri address, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        _ = ValidateAddress(address);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = Deadline(cancellationToken);
        try
        {
            using var request = Request(address, 0, 0);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            return await InspectAsync(client, address, response, maxBytes, deadline.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (IsTransferError(error))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Restricts the address to trusted transport schemes.</summary>
    /// <param name="address">Target address.</param>
    /// <returns>A private copy whose components no other thread parses.</returns>
    /// <exception cref="ArgumentException">The address cannot be used.</exception>
    private static Uri ValidateAddress(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        // Uri parses its components on first use. Threads that share an address can then read wrong values or fail.
        var parsed = address.IsAbsoluteUri ? new Uri(address.OriginalString) : null;
        return parsed is not null && parsed.UserInfo.Length == 0 && parsed.Fragment.Length == 0
            && (parsed.Scheme == Uri.UriSchemeHttps || (parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback))
            ? parsed
            : throw new ArgumentException("Expected a trusted HTTPS or loopback HTTP address.", nameof(address));
    }

    /// <summary>Recognizes errors that may contain transport secrets.</summary>
    /// <param name="error">Incoming exception.</param>
    /// <returns>Whether to report a sanitized failure.</returns>
    private static bool IsTransferError(Exception error) =>
        error is HttpRequestException or IOException or OperationCanceledException or FormatException or TimeoutException;

    /// <summary>Starts the request budget.</summary>
    /// <param name="token">Caller cancellation.</param>
    /// <returns>A linked timeout source.</returns>
    private static CancellationTokenSource Deadline(CancellationToken token)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(DeadlineSeconds));
        return deadline;
    }

    /// <summary>Requests bytes in the original representation.</summary>
    /// <param name="address">Trusted URI.</param>
    /// <param name="first">First byte.</param>
    /// <param name="last">Last byte.</param>
    /// <returns>A request owned by the caller.</returns>
    private static HttpRequestMessage Request(Uri address, long first, long last)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Range = new(first, last);
        request.Headers.AcceptEncoding.Add(new("identity"));
        return request;
    }
}
