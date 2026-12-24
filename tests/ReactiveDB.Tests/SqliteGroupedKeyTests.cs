// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies grouped key identity and computed components against a SQLite image.</summary>
public sealed class SqliteGroupedKeyTests
{
    /// <summary>Mixed-case source identifier.</summary>
    private const string Zone = "Zone";

    /// <summary>Logical tick.</summary>
    private const string Tick = "tick";

    /// <summary>Arithmetic key index.</summary>
    private const string Arithmetic = "by_tick";

    /// <summary>Index with explicitly overridden text ordering.</summary>
    private const string Explicit = "by_device";

    /// <summary>Grouped direct columns share a locator, while transformed keys never do.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InheritedCollation()
    {
        const long first = 8;
        const long last = 4;
        const int width = 3;
        const long tick = 3;
        await using var stream = new MemoryStream(SqliteGroupedFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var raw = await snapshot.SeekIndexAsync(Arithmetic, [first, Zone], CancellationToken.None).SingleAsync();
        await Assert.That(raw.Count).IsEqualTo(width);
        await Assert.That(raw[^1]).IsEqualTo(tick);
        var rows = await snapshot.ReadNamedIndexRangeAsync(Arithmetic, [first], [last], CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(width);
        await Assert.That(rows[0][Tick]).IsEqualTo(tick);
        await Assert.That(rows[^1][Tick]).IsEqualTo(1L);
    }

    /// <summary>An explicit binary order retains an additional NOCASE copy of the primary field.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OverriddenCollation()
    {
        const int width = 5;
        const int suffixWidth = 2;
        const double fraction = 0.25;
        await using var stream = new MemoryStream(SqliteGroupedFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        object?[] key = [Zone, null, fraction];
        var raw = await snapshot.SeekIndexAsync(Explicit, key, CancellationToken.None).SingleAsync();
        await Assert.That(raw.Count).IsEqualTo(width);
        await Assert.That(raw[^suffixWidth]).IsEqualTo(Zone);
        var row = await snapshot.SeekNamedIndexAsync(Explicit, key, CancellationToken.None).SingleAsync();
        await Assert.That(row[Tick]).IsEqualTo(1L);
        var absent = await snapshot.SeekNamedIndexAsync(Explicit, ["zone"], CancellationToken.None).ToArrayAsync();
        await Assert.That(absent.Length).IsEqualTo(0);
    }
}
