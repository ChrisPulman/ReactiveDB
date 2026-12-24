// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Snapshot with a custom calibration function used by a virtual field and an index.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1 and deterministic nullable integer multiplication.
/// PRAGMA page_size=512;
/// CREATE TABLE readings(id INTEGER PRIMARY KEY, raw INTEGER, adjusted INTEGER AS (calibrate(raw,2)) VIRTUAL, label TEXT AS (upper('ok')) VIRTUAL);
/// CREATE INDEX ix_adjusted ON readings(calibrate(raw,2) DESC);
/// INSERT INTO readings(id,raw) VALUES(1,5),(2,7),(3,NULL);
/// </remarks>
internal static class SqliteFunctionFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8FAJ4FduNVjVgWkbBg7+O5m3fw3/+l9/2ZLVWXPi114IDmBCMQ4ARQWl3ctu35oa+hCULSJJpIpg2vwAYcZhKYprbhETB1Ux/f"
            + "5cUfeLY2aJvmEI4i/YsDtQwDk+xmfL3kYVrS3lxT7vJovfoHerAhJDbMAEZCYQLgIIof3VibBAg8YAsHmu+Jro86imzW1q9uh+25"
            + "4bkMTwGkMAVb8+gUc5qwI28O31+7iS8rR/ua1gCU6532m3Ux6mRkXJwQtknhKRqbSrxoHT4SqOjMOQuDymThGwYobqK4nzslszUs"
            + "UR+tF4L6KhU6iuZFOeyKo1yTgOkMv4f5aipgEvBgKHNJkJQ1AC7f5vN/IYgPZYlJbXD2ixI=";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
