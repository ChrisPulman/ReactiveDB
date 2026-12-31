// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Verification;

/// <summary>Repeats a package download after a short network failure, such as a failed name lookup on a hosted runner.</summary>
/// <param name="transport">Performs each request.</param>
/// <param name="firstDelay">Pause after the first failure. Each later pause is twice as long.</param>
internal sealed class DownloadRetryHandler(HttpMessageHandler transport, TimeSpan firstDelay) : DelegatingHandler(transport)
{
    /// <summary>Requests before the failure is reported.</summary>
    internal const int Attempts = 6;

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var delay = firstDelay;
        var attempt = 1;
        while (true)
        {
            HttpResponseMessage? response = null;
            string problem;
            try
            {
                response = await base.SendAsync(request, cancellationToken);
                if (attempt == Attempts || !IsTemporary(response.StatusCode))
                {
                    // An interrupted body is repeated too, so the caller gets it complete.
                    await response.Content.LoadIntoBufferAsync(cancellationToken);
                    return response;
                }

                problem = $"status {(int)response.StatusCode}";
            }
            catch (Exception error) when (attempt < Attempts && error is (HttpRequestException or IOException))
            {
                problem = error.Message;
            }

            response?.Dispose();
            var report = $"Attempt {attempt} of {Attempts} for {request.RequestUri} failed: {problem}. The next one starts in {delay.TotalSeconds:0} seconds.";
            await Console.Error.WriteLineAsync(report.AsMemory(), cancellationToken);
            await Task.Delay(delay, cancellationToken);
            delay += delay;
            attempt++;
        }
    }

    /// <summary>Identifies answers that a later request can change.</summary>
    /// <param name="status">Answer of the server.</param>
    /// <returns>Whether to ask again.</returns>
    private static bool IsTemporary(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
}
