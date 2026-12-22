// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON cursor cleanup while retaining caller stream ownership.</summary>
public sealed class FileJsonEdgeTests
{
    /// <summary>Number of records used by schema inference.</summary>
    private const int SampleSize = 128;

    /// <summary>Rejects newly introduced fields beyond the sampled prefix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateNewFieldFails()
    {
        await using var input = Input("{\"a\":2,\"late\":null}");
        var data = await SqlFileJson.ReadAsync(input, CancellationToken.None);
        await Assert.That(async () => await data.Rows.ToArrayAsync()).Throws<JsonException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Retains case-insensitive known keys, missing nulls and last-key-wins values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateKnownAndMissingFields()
    {
        await using var input = Input("{\"A\":2,\"a\":3}\n{}");
        var data = await SqlFileJson.ReadAsync(input, CancellationToken.None);
        var rows = await data.Rows.ToArrayAsync();
        const long expected = 3;
        await Assert.That(rows[SampleSize][0]).IsEqualTo(expected);
        await Assert.That(rows[SampleSize + 1][0]).IsNull();
    }

    /// <summary>Discovery failures release their cursor without closing the input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MalformedDiscoveryLeavesStreamOpen()
    {
        await using var input = new MemoryStream("[1]"u8.ToArray());
        await Assert.That(async () => await SqlFileJson.ReadAsync(input, CancellationToken.None)).Throws<JsonException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Disposing a partially replayed sample retains the input stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialReplayLeavesStreamOpen()
    {
        await using var input = new MemoryStream("[{\"a\":1},{\"a\":2}]"u8.ToArray());
        var data = await SqlFileJson.ReadAsync(input, CancellationToken.None);
        await using (var cursor = data.Rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Creates a sampled prefix followed by additional JSON records.</summary>
    /// <param name="tail">Records after inference completes.</param>
    /// <returns>Caller-owned input.</returns>
    private static MemoryStream Input(string tail)
    {
        var text = new StringBuilder();
        for (var index = 0; index < SampleSize; index++)
        {
            _ = text.Append("{\"a\":1}\n");
        }

        _ = text.Append(tail);
        return new(Encoding.UTF8.GetBytes(text.ToString()));
    }
}
