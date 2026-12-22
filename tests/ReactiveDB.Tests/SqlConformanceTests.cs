// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Executes every documented semantic and error witness in the SQL inventory.</summary>
public sealed class SqlConformanceTests
{
    /// <summary>Loads the inventory rather than maintaining a second list of test identifiers.</summary>
    /// <returns>Documented cases.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing or contains no entries.</exception>
    /// <exception cref="FormatException">An entry is incomplete or duplicated.</exception>
    public static IEnumerable<(string Id, string Sql, string Expected, string BadSql, string Error)> Witnesses()
    {
        using var stream = typeof(SqlConformanceTests).Assembly.GetManifestResourceStream("SqlConformance.md")
            ?? throw new InvalidOperationException("The SQL conformance inventory is missing.");
        using var reader = new StreamReader(stream);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith("| SQL-", StringComparison.Ordinal))
            {
                continue;
            }

            var fields = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            if (fields is not [var id, { Length: > 0 }, var sql, var expected, var badSql, var error]
                || !ids.Add(id) || !HasWitnesses(sql, expected, badSql, error))
            {
                throw new FormatException($"Incomplete or duplicate SQL conformance entry: {line}");
            }

            yield return (id, sql[1..^1], expected[1..^1], badSql[1..^1], error[1..^1]);
        }

        if (ids.Count == 0)
        {
            throw new InvalidOperationException("No SQL conformance entries were discovered.");
        }
    }

    /// <summary>Checks each semantic projection and verifies that the negative witness fails.</summary>
    /// <param name="id">Stable inventory identifier.</param>
    /// <param name="sql">Semantic SQL.</param>
    /// <param name="expected">Expected ordered values.</param>
    /// <param name="badSql">Negative SQL.</param>
    /// <param name="error">Expected diagnostic type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Witnesses))]
    public async Task Witness(string id, string sql, string expected, string badSql, string error)
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(
            "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER); INSERT INTO items VALUES (1,10),(2,20)",
            CancellationToken.None);
        var rows = await ExecuteAsync(db, sql);
        var values = new List<string?>(rows.Length);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(1);
            await Assert.That(row.ContainsKey("v")).IsTrue();
            values.Add(row["v"] is { } value ? Convert.ToString(value, CultureInfo.InvariantCulture) : "NULL");
        }

        var actual = string.Join(',', values);
        await Assert.That((id, actual)).IsEqualTo((id, expected));
        var thrown = await Assert.That(async () => await ExecuteAsync(db, badSql)).Throws<Exception>();
        await Assert.That((id, thrown?.GetType().Name)).IsEqualTo((id, error));
    }

    /// <summary>Checks typed primary metadata and the complete expanded SHOW contract.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueryablePragmaMetadataMatchesShow()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, qty INTEGER)", token);
        var databases = await db.Current.QuerySql("SELECT * FROM pragma_database_list()", token).ToArrayAsync();
        await Assert.That(databases.Length).IsEqualTo(1);
        await Assert.That(databases[0]["seq"]).IsTypeOf<int>();
        await Assert.That(databases[0]["seq"]).IsEqualTo(0);
        await Assert.That(databases[0]["name"]).IsEqualTo("reactivedb");
        await Assert.That(databases[0]["file"]).IsNull();
        var expanded = await db.Current.QuerySql("SELECT * FROM pragma_show_tables_expanded()", token).ToArrayAsync();
        var shown = await db.Current.QuerySql("SHOW ALL TABLES", token).ToArrayAsync();
        await Assert.That(expanded.Length).IsEqualTo(shown.Length);
        for (var index = 0; index < shown.Length; index++)
        {
            await Assert.That(expanded[index].Count).IsEqualTo(shown[index].Count);
            foreach (var key in shown[index].Keys)
            {
                if (shown[index][key] is IReadOnlyList<string?> values)
                {
                    await Assert.That((IReadOnlyList<string?>)expanded[index][key]!).IsEquivalentTo(values);
                }
                else
                {
                    await Assert.That(expanded[index][key]).IsEqualTo(shown[index][key]);
                }
            }
        }
    }

    /// <summary>Validates the four executable cells of an inventory row.</summary>
    /// <param name="sql">Semantic SQL.</param>
    /// <param name="expected">Expected values.</param>
    /// <param name="badSql">Negative SQL.</param>
    /// <param name="error">Expected error.</param>
    /// <returns>Whether all four cells contain witnesses.</returns>
    private static bool HasWitnesses(string sql, string expected, string badSql, string error) =>
        IsWitness(sql) && IsWitness(expected) && IsWitness(badSql) && IsWitness(error);

    /// <summary>Checks a nonempty inline SQL or expectation cell.</summary>
    /// <param name="cell">Markdown cell.</param>
    /// <returns>Whether the cell contains one inline witness.</returns>
    private static bool IsWitness(string cell) => cell.Length > 2 && cell is ['`', .., '`'];

    /// <summary>Routes returning writes through the mutation API and reads through the snapshot API.</summary>
    /// <param name="db">Isolated test database.</param>
    /// <param name="sql">Statement under test.</param>
    /// <returns>Projected rows.</returns>
    private static async Task<Row[]> ExecuteAsync(Database db, string sql)
    {
        const string readback = " => ";
        var separator = sql.IndexOf(readback, StringComparison.Ordinal);
        if (separator >= 0)
        {
            _ = await db.ExecuteBatchAsync(sql[..separator], CancellationToken.None);
            return await db.Current.QuerySql(sql[(separator + readback.Length)..], CancellationToken.None).ToArrayAsync();
        }

        const string binding = "BIND ";
        if (sql.StartsWith(binding, StringComparison.Ordinal))
        {
            var colon = sql.IndexOf(':');
            var value = int.Parse(sql.AsSpan(binding.Length, colon - binding.Length), CultureInfo.InvariantCulture);
            return await SqlParameters.Prepare(sql[(colon + 1)..].Trim()).Bind(value).Query(db.Current, CancellationToken.None).ToArrayAsync();
        }

        if (sql.Contains(" RETURNING ", StringComparison.Ordinal))
        {
            var returned = await db.ExecuteReturningAsync(sql, CancellationToken.None);
            var rows = new List<Row>();
            foreach (var row in returned)
            {
                rows.Add(row);
            }

            return rows.ToArray();
        }

        if (sql.StartsWith("CREATE ", StringComparison.Ordinal))
        {
            _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
            return [];
        }

        return await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
    }
}
