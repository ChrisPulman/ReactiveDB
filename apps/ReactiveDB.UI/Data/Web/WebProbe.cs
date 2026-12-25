// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Asks a server about an address after a transfer has failed, because the library does not tell the reason.</summary>
internal static class WebProbe
{
    /// <summary>Header with the region of a bucket.</summary>
    private const string RegionHeader = "x-amz-bucket-region";

    /// <summary>Encoding of a file that is sent unchanged.</summary>
    private const string Unchanged = "identity";

    /// <summary>First status with another address.</summary>
    private const int FirstRedirect = 300;

    /// <summary>Last status with another address.</summary>
    private const int LastRedirect = 399;

    /// <summary>Longest wait for an answer.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>Sends the requests with the same limits as the library: no redirects, no cookies and no decompression.</summary>
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None });

    /// <summary>Asks for the first byte of a file, and reads nothing but the headers of the answer.</summary>
    /// <param name="address">Accepted address.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The answer. A failure is part of it.</returns>
    internal static async Task<WebAnswer> AskAsync(Uri address, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Patience);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Range = new(0, 0);
            request.Headers.AcceptEncoding.Add(new(Unchanged));
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            return Read(address, response);
        }
        catch (HttpRequestException error)
        {
            return new(null) { Failure = error.HttpRequestError };
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(null) { IsLate = true };
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or FormatException)
        {
            return new(null);
        }
    }

    /// <summary>Reads the headers of an answer.</summary>
    /// <param name="address">Requested address.</param>
    /// <param name="response">Answer.</param>
    /// <returns>The facts.</returns>
    private static WebAnswer Read(Uri address, HttpResponseMessage response)
    {
        var headers = response.Content.Headers;
        var target = (int)response.StatusCode is >= FirstRedirect and <= LastRedirect ? response.Headers.Location : null;
        return new(response.StatusCode)
        {
            Length = headers.ContentRange?.Length ?? (response.StatusCode is HttpStatusCode.OK ? headers.ContentLength : null),
            HasVersion = response.Headers.ETag is { IsWeak: false },
            IsEncoded = IsEncoded(headers),
            Target = target is null or { IsAbsoluteUri: true } ? target : new(address, target),
            Region = response.Headers.TryGetValues(RegionHeader, out var regions) ? string.Concat(regions) : string.Empty,
        };
    }

    /// <summary>Reports whether the content is changed on its way.</summary>
    /// <param name="headers">Headers of the content.</param>
    /// <returns>Whether an encoding is named.</returns>
    private static bool IsEncoded(HttpContentHeaders headers)
    {
        foreach (var encoding in headers.ContentEncoding)
        {
            if (!encoding.Equals(Unchanged, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
