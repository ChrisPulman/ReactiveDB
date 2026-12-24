// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks HTTP object transport and protocol errors cannot expose signed URLs or response details.</summary>
public sealed class HttpObjectErrorTests
{
    /// <summary>Private response or transport information.</summary>
    private const string Secret = "signed-query-secret";

    /// <summary>Trusted object allowance.</summary>
    private const long MaximumBytes = 64;

    /// <summary>Range-backed fixture length.</summary>
    private const long ObjectLength = 4;

    /// <summary>Probe plus one failing read request.</summary>
    private const int ReadRequestCount = 2;

    /// <summary>Sanitizes transport failures at probe time and after a successful probe.</summary>
    /// <param name="kind">Transport failure selector.</param>
    /// <param name="afterProbe">Whether the failure occurs during a later range read.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    public async Task TransportFailuresAreRedacted(int kind, bool afterProbe)
    {
        var calls = 0;
        using var client = HttpFixture.Client(_ =>
        {
            calls++;
            return afterProbe && calls == 1 ? HttpFixture.Partial(0, ObjectLength, [0]) : throw Failure(kind);
        });
        var error = await Assert.That(async () =>
        {
            var value = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes);
            _ = await value.ReadAsync(0, new byte[1]);
        }).Throws<InvalidDataException>();
        await CheckRedactionAsync(error!);
        await Assert.That(calls).IsEqualTo(afterProbe ? ReadRequestCount : 1);
    }

    /// <summary>Rejects redirect and server responses without exposing URL, reason phrase or response body.</summary>
    /// <param name="status">Rejected response status.</param>
    /// <param name="afterProbe">Whether the status follows a valid range probe.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.MovedPermanently, false)]
    [Arguments(HttpStatusCode.MovedPermanently, true)]
    [Arguments(HttpStatusCode.TemporaryRedirect, false)]
    [Arguments(HttpStatusCode.TemporaryRedirect, true)]
    [Arguments(HttpStatusCode.InternalServerError, false)]
    [Arguments(HttpStatusCode.InternalServerError, true)]
    [Arguments(HttpStatusCode.BadGateway, false)]
    [Arguments(HttpStatusCode.BadGateway, true)]
    [Arguments(HttpStatusCode.ServiceUnavailable, false)]
    [Arguments(HttpStatusCode.ServiceUnavailable, true)]
    public async Task ErrorResponsesAreRedacted(HttpStatusCode status, bool afterProbe)
    {
        var calls = 0;
        using var client = HttpFixture.Client(_ =>
        {
            calls++;
            if (afterProbe && calls == 1)
            {
                return HttpFixture.Partial(0, ObjectLength, [0]);
            }

            var response = new HttpResponseMessage(status) { ReasonPhrase = Secret, Content = new StringContent(Secret) };
            response.Headers.Location = new($"https://example.invalid/private?signature={Secret}");
            return response;
        });
        var error = await Assert.That(async () =>
        {
            var value = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes);
            _ = await value.ReadAsync(0, new byte[1]);
        }).Throws<InvalidDataException>();
        await CheckRedactionAsync(error!);
    }

    /// <summary>Creates a provider failure containing private signed query details.</summary>
    /// <param name="kind">Transport failure selector.</param>
    /// <returns>Transport exception.</returns>
    private static Exception Failure(int kind) => kind switch
    {
        0 => new HttpRequestException($"https://example.invalid/data?signature={Secret}"),
        1 => new IOException(Secret),
        _ => new TaskCanceledException(Secret),
    };

    /// <summary>Checks the public failure contains neither private values nor an inner transport exception.</summary>
    /// <param name="error">Sanitized public error.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRedactionAsync(InvalidDataException error)
    {
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.Message.Contains(Secret, StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("hidden", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("example.invalid", StringComparison.Ordinal)).IsFalse();
    }
}
