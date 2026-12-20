// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Verifies SQLite index interior records whose text payload uses overflow pages.</summary>
public sealed class SqliteIndexWideTests
{
    /// <summary>SQLite 3 fixture generated with Microsoft.Data.Sqlite 10.0.16, 512-byte pages,
    /// and CREATE TABLE wide (payload TEXT, id INTEGER PRIMARY KEY) WITHOUT ROWID.
    /// Forty rows contain their integer identity and 700 repeated characters.</summary>
    private const string Fixture = "H4sIAAAAAAACCu3dy05TURQG4HNKKxREBK0IKj0CIvV+v4sUqFAtIPV4i6NqCxRbiljEOnPgiBfQiRMTxr6EYwe+iU/g2q4BXmL2ZrCTnaz/iydR8wMr6aqYsLP/+3O5cr0UzNdWq4V6cN6LeL7vjQaB53kpeh56W3x6on/9WSflnfr4pV2F/c8e/YLte+o3dycS/rueeuFZpbReLv56IuP5TDrMBGF6LJcJ1N8EwyuFRqVWKAZh5nF4IigXg+xMmJnM5IN7+ex0Ov8kuJt5kgoeZcOp2QdhkJ99lJ2I0Bdo8qvq60z53/xP9Nsf3lfvg/fCG9GP9j4d9Tdi8SUtyiY43FLWovAeDjcvalG4k8M7FrQo3MHh2LwWhds5HC1pUbiNw03F/6LQWQ71GX3GMXp6+QP2rmlR+CQ9Pdt6UdR7ugBiqXex8wOCTTuegVhqAZwfEGxqeQ5iqQVwf0KwqLUIYqkFcH9CsGhnCcRSC+D+hGDRrnkQSy2A+xOCRbsXQCy1AO5PCBZ1LYJYagHcnxAs2lsGsdQCuD8hWLRvCcRSC+D+hGDR/hcglloA9ycEaz/8pydOh7397/6m3/BzfhLnv62d//7tR9pxDkeMzr80vx+NxjdiZqflYhRu2YiZHa1tav21AyP0+m+97rwH/qbp69+xokXZAQ7vqmlR+DCH25e1KJzk8M6qFoUPcbitokXhAxzueqVF4RSHO1e1KHyUw7tfalH4CIf31LUofJzDrUb/snbTc7ACYql3sfsTgkV9VRBLLYD7E4JFwTKIpRbA/QnBov4aiKUWwP0JwaLBFRBLLYD7E4JFQy9BLLUA7k8IFg2vglhqAdyfECw69grEUgvg/oRg0Yk6iKUWwP0JwaJTayCWWgD3JwSLzrwGsdQCuD8hWDv/Twe/4+r89+Y/57+Tpue/e42Oml/jcM9bLQpf4fD+hhaFL3G4+40WhS9weN+6FoXPcfiQ0ZH+UQ4fNDrSP8LhA0ZH+m9wOGH0ZjlNz8ntXBh/fh3EUu9i9ycEiy6+AbHUArg/IVh0uQFiqQVwf0Kw6OpbEEstgPsTgkXX0YKG/jcUwIl1Ey1o6H9DAZxYt9CChv439L+JlUYLGvrf0P8m1jha0ND/hv43sTJoQUP/G/rfxJpECxr639D/JvX8d4PPf/9x87u6Dd7ko/lc8hGjS3znODxodC/1LIcHjG6Wn+Zwv9HN8nc5fNjoZvkshwOjLb3N4aTRt7QJPqXdZ/T/3zH+zEeNLkt8wOEho5tV79NzBy146P9D/59YObTgof8P/X9izaAFD/1/6P8T6x5a8ND/h/4/sfJowUL/F/q/xArRgoX+L/R/ifUQLVjo/0L/l0w/AdncH6UArAAA";

    /// <summary>SQLite index interior page kind.</summary>
    private const byte InteriorKind = 2;

    /// <summary>Number of physical columns.</summary>
    private const int ColumnCount = 2;

    /// <summary>Number of alphabet characters used by the fixture.</summary>
    private const int AlphabetLength = 26;

    /// <summary>Number of characters in each payload.</summary>
    private const int PayloadLength = 700;

    /// <summary>Number of fixture records.</summary>
    private const int RowCount = 40;

    /// <summary>Reads promoted index records and leaf records in physical primary-key order.</summary>
    /// <returns>Completion of the verification.</returns>
    [Test]
    public async Task InteriorOverflowRecordsPreserveKeyFirstValues()
    {
        await using var compressed = new MemoryStream(Convert.FromBase64String(Fixture));
        await using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        await using var stream = new MemoryStream();
        await gzip.CopyToAsync(stream);
        var bytes = stream.ToArray();
        await Assert.That(bytes[512]).IsEqualTo(InteriorKind);
        stream.Position = 0;
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var count = 0;
        await foreach (var row in snapshot.ReadWithoutRowIdAsync("wide", CancellationToken.None))
        {
            await Assert.That(row.Count).IsEqualTo(ColumnCount);
            await Assert.That(row[0]).IsEqualTo((object)(long)count);
            await Assert.That(row[1]).IsEqualTo((object)new string((char)('a' + (count % AlphabetLength)), PayloadLength));
            count++;
        }

        await Assert.That(count).IsEqualTo(RowCount);
    }
}
