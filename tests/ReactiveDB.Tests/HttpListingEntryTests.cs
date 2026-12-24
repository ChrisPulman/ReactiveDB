// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks complete-page validation of listed object entries.</summary>
public sealed class HttpListingEntryTests
{
    /// <summary>Allowed number of listing pages.</summary>
    private const int MaximumPages = 1;

    /// <summary>UTF-8 characters making a key longer than the byte limit.</summary>
    private const int OversizedKeyCharacters = 513;

    /// <summary>Pattern matching only the first entry in the fixture.</summary>
    private const string Pattern = "keep/*";

    /// <summary>Key of the valid matched entry preceding each invalid entry.</summary>
    private const string MatchedKey = "keep/good";

    /// <summary>Valid key for the unmatched entry.</summary>
    private const string ValidKey = "<Key>skip/bad</Key>";

    /// <summary>Valid entry size.</summary>
    private const string ValidSize = "<Size>1</Size>";

    /// <summary>Valid quoted strong entity tag.</summary>
    private const string ValidTag = "<ETag>&quot;v1&quot;</ETag>";

    /// <summary>Rejects missing, repeated, malformed and nested critical entry fields before yielding the page.</summary>
    /// <param name="key">Encoded key element or invalid replacement.</param>
    /// <param name="size">Encoded size element or invalid replacement.</param>
    /// <param name="tag">Encoded entity tag element or invalid replacement.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("", ValidSize, ValidTag)]
    [Arguments("<Key></Key>", ValidSize, ValidTag)]
    [Arguments("<Key>skip/bad</Key><Key>skip/bad</Key>", ValidSize, ValidTag)]
    [Arguments("<Key>skip/<part>bad</part></Key>", ValidSize, ValidTag)]
    [Arguments(ValidKey, "", ValidTag)]
    [Arguments(ValidKey, "<Size></Size>", ValidTag)]
    [Arguments(ValidKey, "<Size>1</Size><Size>1</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size>-1</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size>+1</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size> 1</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size>1.0</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size>9223372036854775808</Size>", ValidTag)]
    [Arguments(ValidKey, "<Size><part>1</part></Size>", ValidTag)]
    [Arguments(ValidKey, ValidSize, "")]
    [Arguments(ValidKey, ValidSize, "<ETag></ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>&quot;v1&quot;</ETag><ETag>&quot;v1&quot;</ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>W/&quot;v1&quot;</ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>*</ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>v1</ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>&quot;é&quot;</ETag>")]
    [Arguments(ValidKey, ValidSize, "<ETag>&quot;<part>v1</part>&quot;</ETag>")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsMalformedEntry(string key, string size, string tag) => AssertRejectedAsync(key, size, tag);

    /// <summary>Rejects keys beyond the UTF-8 byte limit even when the pattern does not match.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedUtf8Key()
    {
        var key = $"<Key>{new string('é', OversizedKeyCharacters)}</Key>";
        await AssertRejectedAsync(key, ValidSize, ValidTag);
    }

    /// <summary>Checks an invalid later entry prevents the valid earlier entry from being yielded.</summary>
    /// <param name="key">Encoded key element.</param>
    /// <param name="size">Encoded size element.</param>
    /// <param name="tag">Encoded entity tag element.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(string key, string size, string tag)
    {
        var entries = $"{HttpListingFixture.Entry(MatchedKey)}<Contents>{key}{size}{tag}</Contents>";
        using var client = HttpFixture.Client(_ => HttpListingFixture.Page(entries));
        var yielded = new List<HttpObjectEntry>();
        await Assert.That(async () =>
        {
            await foreach (var entry in HttpObject.ListS3Async(client, HttpListingFixture.Address, Pattern, MaximumPages, CancellationToken.None))
            {
                yielded.Add(entry);
            }
        }).Throws<InvalidDataException>();
        await Assert.That(yielded.Count).IsEqualTo(0);
    }
}
