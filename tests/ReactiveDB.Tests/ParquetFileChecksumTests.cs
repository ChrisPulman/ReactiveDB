// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks FILE checksum tokens and the published file_reference vectors.</summary>
public sealed class ParquetFileChecksumTests
{
    /// <summary>Checks published rows 6 and 8 through 14 and standard empty/numeric vectors.</summary>
    /// <param name="text">Inline UTF-8 value.</param>
    /// <param name="token">Self-describing checksum.</param>
    /// <param name="expected">Expected outcome name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("hello", "SHA-256:2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", "Verified")]
    [Arguments("hello", "MD5:5d41402abc4b2a76b9719d911017c592", "Unsupported")]
    [Arguments("hello", "CRC32:3610a686", "Verified")]
    [Arguments("hello", "CRC32C:9a71bb4c", "Verified")]
    [Arguments(null, "ETAG:\"9b2cf535f27731c974343645a3985328\"", "Opaque")]
    [Arguments("hello", "UNKNOWN:0123456789abcdef", "Unsupported")]
    [Arguments("", "CRC32:00000000", "Verified")]
    [Arguments("", "CRC32C:00000000", "Verified")]
    [Arguments("", "SHA-256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "Verified")]
    [Arguments("123456789", "CRC32:cbf43926", "Verified")]
    [Arguments("123456789", "CRC32C:e3069283", "Verified")]
    [Arguments("hello", "CRC32:00000000", "Mismatch")]
    [Arguments("hello", "CRC32C:00000000", "Mismatch")]
    [Arguments("changed", "SHA-256:2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", "Mismatch")]
    [Arguments(null, "CRC32:3610a686", "NoInlineData")]
    [Arguments(null, null, "Absent")]
    [Arguments("", "", "Absent")]
    [Arguments("hello", "CRC32", "Malformed")]
    [Arguments("hello", ":12345678", "Malformed")]
    [Arguments("hello", "CRC32:", "Malformed")]
    [Arguments("hello", "CRC32:123", "Malformed")]
    [Arguments("hello", "CRC32:3610A686", "Malformed")]
    [Arguments("hello", "CRC32:3610g686", "Malformed")]
    [Arguments("hello", "CRC32:3610/686", "Malformed")]
    [Arguments("hello", "CRC32:3610:686", "Malformed")]
    [Arguments("hello", "crc32:3610a686", "Unsupported")]
    [Arguments("hello", "SHA1:anything", "Unsupported")]
    public async Task Verify(string? text, string? token, string expected)
    {
        var bytes = text is null ? null : System.Text.Encoding.UTF8.GetBytes(text);
        await Assert.That(ParquetFileChecksum.Verify(bytes, token).ToString()).IsEqualTo(expected);
    }
}
