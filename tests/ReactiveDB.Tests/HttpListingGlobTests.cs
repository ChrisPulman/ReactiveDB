// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-key wildcard matching during object listing.</summary>
public sealed class HttpListingGlobTests
{
    /// <summary>Maximum pages for a single-page fixture.</summary>
    private const int PageLimit = 1;

    /// <summary>One character beyond the maximum pattern length.</summary>
    private const int OversizedPattern = 4097;

    /// <summary>Matches Unicode keys using the same full-string glob rules as SQL.</summary>
    /// <param name="key">One listed object key.</param>
    /// <param name="pattern">Whole-key glob.</param>
    /// <param name="matches">Expected match result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("dir/sub/readme.txt", "*.txt", true)]
    [Arguments("dir/sub/readme.txt", "readme.txt", false)]
    [Arguments("dir/sub/xyz", "dir/*/x?z", true)]
    [Arguments("a*b", @"a\*b", true)]
    [Arguments("a?b", @"a\?b", true)]
    [Arguments("a[b", @"a\[b", true)]
    [Arguments("fileb", "file[a-c]", true)]
    [Arguments("fileB", "file[a-c]", false)]
    [Arguments("filez", "file[!a-c]", true)]
    [Arguments("filea", "file[!a-c]", false)]
    [Arguments("]", "[]]", true)]
    [Arguments("-", "[a-]", true)]
    [Arguments("😀", "?", true)]
    [Arguments("😇x", "*[😀-🙏]x", true)]
    [Arguments("é", "[a-z]", false)]
    [Arguments("É", "é", false)]
    [Arguments("xaabxc", "*a*b*c", true)]
    [Arguments("xaabx", "*a*b*c", false)]
    [Arguments("abc", "abc**", true)]
    [Arguments("abcd", @"abc\", false)]
    [Arguments("abc", "[", false)]
    [Arguments("abc", "[!", false)]
    [Arguments("abc", "[]", false)]
    [Arguments("abc", "[z-a]", false)]
    [Arguments("abc", @"abc\", false)]
    public async Task MatchesWholeKeys(string key, string pattern, bool matches)
    {
        var entries = HttpListingFixture.Entry(key);
        using var client = HttpFixture.Client(_ => HttpListingFixture.Page(entries));
        var results = await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            pattern,
            PageLimit,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(results.Length).IsEqualTo(matches ? 1 : 0);
        if (!matches)
        {
            return;
        }

        await Assert.That(results[0].Key).IsEqualTo(key);
    }

    /// <summary>Rejects null, empty and oversized patterns without requesting a page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidPatternSizeDoesNotRequestPage()
    {
        var calls = 0;
        using var client = HttpFixture.Client(_ =>
        {
            calls++;
            return HttpListingFixture.Page(string.Empty);
        });
        await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            null!,
            PageLimit,
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            string.Empty,
            PageLimit,
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        var oversized = new string('x', OversizedPattern);
        await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            oversized,
            PageLimit,
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(calls).IsEqualTo(0);
    }
}
