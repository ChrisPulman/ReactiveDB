// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies composite index prefix seeks across index pages.</summary>
public sealed class SqliteSeekCompositeTests
{
    /// <summary>The magnitude of the fixture prefix bounds.</summary>
    private const int PrefixBound = 12;

    /// <summary>The number of tags per prefix.</summary>
    private const int TagsPerPrefix = 10;

    /// <summary>The number of fields in a physical index entry.</summary>
    private const int EntryWidth = 3;

    /// <summary>Checks every prefix and its descending suffix order, including interior records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialPrefixesReturnEveryMatchingEntryInIndexOrder()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        for (long prefix = -PrefixBound; prefix < PrefixBound; prefix++)
        {
            var rows = new List<IReadOnlyList<object?>>();
            await foreach (var row in snapshot.SeekIndexAsync("ix_mix", [prefix], CancellationToken.None))
            {
                rows.Add(row);
            }

            await Assert.That(rows.Count).IsEqualTo(TagsPerPrefix);
            for (var position = 0; position < rows.Count; position++)
            {
                var suffix = TagsPerPrefix - 1 - position;
                await Assert.That(rows[position].Count).IsEqualTo(EntryWidth);
                await Assert.That(rows[position][0]).IsEqualTo((object)prefix);
                await Assert.That(rows[position][1]).IsEqualTo((object)$"t{suffix}");
                await Assert.That(rows[position][2]).IsEqualTo((object)(((prefix + PrefixBound) * TagsPerPrefix) + suffix + 1));
            }
        }
    }

    /// <summary>Checks full declared keys using case insensitive descending text comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullKeysMatchCaseInsensitiveTagsAcrossEveryPrefix()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        for (long prefix = -PrefixBound; prefix < PrefixBound; prefix++)
        {
            for (var suffix = 0; suffix < TagsPerPrefix; suffix++)
            {
                var rows = new List<IReadOnlyList<object?>>();
                await foreach (var row in snapshot.SeekIndexAsync("ix_mix", [prefix, $"T{suffix}"], CancellationToken.None))
                {
                    rows.Add(row);
                }

                await Assert.That(rows.Count).IsEqualTo(1);
                await Assert.That(rows[0].Count).IsEqualTo(EntryWidth);
                await Assert.That(rows[0][0]).IsEqualTo((object)prefix);
                await Assert.That(rows[0][1]).IsEqualTo((object)$"t{suffix}");
                await Assert.That(rows[0][2]).IsEqualTo((object)(((prefix + PrefixBound) * TagsPerPrefix) + suffix + 1));
            }
        }
    }
}
