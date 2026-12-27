// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks child replacement beneath a dictionary whose own values are unchanged.</summary>
public sealed class ArrowChildDictionaryReplacementFixtureTests
{
    /// <summary>Resolves the current child dictionary while preserving already materialized rows.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsChildOnlyReplacementWithoutChangingEarlierRows()
    {
        var bytes = await ArrowIpcTests.ReadFixtureAsync("nested-child-only-replacement.arrows");
        await using var stream = new MemoryStream(bytes);
        var rows = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(((object?[])rows[0]["v"]!)[0]).IsEqualTo("red");
        await Assert.That(((object?[])rows[1]["v"]!)[0]).IsEqualTo("gold");
    }
}
