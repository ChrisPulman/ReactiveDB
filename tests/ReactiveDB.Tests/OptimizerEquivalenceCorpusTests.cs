// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>OPTIMIZER-14: seeded differential corpus comparing indexed and statistics-informed plans with an unindexed reference.</summary>
public sealed class OptimizerEquivalenceCorpusTests
{
    /// <summary>Indexed table.</summary>
    private const string Indexed = "ix";

    /// <summary>Unindexed reference table with the same rows.</summary>
    private const string Reference = "rf";

    /// <summary>Queries generated per seed.</summary>
    private const int QueriesPerSeed = 60;

    /// <summary>Rows generated for populated distributions.</summary>
    private const int PopulatedRows = 160;

    /// <summary>Even odds.</summary>
    private const int Half = 50;

    /// <summary>Distinct keys in the uniform distribution.</summary>
    private const int UniformKeys = 10;

    /// <summary>Distinct values in the uniform distribution.</summary>
    private const int UniformValues = 100;

    /// <summary>Share of rows holding the hot key in the skewed distribution.</summary>
    private const int HotKeyPercent = 90;

    /// <summary>Share of rows holding the hot value in the skewed distribution.</summary>
    private const int HotValuePercent = 80;

    /// <summary>Share of NULL keys and values in the sparse distribution.</summary>
    private const int SparsePercent = 70;

    /// <summary>Share of NULL keys and values in other distributions.</summary>
    private const int DefaultNullPercent = 10;

    /// <summary>Share of NULL unique values.</summary>
    private const int UniqueNullPercent = 30;

    /// <summary>Share of NULL text values.</summary>
    private const int TextNullPercent = 20;

    /// <summary>Share of NULL list members.</summary>
    private const int ListNullPercent = 15;

    /// <summary>Spacing between generated unique values.</summary>
    private const int UniqueStride = 3;

    /// <summary>Offset applied to generated unique values so some are negative.</summary>
    private const int UniqueOrigin = -100;

    /// <summary>Largest conjunct count.</summary>
    private const int MaximumTerms = 3;

    /// <summary>Largest constant-list length.</summary>
    private const int MaximumList = 4;

    /// <summary>Largest generated LIMIT.</summary>
    private const int MaximumLimit = 5;

    /// <summary>Largest generated OFFSET.</summary>
    private const int MaximumOffset = 3;

    /// <summary>Smallest small constant.</summary>
    private const int SmallMinimum = -2;

    /// <summary>Largest small constant.</summary>
    private const int SmallMaximum = 20;

    /// <summary>Fixed seeds; a failure message names the seed that reproduces it.</summary>
    private static readonly int[] Seeds = [11, 23, 47];

    /// <summary>Generated conjunct shapes, weighted toward index-eligible forms.</summary>
    private static readonly string[] TermKinds = ["equal", "equal", "equal", "list", "list", "range", "differ", "null", "text", "or", "arithmetic", "mismatch", "between", "key"];

    /// <summary>Generated statement shapes.</summary>
    private static readonly string[] Shapes = ["page", "aggregate", "group", "rows", "rows"];

    /// <summary>Generated constant sources.</summary>
    private static readonly string[] ConstantKinds = ["boundary", "stored", "small", "small"];

    /// <summary>Indexed and unindexed column names.</summary>
    private static readonly string[] Columns = ["k", "v", "u", "id"];

    /// <summary>Integer boundaries that exercise overflow and comparison edges.</summary>
    private static readonly long[] Boundaries = [int.MinValue, int.MinValue + 1L, -1, 0, 1, int.MaxValue - 1L, int.MaxValue];

    /// <summary>Text values including an empty string, case variants and an embedded quote.</summary>
    private static readonly string[] Texts = ["a", "b", "A", string.Empty, "it''s"];

    /// <summary>Runs the corpus for one data distribution.</summary>
    /// <param name="distribution">Distribution name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("uniform")]
    [Arguments("skewed")]
    [Arguments("nulls")]
    [Arguments("boundary")]
    [Arguments("empty")]
    [Arguments("single")]
    public async Task IndexedPlansMatchReference(string distribution)
    {
        foreach (var seed in Seeds)
        {
            await RunSeedAsync(distribution, seed);
        }
    }

