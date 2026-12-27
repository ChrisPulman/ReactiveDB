// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB;

/// <summary>Publishes immutable objects by writing a separate completion manifest last.</summary>
public sealed partial class HttpObject
{
    /// <summary>Uploads exactly the remaining source bytes and then creates a completion manifest.</summary>
    /// <param name="dataAddress">Destination for the data.</param>
    /// <param name="manifestAddress">Distinct destination for the completion marker.</param>
    /// <param name="source">Readable stream consumed from its current position and left open.</param>
    /// <param name="length">Exact number of remaining bytes.</param>
    /// <param name="cancellationToken">Cancels upload or publication.</param>
    /// <returns>Completion of both writes.</returns>
    /// <exception cref="ArgumentException">Invalid destination, source or length.</exception>
    /// <exception cref="InvalidDataException">The export could not be confirmed.</exception>
    /// <remarks>Use fresh, trusted, create-only targets. A lost manifest response leaves the commit outcome unknown. Check with OpenPublishedAsync before retrying.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task PublishAsync(Uri dataAddress, Uri manifestAddress, Stream source, long length, CancellationToken cancellationToken) =>
        PublishAsync(Transport, dataAddress, manifestAddress, source, length, cancellationToken);

    /// <summary>Opens the representation identified by a published manifest at a trusted location.</summary>
    /// <param name="dataAddress">Trusted data location, possibly with refreshed credentials.</param>
    /// <param name="manifestAddress">Trusted completion marker location.</param>
    /// <param name="maxBytes">Positive maximum object size.</param>
    /// <param name="cancellationToken">Cancels discovery and opening.</param>
    /// <returns>The validated version of the data.</returns>
    /// <exception cref="ArgumentException">Invalid location or size limit.</exception>
    /// <exception cref="InvalidDataException">No matching publication could be validated.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<HttpObject> OpenPublishedAsync(Uri dataAddress, Uri manifestAddress, long maxBytes, CancellationToken cancellationToken) =>
        OpenPublishedAsync(Transport, dataAddress, manifestAddress, maxBytes, cancellationToken);

    /// <summary>Publishes over a controlled transport.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="dataAddress">Data location.</param>
    /// <param name="manifestAddress">Commit location.</param>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="length">Exact byte count.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Publication completion.</returns>
    /// <exception cref="ArgumentException">Invalid input stream.</exception>
    /// <exception cref="InvalidDataException">Publication failed.</exception>
    internal static async Task PublishAsync(HttpClient client, Uri dataAddress, Uri manifestAddress, Stream source, long length, CancellationToken cancellationToken)
    {
        ValidateTargets(client, dataAddress, manifestAddress);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (!source.CanRead)
        {
            throw new ArgumentException("A readable source is required.", nameof(source));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var publicationStarted = false;
        try
        {
            using var dataDeadline = Deadline(cancellationToken);
            using var content = new UploadContent(source, length, dataDeadline.Token);
            var tag = await PutAsync(client, dataAddress, content, dataDeadline.Token).ConfigureAwait(false);
            if (!content.Completed || tag is null)
            {
                throw new InvalidDataException(Failure);
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var marker = new ByteArrayContent(CreateManifest(dataAddress, length, tag));
            using var manifestDeadline = Deadline(cancellationToken);
            publicationStarted = true;
            _ = await PutAsync(client, manifestAddress, marker, manifestDeadline.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (IsTransferError(error) || error is InvalidOperationException)
        {
            if (publicationStarted)
            {
                throw new InvalidDataException("Remote publication outcome is unknown. Reconcile the original data and manifest addresses with OpenPublishedAsync before retrying.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Reads a commit marker before requesting any data.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="dataAddress">Data location.</param>
    /// <param name="manifestAddress">Commit location.</param>
    /// <param name="maxBytes">Maximum object size.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Committed object.</returns>
    /// <exception cref="InvalidDataException">Publication is absent or inconsistent.</exception>
    internal static async Task<HttpObject> OpenPublishedAsync(HttpClient client, Uri dataAddress, Uri manifestAddress, long maxBytes, CancellationToken cancellationToken)
    {
        ValidateTargets(client, dataAddress, manifestAddress);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var bytes = await FetchMetadataAsync(client, manifestAddress, TagOffset + MaximumTagBytes, cancellationToken).ConfigureAwait(false);
            var (length, tag) = ParseManifest(dataAddress, bytes, maxBytes);
            return await OpenVersionAsync(client, dataAddress, length, tag, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (IsTransferError(error))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Opens the exact representation described by a manifest or listing.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="dataAddress">Authorized object endpoint.</param>
    /// <param name="length">Expected byte count.</param>
    /// <param name="tag">Strong validator.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Matching representation.</returns>
    /// <exception cref="InvalidDataException">Version or length mismatch.</exception>
    internal static async Task<HttpObject> OpenVersionAsync(HttpClient client, Uri dataAddress, long length, EntityTagHeaderValue tag, CancellationToken cancellationToken)
    {
        _ = ValidateAddress(dataAddress);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var deadline = Deadline(cancellationToken);
            using var request = Request(dataAddress, 0, 0);
            request.Headers.IfMatch.Add(tag);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (!tag.Equals(response.Headers.ETag))
            {
                throw new InvalidDataException(Failure);
            }

            var result = await InspectAsync(client, dataAddress, response, length, deadline.Token).ConfigureAwait(false);
            if (result.Length != length)
            {
                throw new InvalidDataException(Failure);
            }

            return result;
        }
        catch (Exception error) when (IsTransferError(error))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Ensures publication can never overwrite its own data target.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="dataAddress">Data target.</param>
    /// <param name="manifestAddress">Completion target.</param>
    /// <exception cref="ArgumentException">Both targets resolve to the same path.</exception>
    private static void ValidateTargets(HttpClient client, Uri dataAddress, Uri manifestAddress)
    {
        ArgumentNullException.ThrowIfNull(client);
        var data = ValidateAddress(dataAddress);
        var manifest = ValidateAddress(manifestAddress);
        if (data.GetLeftPart(UriPartial.Path) == manifest.GetLeftPart(UriPartial.Path))
        {
            throw new ArgumentException("Use distinct data and manifest paths.", nameof(manifestAddress));
        }
    }

    /// <summary>Creates one immutable object without overwriting an existing version.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="address">Target.</param>
    /// <param name="content">Request body.</param>
    /// <param name="token">Caller cancellation.</param>
    /// <returns>The server's validator, if present.</returns>
    /// <exception cref="InvalidDataException">The server did not confirm completion.</exception>
    private static async Task<EntityTagHeaderValue?> PutAsync(HttpClient client, Uri address, HttpContent content, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, address) { Content = content };
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        content.Headers.ContentType = new("application/octet-stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK or HttpStatusCode.NoContent))
        {
            throw new InvalidDataException(Failure);
        }

        return response.Headers.ETag;
    }
}
