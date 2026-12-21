// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Provides a SQLite-generated database containing virtual and stored generated columns.</summary>
/// <remarks>Generated with Microsoft.Data.Sqlite 10.0.16 using 512-byte pages.
/// Recipe: CREATE TABLE readings(id INTEGER PRIMARY KEY, raw INTEGER, doubled INTEGER AS (raw*2),
/// tag TEXT, stamp TEXT GENERATED ALWAYS AS (upper(tag)||':'||id) STORED, total INTEGER AS (doubled+id));
/// INSERT INTO readings(id,raw,tag) VALUES(1,10,'ab'),(2,NULL,'xy');
/// CREATE TABLE events(value INTEGER, twice INTEGER AS (value*2), sensor TEXT, tick INTEGER,
/// total INTEGER AS (twice+tick) STORED, PRIMARY KEY(sensor,tick)) WITHOUT ROWID;
/// INSERT INTO events(value,sensor,tick) VALUES(3,'a',1),(4,'b',2);
/// Verified SELECT * outputs: readings (1,10,20,ab,AB:1,21), (2,NULL,NULL,xy,XY:2,NULL);
/// events (3,6,a,1,7), (4,8,b,2,10). Each call returns an independent image.</remarks>
internal static class SqliteGeneratedFixtures
{
    /// <summary>Returns the small generated-column fixture.</summary>
    /// <returns>A fresh SQLite database image with 512-byte pages.</returns>
    internal static byte[] Small()
    {
        const string encoded =
            "G/8HAJ4HdoOzcNJw0AqczzsL/oFzvb8MWtt2YXxAO8BrDSA+rBhc15DK2klt6ZiICL3RBAcVmbJgC3bimvpR4g+CkeHpuaDNh1BJ"
            + "A7Td20Bmbs01EuwRoXYpiNxeQqzKRRps7u8P9MYAAYVJCAAroGwzdEdxnrOQHwAM+ZYSOYYjR46tLLpOZ4PIjLh6y8vI7cKUgzXZ"
            + "Owm7Gf8NWNbXriPfa0Wy6l5JFlduLKALKycsyOf1+RFuuuWT7fHronU475wLPGm/FVNPUZNMYGOL+/8ZOs1Em5HzLKvkrhhb6oTp"
            + "WBCQ+7gYgKELeuksebkVGjYg7/BpWqpHqgBgJxh7y6ZaMAeAK//XeVJY+cS3U0lLRODZqS+NWA4g6P6rpwsUgRKmQVaVTtGGh85t"
            + "YvKk6yXWSi2QJGXIlyMFojZqYZxzuiZ+g8V2a4mPakwUkBw9LnGzzDYoiSCV8/mtnsWln8W1AQ==";
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var brotli = new BrotliStream(source, CompressionMode.Decompress);
        using var output = new MemoryStream();
        brotli.CopyTo(output);
        return output.ToArray();
    }
}