    /// <summary>Builds identical tables, then compares every generated query before and after ANALYZE.</summary>
    /// <param name="distribution">Distribution name.</param>
    /// <param name="seed">Generator seed.</param>
    /// <returns>Seed completion.</returns>
    private static async Task RunSeedAsync(string distribution, int seed)
    {
        var random = new Generator(seed);
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync($"CREATE TABLE {Indexed}(id INT PRIMARY KEY, k INT, u INT UNIQUE, v INT, s TEXT)", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE {Reference}(id INT, k INT, u INT, v INT, s TEXT)", token);
        _ = await database.ExecuteSqlAsync($"CREATE INDEX {Indexed}_k ON {Indexed}(k)", token);
        _ = await database.ExecuteSqlAsync($"CREATE INDEX {Indexed}_v ON {Indexed}(v)", token);
        _ = await database.ExecuteSqlAsync($"CREATE INDEX {Indexed}_kv ON {Indexed}(k, v)", token);
        var rows = Rows(distribution, random);
        if (rows.Count != 0)
        {
            var values = string.Join(", ", rows);
            _ = await database.ExecuteSqlAsync($"INSERT INTO {Indexed} VALUES {values}", token);
            _ = await database.ExecuteSqlAsync($"INSERT INTO {Reference} VALUES {values}", token);
        }

        var queries = new string[QueriesPerSeed];
        for (var index = 0; index < queries.Length; index++)
        {
            queries[index] = Query(random);
        }

        var indexedPlans = await CompareAsync(database.Current, distribution, seed, queries, "before ANALYZE");
        _ = await database.ExecuteSqlAsync("ANALYZE", token);
        indexedPlans += await CompareAsync(database.Current, distribution, seed, queries, "after ANALYZE");
        await Assert.That(indexedPlans).IsGreaterThan(0);
    }

    /// <summary>Compares each query on the indexed and reference tables.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="distribution">Distribution name.</param>
    /// <param name="seed">Generator seed.</param>
    /// <param name="queries">Query templates naming the table as <c>{0}</c>.</param>
    /// <param name="phase">Statistics phase.</param>
    /// <returns>Number of queries that used an indexed access path.</returns>
    private static async Task<int> CompareAsync(DatabaseSnapshot snapshot, string distribution, int seed, string[] queries, string phase)
    {
        var indexed = 0;
        foreach (var template in queries)
        {
            var optimized = string.Format(CultureInfo.InvariantCulture, template, Indexed);
            var reference = string.Format(CultureInfo.InvariantCulture, template, Reference);
            var ordered = template.Contains("ORDER BY id", StringComparison.Ordinal);
            var actual = await CanonicalAsync(snapshot, optimized, ordered);
            var expected = await CanonicalAsync(snapshot, reference, ordered);
            var plan = await PlanAsync(snapshot, optimized);
            indexed += plan.Contains("scan=sequential", StringComparison.Ordinal) || plan.StartsWith('!') ? 0 : 1;
            if (actual == expected)
            {
                continue;
            }

            var message = $"seed={seed} distribution={distribution} phase={phase}{Environment.NewLine}"
                + $"optimized SQL: {optimized}{Environment.NewLine}result: {actual}{Environment.NewLine}plan: {plan}{Environment.NewLine}"
                + $"reference SQL: {reference}{Environment.NewLine}result: {expected}{Environment.NewLine}plan: {await PlanAsync(snapshot, reference)}";
            Assert.Fail(message);
        }

        return indexed;
    }

    /// <summary>Formats a typed result multiset, an ordered sequence, or an exception category.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <param name="ordered">Whether the query fully orders its output.</param>
    /// <returns>Canonical text.</returns>
    private static async Task<string> CanonicalAsync(DatabaseSnapshot snapshot, string sql, bool ordered)
    {
        try
        {
            var rows = await snapshot.QuerySql(sql, CancellationToken.None).Select(Format).ToListAsync();
            if (!ordered)
            {
                rows.Sort(StringComparer.Ordinal);
            }

            return string.Join(" | ", rows);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException or FormatException or ArgumentException or InvalidCastException)
        {
            return $"!{exception.GetType().Name}";
        }
    }

    /// <summary>Formats an EXPLAIN plan for failure messages.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Plan fields or the binding failure.</returns>
    private static async Task<string> PlanAsync(DatabaseSnapshot snapshot, string sql)
    {
        try
        {
            var plan = await snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None).ToArrayAsync();
            return string.Join("; ", Array.ConvertAll(plan, static row => $"{row["explain_key"]}={row["explain_value"]}"));
        }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException or FormatException or ArgumentException or InvalidCastException)
        {
            return $"!{exception.GetType().Name}";
        }
    }

    /// <summary>Formats one row with value types.</summary>
    /// <param name="row">Result row.</param>
    /// <returns>Canonical row text.</returns>
    private static string Format(Row row)
    {
        var text = new StringBuilder();
        foreach (var (name, value) in row)
        {
            _ = text.Append(name).Append('=').Append(value is null ? "NULL" : $"{Convert.ToString(value, CultureInfo.InvariantCulture)}:{value.GetType().Name}").Append(';');
        }

        return text.ToString();
    }

    /// <summary>Generates VALUES tuples for one distribution.</summary>
    /// <param name="distribution">Distribution name.</param>
    /// <param name="random">Seeded generator.</param>
    /// <returns>Row literals.</returns>
    private static List<string> Rows(string distribution, Generator random)
    {
        var count = distribution switch
        {
            "empty" => 0,
            "single" => 1,
            _ => PopulatedRows,
        };
        var rows = new List<string>(count);
        for (var id = 0; id < count; id++)
        {
            var (k, v) = distribution switch
            {
                "skewed" => (random.Chance(HotKeyPercent) ? "0" : Integer(random.Next(UniformKeys)), random.Chance(HotValuePercent) ? "1" : Integer(random.Next(UniformValues))),
                "nulls" => (Nullable(random, SparsePercent, random.Next(UniformKeys)), Nullable(random, SparsePercent, random.Next(UniformValues))),
                "boundary" => (Integer(random.Pick(Boundaries)), Integer(random.Pick(Boundaries))),
                _ => (Nullable(random, DefaultNullPercent, random.Next(UniformKeys)), Nullable(random, DefaultNullPercent, random.Next(UniformValues))),
            };
            var u = random.Chance(UniqueNullPercent) ? "NULL" : Integer((id * UniqueStride) + UniqueOrigin);
            var s = random.Chance(TextNullPercent) ? "NULL" : $"'{random.Pick(Texts)}'";
            rows.Add($"({Integer(id)}, {k}, {u}, {v}, {s})");
        }

        return rows;
    }

    /// <summary>Generates one query template with the table name as <c>{0}</c>.</summary>
    /// <param name="random">Seeded generator.</param>
    /// <returns>Template.</returns>
    private static string Query(Generator random)
    {
        var terms = new string[random.Next(MaximumTerms) + 1];
        for (var index = 0; index < terms.Length; index++)
        {
            terms[index] = Term(random);
        }

        var predicate = string.Join(" AND ", terms);
        return random.Pick(Shapes) switch
        {
            "page" => $"SELECT id, k, u, v, s FROM {{0}} WHERE {predicate} ORDER BY id {(random.Chance(Half) ? "ASC" : "DESC")} "
                + $"LIMIT {Integer(random.Next(MaximumLimit + 1))} OFFSET {Integer(random.Next(MaximumOffset + 1))}",
            "aggregate" => $"SELECT COUNT(*) AS c, SUM(v) AS t, MIN(k) AS m FROM {{0}} WHERE {predicate}",
            "group" => $"SELECT k, COUNT(*) AS c FROM {{0}} WHERE {predicate} GROUP BY k",
            _ => $"SELECT id, k, u, v, s FROM {{0}} WHERE {predicate}",
        };
    }

    /// <summary>Generates one conjunct, mostly index-eligible, sometimes residual-only or failing.</summary>
    /// <param name="random">Seeded generator.</param>
    /// <returns>Conjunct text.</returns>
    private static string Term(Generator random)
    {
        var column = random.Pick(Columns);
        return random.Pick(TermKinds) switch
        {
            "equal" => $"{column} = {Constant(random)}",
            "list" => $"{column} IN ({List(random)})",
            "range" => $"{column} {(random.Chance(Half) ? ">" : "<=")} {Constant(random)}",
            "differ" => $"{column} <> {Constant(random)}",
            "null" => $"{column} IS {(random.Chance(Half) ? string.Empty : "NOT ")}NULL",
            "text" => $"s = '{random.Pick(Texts)}'",
            "or" => $"({column} = {Constant(random)} OR k = {Constant(random)})",
            "arithmetic" => $"{column} + 1 > {Constant(random)}",
            "mismatch" => $"{column} = 'text'",
            "between" => $"{column} BETWEEN {Constant(random)} AND {Constant(random)}",
            _ => $"k = {Constant(random)}",
        };
    }

    /// <summary>Generates a constant list that may repeat values or contain NULL.</summary>
    /// <param name="random">Seeded generator.</param>
    /// <returns>List text.</returns>
    private static string List(Generator random)
    {
        var items = new string[random.Next(MaximumList) + 1];
        for (var index = 0; index < items.Length; index++)
        {
            items[index] = random.Chance(ListNullPercent) ? "NULL" : Constant(random);
        }

        return string.Join(", ", items);
    }

    /// <summary>Generates an integer constant from boundaries, stored ranges or small values.</summary>
    /// <param name="random">Seeded generator.</param>
    /// <returns>Literal text.</returns>
    private static string Constant(Generator random) => random.Pick(ConstantKinds) switch
    {
        "boundary" => Integer(random.Pick(Boundaries)),
        "stored" => Integer(UniqueOrigin + random.Next(PopulatedRows * UniqueStride)),
        _ => Integer(SmallMinimum + random.Next(SmallMaximum - SmallMinimum)),
    };

    /// <summary>Formats a nullable generated integer.</summary>
    /// <param name="random">Seeded generator.</param>
    /// <param name="nullPercent">Probability of NULL.</param>
    /// <param name="value">Non-null value.</param>
    /// <returns>Literal text.</returns>
    private static string Nullable(Generator random, int nullPercent, long value) => random.Chance(nullPercent) ? "NULL" : Integer(value);

    /// <summary>Formats an invariant integer literal.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Literal text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Integer(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Deterministic xorshift generator, so every seed reproduces the same corpus on every runtime.</summary>
    /// <param name="seed">Corpus seed.</param>
    private sealed class Generator(int seed)
    {
        /// <summary>Percent scale for generated probabilities.</summary>
        private const int Percent = 100;

        /// <summary>First xorshift shift.</summary>
        private const int First = 13;

        /// <summary>Second xorshift shift.</summary>
        private const int Second = 7;

        /// <summary>Third xorshift shift.</summary>
        private const int Third = 17;

        /// <summary>Odd multiplier spreading small seeds across the state space.</summary>
        private const ulong Spread = 0x9E3779B97F4A7C15UL;

        /// <summary>Current nonzero state.</summary>
        private ulong _state = ((ulong)seed * Spread) | 1UL;

        /// <summary>Returns a value in [0, bound).</summary>
        /// <param name="bound">Exclusive upper bound.</param>
        /// <returns>Next value.</returns>
        internal int Next(int bound)
        {
            _state ^= _state << First;
            _state ^= _state >> Second;
            _state ^= _state << Third;
            return (int)(_state % (ulong)bound);
        }

        /// <summary>Picks one item.</summary>
        /// <typeparam name="T">Item type.</typeparam>
        /// <param name="items">Choices.</param>
        /// <returns>Chosen item.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal T Pick<T>(T[] items) => items[Next(items.Length)];

        /// <summary>Returns true with the given probability.</summary>
        /// <param name="percent">Probability in percent.</param>
        /// <returns>Outcome.</returns>
        internal bool Chance(int percent) => Next(Percent) < percent;
    }
}
