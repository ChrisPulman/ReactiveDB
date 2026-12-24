// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Http;

namespace ReactiveDB.Tests;

/// <summary>Checks that ORC readers consume asynchronous HTTP range streams without synchronous reads.</summary>
public sealed class HttpObjectOrcTests
{
    /// <summary>ORC signed integer physical kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Independently encoded integer value.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Reads ORC metadata and rows through independent cursors over one range-backed object.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsMetadataAndRowsUsingRangeRequests()
    {
        await using var fixture = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54]);
        var bytes = fixture.ToArray();
        var offsets = new List<long>();
        var tags = new List<string?>();
        using var client = HttpFixture.Client(request => Respond(request, bytes, offsets, tags));
        var value = await HttpObject.OpenAsync(client, HttpFixture.Address, bytes.Length, CancellationToken.None);
        await using var metadataStream = value.OpenRead();
        var metadata = await OrcFile.ReadMetadataAsync(metadataStream, CancellationToken.None);
        await Assert.That(metadata.RowCount).IsEqualTo(1UL);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(1);
        var metadataPosition = metadataStream.Position;
        await using var rowsStream = value.OpenRead();
        var found = false;
        await foreach (var row in OrcFile.ReadAsync(rowsStream, CancellationToken.None))
        {
            await Assert.That(found).IsFalse();
            await Assert.That(row.Count).IsEqualTo(1);
            await Assert.That(row["v"]).IsEqualTo(ExpectedValue);
            found = true;
        }

        await Assert.That(found).IsTrue();
        await Assert.That(metadataStream.Position).IsEqualTo(metadataPosition);
        await Assert.That(rowsStream.CanRead).IsTrue();
        await Assert.That(metadataStream.CanRead).IsTrue();
        await Assert.That(offsets).Contains(bytes.LongLength - 1);
        await Assert.That(tags[0]).IsNull();
        for (var index = 1; index < tags.Count; index++)
        {
            await Assert.That(tags[index]).IsEqualTo("\"v1\"");
        }
    }

    /// <summary>Serves only requested byte ranges and records version preconditions.</summary>
    /// <param name="request">HTTP range request.</param>
    /// <param name="bytes">Independent ORC container bytes.</param>
    /// <param name="offsets">Requested starting positions.</param>
    /// <param name="tags">Observed entity-tag preconditions.</param>
    /// <returns>A matching partial response.</returns>
    /// <exception cref="InvalidOperationException">A request contains no byte range.</exception>
    private static HttpResponseMessage Respond(HttpRequestMessage request, byte[] bytes, List<long> offsets, List<string?> tags)
    {
        using var ranges = request.Headers.Range!.Ranges.GetEnumerator();
        if (ranges.MoveNext())
        {
            var range = ranges.Current;
            var start = checked((int)range.From!.Value);
            var end = checked((int)range.To!.Value);
            offsets.Add(start);
            tags.Add(request.Headers.IfMatch.ToString());
            if (request.Headers.IfMatch.Count == 0)
            {
                tags[^1] = null;
            }

            return HttpFixture.Partial(start, bytes.LongLength, bytes.AsSpan(start, end - start + 1).ToArray());
        }

        throw new InvalidOperationException("A byte range is required.");
    }
}
