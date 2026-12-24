// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks literal and URL-encoded object keys in listings.</summary>
public sealed class HttpListingKeyTests
{
    /// <summary>Maximum accepted key size in UTF-8 bytes.</summary>
    private const int MaximumBytes = 1_024;

    /// <summary>UTF-8 bytes in the repeated non-ASCII character.</summary>
    private const int CharacterBytes = 2;

    /// <summary>Default fixture object length.</summary>
    private const long ObjectLength = 3;

    /// <summary>Number of characters in one percent-encoded byte.</summary>
    private const int EscapeLength = 3;

    /// <summary>Strictly decodes escaped UTF-8 while preserving a literal plus sign.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UrlEncodedKeysPreservePlusAndSupplementaryText()
    {
        const string encoded = "folder%2F%F0%9F%98%80%2bliteral+%25";
        const string decoded = "folder/😀+literal+%";
        var entries = await ReadAsync(encoded, encodedKeys: true);
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(decoded);
        await Assert.That(entries[0].Length).IsEqualTo(ObjectLength);
        await Assert.That(entries[0].ETag).IsEqualTo("\"v1\"");
    }

    /// <summary>Without URL encoding, percent signs and plus signs are literal key characters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnencodedKeysRemainLiteral()
    {
        const string key = "folder/%F0%9F%98%80+%zz😀";
        var entries = await ReadAsync(key, encodedKeys: false);
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(key);
    }

    /// <summary>Rejects malformed percent escapes and invalid escaped UTF-8.</summary>
    /// <param name="key">Encoded key with an invalid escape or code point.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x%/0")]
    [Arguments("x%:0")]
    [Arguments("x%[0")]
    [Arguments("x%g0")]
    [Arguments("x%")]
    [Arguments("x%A")]
    [Arguments("x%GG")]
    [Arguments("x%0Z")]
    [Arguments("x%80")]
    [Arguments("x%C0%AF")]
    [Arguments("x%E2%82")]
    [Arguments("x%ED%A0%80")]
    [Arguments("x%F4%90%80%80")]
    public async Task InvalidEscapedKeysAreRejected(string key)
    {
        var failure = await Assert.That(async () => await ReadAsync(key, encodedKeys: true)).Throws<InvalidDataException>();
        await Assert.That(failure!.InnerException).IsNull();
    }

    /// <summary>The 1,024-byte limit applies to decoded UTF-8, not encoded character count.</summary>
    /// <param name="encodedKeys">Whether the page declares URL-encoded keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AcceptsExactUtf8ByteLimit(bool encodedKeys)
    {
        var expected = new string('é', MaximumBytes / CharacterBytes);
        var entries = await ReadAsync(Encode(expected, encodedKeys), encodedKeys);
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(expected);
        await Assert.That(Encoding.UTF8.GetByteCount(entries[0].Key)).IsEqualTo(MaximumBytes);
    }

    /// <summary>A key over the decoded UTF-8 byte limit fails even when encoded.</summary>
    /// <param name="encodedKeys">Whether the page declares URL-encoded keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsAboveUtf8ByteLimit(bool encodedKeys)
    {
        var key = $"{new string('é', MaximumBytes / CharacterBytes)}x";
        var failure = await Assert.That(async () => await ReadAsync(Encode(key, encodedKeys), encodedKeys)).Throws<InvalidDataException>();
        await Assert.That(failure!.InnerException).IsNull();
    }

    /// <summary>Applies the decoded limit to keys longer than 3,072 encoded characters.</summary>
    /// <param name="overLimit">Whether the decoded key exceeds the byte limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FullyEscapedAsciiRespectsDecodedLimit(bool overLimit)
    {
        var count = MaximumBytes + (overLimit ? 1 : 0);
        var builder = new StringBuilder();
        for (var index = 0; index < count; index++)
        {
            _ = builder.Append("%61");
        }

        var key = builder.ToString();
        await Assert.That(key.Length).IsEqualTo(count * EscapeLength);
        if (overLimit)
        {
            await Assert.That(async () => await ReadAsync(key, encodedKeys: true)).Throws<InvalidDataException>();
            return;
        }

        var entries = await ReadAsync(key, encodedKeys: true);
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(new('a', MaximumBytes));
    }

    /// <summary>Counts an unescaped multibyte rune against the decoded limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOverflowFromFinalLiteralRune()
    {
        const int suffixBudget = 2;
        var key = $"%61{new string('a', MaximumBytes - suffixBudget)}é";
        var failure = await Assert.That(async () => await ReadAsync(key, encodedKeys: true)).Throws<InvalidDataException>();
        await Assert.That(failure!.InnerException).IsNull();
    }

    /// <summary>Encodes the boundary fixture in the same form as an encoded listing.</summary>
    /// <param name="key">Literal fixture key.</param>
    /// <param name="encodedKeys">Whether to percent-encode the key.</param>
    /// <returns>Page key text.</returns>
    private static string Encode(string key, bool encodedKeys)
    {
        if (!encodedKeys)
        {
            return key;
        }

        var result = new StringBuilder();
        foreach (var character in key)
        {
            _ = result.Append(character == 'é' ? "%C3%A9" : "x");
        }

        return result.ToString();
    }

    /// <summary>Enumerates a single fake listing page containing the supplied key.</summary>
    /// <param name="key">Key text stored in the XML response.</param>
    /// <param name="encodedKeys">Whether to declare URL encoding.</param>
    /// <returns>Collected listing entries.</returns>
    private static async Task<HttpObjectEntry[]> ReadAsync(string key, bool encodedKeys)
    {
        var encoding = encodedKeys ? "<EncodingType>url</EncodingType>" : string.Empty;
        var xml = $"<ListBucketResult>{encoding}{HttpListingFixture.Entry(key)}<IsTruncated>false</IsTruncated></ListBucketResult>";
        var body = Encoding.UTF8.GetBytes(xml);
        using var client = HttpFixture.Client(_ => HttpFixture.Full(body));
        return await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", 1, CancellationToken.None).ToArrayAsync();
    }
}
