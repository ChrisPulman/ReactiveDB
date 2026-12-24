// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Snapshot written with a reverse case-insensitive text collation.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1 and reverse ordinal ignore-case comparison.
/// PRAGMA page_size=512;
/// CREATE TABLE events(device TEXT COLLATE reverse PRIMARY KEY, tag TEXT, tick INTEGER, UNIQUE(tag COLLATE reverse, tick DESC)) WITHOUT ROWID;
/// CREATE INDEX by_label ON events(lower(tag) COLLATE reverse DESC,tick);
/// INSERT INTO events VALUES('a','Room',1),('B','ROOM',2),('C','Desk',3),('d',NULL,4);
/// </remarks>
internal static class SqliteCollationFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8HAB6FcbNTRZ/MRfVa8Q7q++n2kpfSFbVZhK1CIkwVikEY0DYShIn7Hs+gsDkshVUkQaiQfm9PJlE0vhoqB05H+zQb4AineN4F"
            + "HNC5QB/lVQAcchhhQNAwvfwRM4pjEa/n9QO9mcNDYgsAPmAAAICHdwrxl/JZ/9AfTo1WelMDqicedUY9PTsNJ+u+ujnxNdTFIxHm"
            + "Hpum6J8jSz+AZO5+LMtnO0scsjgOL0x6si++kO14z+S/UNTp9fSaNUU+Om/SWSbc01UVE+bbJ/u8VcepeOHNlShUBo92DsnuIif8"
            + "TGD8kx1mizZK+NBc+UIpH02rXWa2qtcs7Gx6olFMj+0WK9S64+Tc9Lp4fm3NrzkQA6SAqUH7FZTTVz/YcWgVullqVUuHLVc1blX3"
            + "lyWNs8RNzlso9roBln0L5SCJKrvRBKu0g5WDxD4xtLJarDhG889jgyg3dqoEQO8=";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
