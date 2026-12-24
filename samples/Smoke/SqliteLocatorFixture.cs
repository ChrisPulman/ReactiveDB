// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite reference image with signed rowids and overlapping primary and secondary terms.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1 using the following commands.
/// PRAGMA page_size=512;
/// CREATE TABLE readings(note TEXT, device TEXT, tick INTEGER, doubled AS (tick*2), PRIMARY KEY(device COLLATE NOCASE,tick DESC), UNIQUE(note,tick)) WITHOUT ROWID;
/// INSERT INTO readings VALUES('tag01','D1',31),('tag02','d1',21),('tag03','E2',41);
/// CREATE INDEX ix_none ON readings(note);
/// CREATE INDEX ix_partial ON readings(note,device COLLATE BINARY,tick);
/// CREATE INDEX ix_all ON readings(tick ASC,device COLLATE BINARY,device COLLATE NOCASE,tick DESC);
/// CREATE TABLE ids(id INTEGER PRIMARY KEY, label TEXT UNIQUE, payload TEXT);
/// INSERT INTO ids VALUES(-8,'signed','old'),(33,'abcde','first'),(44,'other','second');
/// </remarks>
internal static class SqliteLocatorFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8TAI7UYi0x7eU/rf3+3Oc22CI++CyJ5pZMBtf2CNESLVukisr/XjzMx9+rmLUsINsilKj8ce8y9qYxRksxKNjXjg3G01osFlSq"
            + "KVuoThw6XvQI7Ya6yoHp3w/0umxoQITc6GgARgAWAAVffw6dGJ/26643ImOtHgDRbwAwMd9SOpWnNbBwhRpDJzkw376DYLiEp3RE"
            + "EQbCaaKCanRNdbQiZ/IG4OJBZGSKQksVAWVNrWy3xiQgoua6dva06pFtiALsLo9XBiDZPh0yOq8hOlm2mqLyNPq7ViqKGpP1Fwtq"
            + "KistClbXnM9BVjlLfFemJaQeBjtBLso5WVr99TW86cJMjYEVKIRQOJ+a+HsVzvYdE8S87W6Otqv5w7QAABi0FgBa2gW901XzRbjg"
            + "tuncxIpUPt3Zl5UtoJbCL1LVhSLqp1LsAylG7ibHi9RMo/ql+LsUUYWZyk104eOZRpXC7xeFM8n5O/EXOmF+8aUVp565sU8XTIti"
            + "uPnpFjNM6TZupx+FHBvUN9EWNtAB8Ba7dUYWo1DQf/sM78BbW4t6VLN5vizthpJJfll1Xn3jN5zfBjSaAIB/kPigG+bX4WLUqie3"
            + "m3iRunRzfjCqEPkkjfulyP+x/XZi0GEZtE5RWMYLiukWg5F5vRSMAmNiQE6NF80QZASzyQMSY2togk/IYJFIro7D5Hjnwh1skLgq"
            + "nmA0sBwvWBoDcqpdMLwWiCwu6o0sVKFgRfSS7RweLsyNRH69AxDb84pdoq+9kP/2o0+XPQ7gb8dvaZf5RZd2OdN0YKGPG5FHl7gc"
            + "MTow1tnVLXse6InY/y/aP3QI9T4MlR4blscA/qn9nvGLSJ8ppCWzlhE5EVke7BPtGIs2lPYC5w8=";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
