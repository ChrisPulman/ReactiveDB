// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Checks URL component encoding.</summary>
public sealed class UrlCodecTests
{
    /// <summary>Checks UTF-8, safe characters, and percent handling.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Values() => GroupingAssertions.CheckAsync(
        "SELECT url_encode('AZaz09-_.~ /+%é😀'), url_decode('AZaz09-_.~%20%2f%2B%25%c3%a9%F0%9F%98%80'), "
        + "url_decode('a+b'), url_decode('é%20x'), url_encode(''), url_decode(''), url_encode(NULL), url_decode(NULL)",
        [["AZaz09-_.~%20%2F%2B%25%C3%A9%F0%9F%98%80", "AZaz09-_.~ /+%é😀", "a+b", "é x", string.Empty, string.Empty, null, null]]);

    /// <summary>Requires two hexadecimal digits after each percent sign.</summary>
    /// <param name="text">Malformed component.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("%GG")]
    [Arguments("%")]
    [Arguments("%4")]
    [Arguments("a%20b%2z")]
    [Arguments("% 1")]
    public async Task MalformedEscape(string text) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT url_decode('{text}')", CancellationToken.None).ToArrayAsync())
            .Throws<System.Text.DecoderFallbackException>().WithMessageContaining("Invalid URL encoding");

    /// <summary>Rejects invalid arity and invalid decoded UTF-8.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "url_encode()", "url_decode('a','b')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {sql}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT url_decode('%E9')", CancellationToken.None).ToArrayAsync()).Throws<System.Text.DecoderFallbackException>();
    }
}
