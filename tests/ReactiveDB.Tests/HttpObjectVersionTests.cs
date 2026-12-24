// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB.Tests;

/// <summary>Checks object version consistency across HTTP range requests.</summary>
public sealed class HttpObjectVersionTests
{
    /// <summary>Maximum allowed object size.</summary>
    private const long MaximumBytes = 100;

    /// <summary>Original object size.</summary>
    private const long ObjectLength = 4;

    /// <summary>First explicitly requested byte offset.</summary>
    private const long FirstOffset = 1;

    /// <summary>Second explicitly requested byte offset.</summary>
    private const long SecondOffset = 2;

    /// <summary>Number of requests through the failed read.</summary>
    private const int RequestCount = 3;

    /// <summary>Number of range reads following the initial probe.</summary>
    private const int RangeRequestCount = 2;

    /// <summary>Probe byte.</summary>
    private const byte ProbeByte = 0x11;

    /// <summary>First range byte.</summary>
    private const byte FirstByte = 0x22;

    /// <summary>Second range byte.</summary>
    private const byte SecondByte = 0x33;

    /// <summary>Requires a strong validator on the initial range response.</summary>
    /// <param name="weak">Whether the response supplies a weak validator instead of none.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProbeRejectsMissingOrWeakValidator(bool weak)
    {
        using var client = HttpFixture.Client(_ =>
        {
            var response = HttpFixture.Partial(0, ObjectLength, [ProbeByte]);
            response.Headers.ETag = weak ? EntityTagHeaderValue.Parse("W/\"v1\"") : null;
            return response;
        });
        await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a changed object after an earlier successful read.</summary>
    /// <param name="failure">Invalid response scenario.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("changed")]
    [Arguments("weak")]
    [Arguments("missing")]
    [Arguments("length")]
    [Arguments("precondition")]
    public async Task LaterReadRejectsVersionChanges(string failure)
    {
        var calls = 0;
        var requests = new List<(string Range, string Match)>();
        using var client = HttpFixture.Client(request =>
        {
            calls++;
            if (calls == 1)
            {
                return HttpFixture.Partial(0, ObjectLength, [ProbeByte]);
            }

            requests.Add((request.Headers.Range?.ToString() ?? string.Empty, request.Headers.IfMatch.ToString()));
            return calls == RangeRequestCount
                ? HttpFixture.Partial(FirstOffset, ObjectLength, [FirstByte])
                : ChangedResponse(failure);
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes);
        var first = new byte[1];
        await Assert.That(await source.ReadAsync(FirstOffset, first)).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo(FirstByte);

        var second = new byte[1];
        await Assert.That(async () => await source.ReadAsync(SecondOffset, second)).Throws<InvalidDataException>();
        await Assert.That(calls).IsEqualTo(RequestCount);
        await Assert.That(requests.Count).IsEqualTo(RangeRequestCount);
        await Assert.That(requests[0]).IsEqualTo(("bytes=1-1", "\"v1\""));
        await Assert.That(requests[1]).IsEqualTo(("bytes=2-2", "\"v1\""));
    }

    /// <summary>Creates a response that cannot be used for the pinned object version.</summary>
    /// <param name="failure">Invalid response scenario.</param>
    /// <returns>A response owned by the HTTP client.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scenario is unknown.</exception>
    private static HttpResponseMessage ChangedResponse(string failure)
    {
        if (failure == "precondition")
        {
            return new(HttpStatusCode.PreconditionFailed);
        }

        var total = failure == "length" ? ObjectLength + 1 : ObjectLength;
        var response = HttpFixture.Partial(SecondOffset, total, [SecondByte], failure == "changed" ? "v2" : "v1");
        if (failure == "weak")
        {
            response.Headers.ETag = EntityTagHeaderValue.Parse("W/\"v1\"");
        }
        else if (failure == "missing")
        {
            response.Headers.ETag = null;
        }
        else if (failure is not ("changed" or "length"))
        {
            response.Dispose();
            throw new ArgumentOutOfRangeException(nameof(failure));
        }

        return response;
    }
}
