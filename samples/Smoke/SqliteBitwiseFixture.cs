// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite telemetry with a computed channel index and virtual masks.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1.
/// PRAGMA page_size=512;
/// CREATE TABLE devices(id INTEGER PRIMARY KEY, flags INTEGER, distance INTEGER, channel AS ((flags >> distance) &amp; 0xF) VIRTUAL, inverted AS (~flags) VIRTUAL);
/// CREATE INDEX by_channel ON devices((flags >> distance) &amp; 0xF, id);
/// INSERT INTO devices VALUES(1,42,1),(2,-1,64),(3,1,-2),(4,NULL,1);
/// </remarks>
internal static class SqliteBitwiseFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8FII6TpQYG5QssGsvM3T6wBC6yZ1ZVBBpJKAvkWldOm0rmwZu64zzxgd/+1T7YJwhlHKAmIIG3O1einWqxoc0nNWJZWpjeO3Af"
            + "SNuDQ6K/UgE8gEIaDjAIxYfnae8E4HhCYzwB6xUXSlfldZtSX7t+uqIlYVjH35swu1vNC0dbmZt9+slWo1W7/Upv77rLw6ZKfaXz"
            + "ZLS1srfZdEuhdD6vuyE1CzlBua4H5oGxajPd23w6oNIX52JqZBlZV7JWbvJShXJ8NweWKgNzm75SnzgAn3GQmAy+Ugy6pgRgekCf"
            + "etcb/TZmYP81QiTgjYj+gs6Q/vsDMhRpjgKme3SvN33pYwZYQZuPZiETFXsfh5RzAQtRJAA=";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
