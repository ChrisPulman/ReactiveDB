// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB;

/// <summary>SHA-256 hashing of text and binary values.</summary>
internal static class SqlSha256
{
    /// <summary>Rejects malformed UTF-16 text.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Hashes UTF-8 text or raw binary data.</summary>
    /// <param name="value">Text or binary operand.</param>
    /// <returns>Lowercase hexadecimal digest.</returns>
    internal static string Hash(object value)
    {
        var bytes = value is string text ? (ReadOnlySpan<byte>)Utf8.GetBytes(text) : SqlBlob.Bytes(value);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
