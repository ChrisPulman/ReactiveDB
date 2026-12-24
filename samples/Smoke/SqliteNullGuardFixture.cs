// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite telemetry keys with null-filtered unique and lookup indexes.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1.
/// PRAGMA page_size=512;
/// CREATE TABLE samples(id INTEGER PRIMARY KEY, device TEXT, tick INTEGER);
/// CREATE UNIQUE INDEX by_sample ON samples(device, tick) WHERE (device IS NOT NULL AND tick NOTNULL);
/// CREATE INDEX by_tick ON samples(tick) WHERE tick NOT NULL;
/// INSERT INTO samples VALUES(1,'one',2),(2,'one',NULL),(3,'one',NULL),(4,NULL,2),(5,NULL,2);
/// </remarks>
internal static class SqliteNullGuardFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8HAI7SHDSZq0qOHDzf37dz7n2vhbcVLOBAm0+QUZbxpzjL0iZq//t1rRj6qz9vSACTcEpOOzd0Tf4oezCuoGqsWET5FBLUTgA2"
            + "TC964hurJg2OZ/mBfigEyg4AKADjUeInxf3VCtvjWQaSFk8uaAFLDclMFgvP2+OPv+6V4//eGtUowmzDafLLI4ijwd3MIBW1xiYL"
            + "/SgumsF18yTYyWbhf79nbiveYiTfusniITi1Z7ncHfcOxi9IwM0PmYIaGSfBEBeNOIQW6uLZ8YKnGMEW61g8nHXM4xFUKOBz6Jtt"
            + "9lJMCZC5cxFWfY1kDKoXfHn35nUS9AXdWgsYKZaS3RwfcHgsLMEpDoecJQRA30Sg79FfCDa9MpB/B+j04f59JsEmHKqpURVZit4P";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
