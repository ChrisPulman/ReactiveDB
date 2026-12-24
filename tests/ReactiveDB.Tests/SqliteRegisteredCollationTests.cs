// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks snapshot-local comparison registration and binding for custom SQLite keys.</summary>
public sealed class SqliteRegisteredCollationTests
{
    /// <summary>Custom collation declared by the writer.</summary>
    private const string Reverse = "reverse";

    /// <summary>Primary table.</summary>
    private const string Events = "events";

    /// <summary>Computed secondary key.</summary>
    private const string Label = "by_label";

    /// <summary>Original device field.</summary>
    private const string Device = "device";

    /// <summary>Second logical device.</summary>
    private const string Second = "B";

    /// <summary>Number of matching tags.</summary>
    private const int Matches = 2;

    /// <summary>Higher blob key.</summary>
    private static readonly byte[] HighBlob = [1];

    /// <summary>Lower blob key.</summary>
    private static readonly byte[] LowBlob = [0];

    /// <summary>Validates input, ASCII name folding and independent non-ASCII registrations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Registration()
    {
        await using var stream = new MemoryStream(SqliteCollationFixture.Data());
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await using (snapshot)
        {
            await Assert.That(() => snapshot.RegisterCollation(" ", Compare)).Throws<ArgumentException>();
            await Assert.That(() => snapshot.RegisterCollation(Reverse, null!)).Throws<ArgumentNullException>();
            snapshot.RegisterCollation("α", Compare);
            snapshot.RegisterCollation("Α", Compare);
            snapshot.RegisterCollation("ReVeRsE", Compare);
            await Assert.That(() => snapshot.RegisterCollation(Reverse, Compare)).Throws<ArgumentException>();
        }

        await Assert.That(() => snapshot.RegisterCollation(Reverse, Compare)).Throws<ObjectDisposedException>();
    }

    /// <summary>Unbounded scans require a bound order and a fresh cursor sees a late registration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnregisteredReplay()
    {
        await using var stream = new MemoryStream(SqliteCollationFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = snapshot.ReadNamedIndexRangeAsync(Label, [], [], CancellationToken.None);
        await Assert.That(async () => await rows.FirstAsync()).Throws<NotSupportedException>();
        snapshot.RegisterCollation(Reverse, Compare);
        var ordered = await rows.ToArrayAsync();
        const int total = 4;
        await Assert.That(ordered.Length).IsEqualTo(total);
        await Assert.That(ordered[0][Device]).IsEqualTo("C");
        await Assert.That(ordered[1][Device]).IsEqualTo("a");
        await Assert.That(ordered[Matches][Device]).IsEqualTo(Second);
        await Assert.That(ordered[^1][Device]).IsEqualTo("d");
    }

    /// <summary>Tests both directions, inclusive endpoints and the automatic constraint suffix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PrimaryAndSecondary()
    {
        const string constraint = "sqlite_autoindex_events_2";
        await using var stream = new MemoryStream(SqliteCollationFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        snapshot.RegisterCollation(Reverse, Compare);
        var primary = await snapshot.ReadNamedWithoutRowIdRangeAsync(Events, ["c"], ["b"], CancellationToken.None).ToArrayAsync();
        await Assert.That(primary.Length).IsEqualTo(Matches);
        await Assert.That(primary[1][Device]).IsEqualTo(Second);
        var rows = await snapshot.SeekNamedIndexAsync(constraint, ["room"], CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Matches);
        await Assert.That(rows[0][Device]).IsEqualTo(Second);
        var range = await snapshot.ReadIndexRangeAsync(Label, ["desk"], ["Room"], CancellationToken.None).ToArrayAsync();
        const int nonNull = 3;
        await Assert.That(range.Length).IsEqualTo(nonNull);
        await Assert.That(async () => await snapshot.ReadIndexRangeAsync(Label, ["Room"], ["desk"], CancellationToken.None)
            .FirstAsync()).Throws<ArgumentException>();
    }

    /// <summary>Custom comparisons apply only to text and retain SQLite's other storage ranks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageClasses()
    {
        var comparisons = new Dictionary<string, Comparison<string>> { [Reverse] = static (_, _) => throw new InvalidOperationException() };
        var bounds = new SqliteSeekBounds([(Reverse, false), ("BINARY", false), (Reverse, true)], System.Text.Encoding.UTF8, [], [], comparisons);
        const int last = 2;
        await Assert.That(() => bounds.CompareField("y", "z", last)).Throws<InvalidOperationException>();
        await Assert.That(bounds.CompareField(null, "abc", 0)).IsLessThan(0);
        await Assert.That(bounds.CompareField(1L, 0L, 0)).IsGreaterThan(0);
        await Assert.That(bounds.CompareField(HighBlob, LowBlob, 0)).IsGreaterThan(0);
        await Assert.That(bounds.CompareField("abc", "xyz", 1)).IsLessThan(0);
        await Assert.That(() => bounds.CompareField("a", "b", 0)).Throws<InvalidOperationException>();
    }

    /// <summary>A built-in override affects only later cursors of the same snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CursorIsolation()
    {
        const string index = "idx_expression";
        const string upper = "two";
        await using var stream = new MemoryStream(SqliteExpressionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = snapshot.ReadIndexRangeAsync(index, [], [upper], CancellationToken.None);
        await using var cursor = rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        snapshot.RegisterCollation("binary", static (_, _) => throw new InvalidOperationException());
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(async () => await rows.FirstAsync()).Throws<InvalidOperationException>();
        await using var other = new MemoryStream(SqliteExpressionFixture.Data());
        await using var independent = await SqliteSnapshot.OpenAsync(other, true, CancellationToken.None);
        var result = await independent.SeekIndexAsync(index, [upper], CancellationToken.None).SingleAsync();
        await Assert.That(result[0]).IsEqualTo(upper);
    }

    /// <summary>Returns extreme comparison results to detect overflow on descending keys.</summary>
    /// <param name="left">Left text.</param>
    /// <param name="right">Right text.</param>
    /// <returns>Reverse order for fixture values.</returns>
    private static int Compare(string left, string right) => string.Compare(right, left, StringComparison.OrdinalIgnoreCase) switch
    {
        < 0 => int.MinValue,
        > 0 => int.MaxValue,
        _ => 0,
    };
}
