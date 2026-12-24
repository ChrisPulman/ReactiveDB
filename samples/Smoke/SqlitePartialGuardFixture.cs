// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite telemetry keys with null-filtered unique and lookup indexes.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1.
/// PRAGMA page_size=512;
/// CREATE TABLE readings(id INTEGER PRIMARY KEY, device TEXT, tick INTEGER, archived INTEGER);
/// CREATE UNIQUE INDEX current_device ON readings(device) WHERE archived IS NULL;
/// CREATE INDEX past_tick ON readings(tick) WHERE archived IS NOT NULL;
/// INSERT INTO readings VALUES (1,'a',42,NULL),(2,'a',42,9),(3,'b',41,NULL),(4,'a',42,7);
/// </remarks>
internal static class SqlitePartialGuardFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8HAI6TpQYGacvANb1LUmT14EokDACrATsgXTXn62T17BxQVTIP3uT6HpjsdC/QowIpOt9Dya5zKAFjgJleEj8CoSkX7fJfbsvn"
            + "08HN4/sD3ZQhQKJimgBUYLAk00qiPUqFnB4AEnvwlRHsEaon0hYzNO5CtkBO0o+eMMkO4YMiQRgTpamoZOZ4ZKrpCaGRJGBTsl7p"
            + "3OzOzdF4QYBr9VbYYkmNuziMZGDzyEvyQZbEEkkYliAb1Ou4ori1IlT+hYRmVN0kb5TnpsDDFG4qx0Y3538frMzma95vbjNmRp97"
            + "D91XVnUyVZb+GEx6ACgewG++840HDJt2ZYGPPEnZbHJV4DRpF2LBYSOIn4NOAIKf4D8/3d8ruhZZ9k+lkj7HiROA4Af4N3lHe0ym"
            + "VNEF";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
