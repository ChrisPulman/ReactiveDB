// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Grouped SQLite arithmetic and direct columns with different collation inheritance.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1.
/// PRAGMA page_size=512;
/// CREATE TABLE devices(device TEXT COLLATE NOCASE, tick INTEGER, PRIMARY KEY(device,tick DESC)) WITHOUT ROWID;
/// CREATE INDEX by_tick ON devices(((tick+1)*2) DESC,((device)));
/// CREATE INDEX by_device ON devices(((device COLLATE BINARY)),(NULL),(.25));
/// INSERT INTO devices VALUES('Zone',1),('ZONE',3),('pump',2);
/// </remarks>
internal static class SqliteGroupedFixture
{
    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8HAI6TpQYGacv/b+133858sWgWzfP3pJJEBIlbA1YahEYSbxzSoJLZokv1S1N9tWuz39I7P6U2DHXFOAclgBGMgnpNxREfnNYq"
            + "+fnp+oHeRCCACAmHAwAnNi4x9iIhfsQc/tYAYLgBXZIVNyCbEybT280k2idHZ3DdnYCYTxn+GITlo9IMmug6SsUPOZkB1UfpUj7f"
            + "fJgS48lqx+XyOq+AmRc2/OFYlf22INObzSTK+iUWZUg/Q/0zXlQd94Rc7rDL8RINqc+hK9MRUeeT4XxBe4AtyEc2ghpoXzzETRr0"
            + "UrH05rdE3/AnAtK1PXdz2U6bibchMSA1l+t5thaqpbLljBIAoxfk/pH0S/+Q63Kmpd15vRNKxFVIe0wWKzZHVMuA9hx+FvwY6Q8T"
            + "Sk5aks5/WZrIQ6TAlYIH7aHxRO+F3zKkelrI1uxR/BGAnNOoJxxBzvZEB7neE0Q5";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
