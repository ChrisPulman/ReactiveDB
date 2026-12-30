// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that every text operation of a query follows an explicit locale collation.</summary>
public sealed class LocaleCollationQueryTests
{
    /// <summary>Rows that mix accents, case and a null.</summary>
    private const string Words = "(VALUES (1,'ö'),(2,'z'),(3,'o'),(4,'Ö'),(5,NULL),(6,'å'),(7,'O'),(8,'a')) w(id, v)";

    /// <summary>Checks a query whose single column holds the expected values in order.</summary>
    /// <param name="sql">Query; <c>$w</c> is replaced by the shared rows.</param>
    /// <param name="expected">Values separated by commas.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT v FROM $w WHERE v IS NOT NULL ORDER BY v COLLATE sv", "a,o,O,z,å,ö,Ö")]
    [Arguments("SELECT v FROM $w WHERE v IS NOT NULL ORDER BY v COLLATE de_DE", "a,å,o,O,ö,Ö,z")]
    [Arguments("SELECT v FROM $w WHERE v IS NOT NULL ORDER BY v COLLATE sv DESC LIMIT 2", "Ö,ö")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de.primary = 'O' ORDER BY id", "1,3,4,7")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE sv.primary = 'O' ORDER BY id", "3,7")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de.primary IN ('O', 'Z') ORDER BY id", "1,2,3,4,7")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de.primary NOT IN ('O', 'Z') ORDER BY id", "6,8")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de BETWEEN 'o' AND 'z' ORDER BY id", "1,2,3,4,7")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE sv BETWEEN 'o' AND 'z' ORDER BY id", "2,3,7")]
    [Arguments("SELECT count(*) FROM (SELECT DISTINCT v COLLATE de.primary AS k FROM $w) d", "4")]
    [Arguments("SELECT count(DISTINCT v COLLATE de.primary) FROM $w", "3")]
    [Arguments("SELECT count(*) AS n FROM $w GROUP BY v COLLATE de.primary ORDER BY n", "1,1,2,4")]
    [Arguments("SELECT b.id FROM $w JOIN (VALUES (10,'O'),(11,'A')) b(id, v) ON w.v COLLATE de.primary = b.v ORDER BY b.id", "10,10,10,10,11,11")]
    [Arguments("SELECT count(*) FROM (SELECT v COLLATE de.primary AS k FROM $w UNION SELECT 'Z') u", "4")]
    [Arguments("SELECT count(*) FROM (SELECT v COLLATE de.primary AS k FROM $w INTERSECT SELECT 'O') u", "1")]
    [Arguments("SELECT count(*) FROM (SELECT v COLLATE de.primary AS k FROM $w EXCEPT SELECT 'O') u", "3")]
    [Arguments("SELECT rank() OVER (ORDER BY v COLLATE de.primary) AS r FROM $w ORDER BY r", "1,1,3,3,3,3,7,8")]
    [Arguments("SELECT count(*) OVER (PARTITION BY v COLLATE de.primary) AS n FROM $w ORDER BY id", "4,1,4,4,1,2,4,2")]
    [Arguments("SELECT min(v COLLATE sv) OVER () AS m FROM $w WHERE id > 5 ORDER BY id", "a,a,a")]
    [Arguments("SELECT max(v COLLATE sv) FROM $w", "Ö")]
    [Arguments("SELECT max(v COLLATE de) FROM $w", "z")]
    [Arguments("SELECT min(v COLLATE sv) FROM $w", "a")]
    [Arguments("SELECT max(k) FROM (SELECT v COLLATE de AS k FROM $w) d", "z")]
    [Arguments("SELECT max(v) FROM $w", "ö")]
    [Arguments("SELECT arg_max(id, v COLLATE sv) FROM $w", "4")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de.primary IN (SELECT 'O') ORDER BY id", "1,3,4,7")]
    [Arguments("SELECT id FROM $w WHERE v IN (SELECT 'O' COLLATE de.primary) ORDER BY id", "1,3,4,7")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de.nocase IN (SELECT 'O') ORDER BY id", "3,7")]
    [Arguments("SELECT id FROM $w WHERE v > ALL (SELECT 'z' COLLATE sv) ORDER BY id", "1,4,6")]
    [Arguments("SELECT id FROM $w WHERE v > ALL (SELECT 'z' COLLATE de) ORDER BY id", "")]
    [Arguments("SELECT coalesce(nullif('a' COLLATE de.primary, 'Ä'), 'equal')", "equal")]
    [Arguments("SELECT nullif('a' COLLATE sv, NULL)", "a")]
    [Arguments("SELECT nullif(NULL COLLATE sv, 'a')", "")]
    [Arguments("SELECT CASE 'a' COLLATE de.primary WHEN 'Ä' THEN 'equal' ELSE 'different' END", "equal")]
    [Arguments("SELECT CASE v COLLATE sv WHEN NULL THEN 'null' WHEN 'ö' THEN 'equal' ELSE 'other' END FROM $w WHERE id IN (1, 5) ORDER BY id", "equal,other")]
    [Arguments("SELECT greatest('ö' COLLATE de, 'z')", "z")]
    [Arguments("SELECT greatest('ö' COLLATE sv, 'z')", "ö")]
    [Arguments("SELECT least(2, 1)", "1")]
    [Arguments("SELECT v FROM $w WHERE v IS NOT NULL ORDER BY icu_sort_key(v, 'sv')", "a,o,O,z,å,ö,Ö")]
    public async Task Operations(string sql, string expected)
    {
        var rows = await new Database().Current.QuerySql(sql.Replace("$w", Words, StringComparison.Ordinal), CancellationToken.None).ToArrayAsync();
        var values = Array.ConvertAll(rows, static row => Convert.ToString(new List<object?>(row.Values)[0], System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(string.Join(',', values)).IsEqualTo(expected);
    }

    /// <summary>Rejects unknown names, conflicts and comparisons whose order is not known in time.</summary>
    /// <param name="sql">Rejected query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT 'a' COLLATE xx = 'a'")]
    [Arguments("SELECT 'a' COLLATE sv = 'a' COLLATE de")]
    [Arguments("SELECT v FROM $w ORDER BY v COLLATE fr_CA")]
    [Arguments("SELECT icu_sort_key('a', 'xx_XX')")]
    [Arguments("SELECT nullif('a' COLLATE sv, 'a' COLLATE de)")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE de IN (SELECT 'z' COLLATE sv)")]
    [Arguments("SELECT id FROM $w WHERE v COLLATE sv > ALL (SELECT 'z')")]
    public async Task Rejected(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql.Replace("$w", Words, StringComparison.Ordinal), CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Indexes one key set for each collation that probes it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SharedMembership()
    {
        using var set = new SqlMembership(true);
        set.Add("O");
        await Assert.That(set.Contains("ö")).IsFalse();
        await Assert.That(set.Contains("ö", SqlCollation.Parse("nocase.noaccent"))).IsTrue();
        await Assert.That(set.Contains("ö", SqlCollation.Parse("de.primary"))).IsTrue();
        await Assert.That(set.Contains("Ö", SqlCollation.Parse("de.primary"))).IsTrue();
        await Assert.That(set.Contains("ö", SqlCollation.Parse("sv.primary"))).IsFalse();
        await Assert.That(() => set.Contains(1, SqlCollation.Parse("sv.primary"))).Throws<FormatException>().WithMessage("COLLATE requires text operands.");
    }

    /// <summary>Activates the locale capability any number of times without adding functions or being required.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IcuExtension()
    {
        const string query = "SELECT installed, loaded FROM information_schema.extensions WHERE extension_name = 'icu'";
        var database = new Database();
        var before = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That((bool)before["loaded"]!).IsFalse();
        foreach (var command in new[] { "INSTALL icu", "LOAD icu", "LOAD icu", "INSTALL icu" })
        {
            await Assert.That(await database.ExecuteSqlAsync(command, CancellationToken.None)).IsEqualTo(0L);
        }

        var after = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That((bool)after["installed"]!).IsTrue();
        await Assert.That((bool)after["loaded"]!).IsTrue();
        var row = await database.Current.QuerySql("SELECT 'a' COLLATE nocase = 'A' COLLATE nocase AS e", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["e"]!).IsTrue();
        await Assert.That(async () => await database.Current.QuerySql("SELECT ST_X(ST_Point(1,2))", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
