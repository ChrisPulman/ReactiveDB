// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ambiguous index names in the SQLite catalog.</summary>
public sealed class SqliteAccessDuplicateIndexTests
{
    /// <summary>Rejects distinct catalog records naming the same index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateIndexNameWithDistinctCatalogRowIdsIsRejected()
    {
        var bytes = SqliteImportCatalogTests.Catalog(("index", "ix", true), ("index", "IX", true));
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadIndexAsync("Ix", CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }
}
