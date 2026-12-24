// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks collation handling when resolving automatic constraint indexes.</summary>
public sealed class SqliteAutoCollationsTests
{
    /// <summary>SQLite NOCASE token.</summary>
    private const string CaseInsensitive = "NOCASE";

    /// <summary>First automatic-index slot.</summary>
    private const int First = 1;

    /// <summary>Second automatic-index slot.</summary>
    private const int Second = 2;

    /// <summary>Third automatic-index slot.</summary>
    private const int Third = 3;

    /// <summary>Fourth automatic-index slot.</summary>
    private const int Fourth = 4;

    /// <summary>Fixture root page.</summary>
    private const uint RootPage = 3;

    /// <summary>Separate custom names occupy separate positions even when Unicode case folding would merge them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparateCustomNames()
    {
        const string ddl = "CREATE TABLE items(a TEXT,b TEXT,UNIQUE(a COLLATE α),UNIQUE(a COLLATE Α),UNIQUE(b COLLATE NOCASE))";
        await Assert.That(static () => new SqliteSeekBounds(SqliteAutoIndex.Resolve(Entry(First), ddl), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
        await Assert.That(static () => new SqliteSeekBounds(SqliteAutoIndex.Resolve(Entry(Second), ddl), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
        var third = SqliteAutoIndex.Resolve(Entry(Third), ddl);
        await Assert.That(third[0]).IsEqualTo((CaseInsensitive, false));
    }

    /// <summary>Identifier equality and hashing apply the same ASCII case rules.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IdentifierMatching()
    {
        var names = SqliteNameComparer.Instance;
        await Assert.That(names.Equals(null, null)).IsTrue();
        await Assert.That(names.Equals(null, "id")).IsFalse();
        await Assert.That(names.Equals("id", null)).IsFalse();
        await Assert.That(names.Equals("id", "ids")).IsFalse();
        await Assert.That(names.Equals("α", "Α")).IsFalse();
        await Assert.That(names.Equals("aZ_α", "Az_α")).IsTrue();
        await Assert.That(names.GetHashCode("aZ_α")).IsEqualTo(names.GetHashCode("Az_α"));
        await Assert.That(() => names.GetHashCode(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>An unsupported earlier collation occupies its slot without hiding later supported indexes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedEarlierCollationStillCounts()
    {
        const string ddl = "CREATE TABLE items(a TEXT COLLATE custom UNIQUE, b TEXT COLLATE nOcAsE UNIQUE, c TEXT COLLATE rTrim UNIQUE)";
        await Assert.That(static () => new SqliteSeekBounds(SqliteAutoIndex.Resolve(Entry(First), ddl), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
        var second = SqliteAutoIndex.Resolve(Entry(Second), ddl);
        var third = SqliteAutoIndex.Resolve(Entry(Third), ddl);
        await Assert.That(second.Length).IsEqualTo(1);
        await Assert.That(second[0]).IsEqualTo((CaseInsensitive, false));
        await Assert.That(third.Length).IsEqualTo(1);
        await Assert.That(third[0]).IsEqualTo(("RTRIM", false));
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(Fourth), ddl)).Throws<NotSupportedException>();
    }

    /// <summary>Explicit supported collations override unsupported or different column declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitCollationsOverrideColumns()
    {
        const string ddl = "CREATE TABLE items(a TEXT COLLATE custom, b TEXT COLLATE rtrim, "
            + "UNIQUE(a COLLATE binary DESC, b COLLATE nocase ASC), UNIQUE(a DESC))";
        var first = SqliteAutoIndex.Resolve(Entry(First), ddl);
        await Assert.That(first.Length).IsEqualTo(Second);
        await Assert.That(first[0]).IsEqualTo(("BINARY", true));
        await Assert.That(first[1]).IsEqualTo((CaseInsensitive, false));
        await Assert.That(static () => new SqliteSeekBounds(SqliteAutoIndex.Resolve(Entry(Second), ddl), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
    }

    /// <summary>Deduplicates unsupported keys by collation even when sort directions differ.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedDuplicateStillUsesOneSlot()
    {
        const string ddl = "CREATE TABLE items(a TEXT, UNIQUE(a COLLATE custom), UNIQUE(a COLLATE CUSTOM DESC), UNIQUE(a COLLATE RTRIM))";
        await Assert.That(static () => new SqliteSeekBounds(SqliteAutoIndex.Resolve(Entry(First), ddl), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
        var second = SqliteAutoIndex.Resolve(Entry(Second), ddl);
        await Assert.That(second.Length).IsEqualTo(1);
        await Assert.That(second[0]).IsEqualTo(("RTRIM", false));
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(Third), ddl)).Throws<NotSupportedException>();
    }

    /// <summary>Creates an automatic-index schema entry for the requested slot.</summary>
    /// <param name="slot">One-based index slot.</param>
    /// <returns>Schema entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SqliteSchemaEntry Entry(int slot) =>
        new("index", string.Create(CultureInfo.InvariantCulture, $"sqlite_autoindex_items_{slot}"), "items", RootPage, null);
}
