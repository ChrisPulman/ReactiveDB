// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsupported text predicate shapes retain scalar execution and errors.</summary>
public sealed class VectorTextFallbackTests
{
    /// <summary>Nested expressions and nonliteral comparison bounds stay on the row engine.</summary>
    /// <param name="predicate">Predicate outside direct text lowering.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("contains(lower(s), 'a')")]
    [Arguments("starts_with(s, lower(p))")]
    [Arguments("ends_with(s || p, 'a')")]
    [Arguments("length(lower(s)) > 0")]
    [Arguments("instr(lower(s), p) > 0")]
    [Arguments("length(s) > k")]
    [Arguments("length(s) BETWEEN 0 AND k")]
    [Arguments("contains(CAST(k AS VARCHAR), '1')")]
    [Arguments("contains(k, '1')")]
    [Arguments("instr(k, '1') > 0")]
    [Arguments("length(s COLLATE nocase) > 0")]
    [Arguments("regexp_matches(s, 'a')")]
    public async Task UnsupportedShapesRetainRowExecution(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS matched FROM t WHERE {predicate}",
            SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).StartsWith("matched=");
    }

    /// <summary>Invalid argument types and arities retain deterministic SQL errors.</summary>
    /// <param name="predicate">Invalid function predicate.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("contains(s COLLATE nocase, 'A')")]
    [Arguments("starts_with(s, 'A' COLLATE nocase)")]
    [Arguments("ends_with(s COLLATE nfc, 'A')")]
    [Arguments("list_contains(['a'], 'A' COLLATE nocase)")]
    [Arguments("s COLLATE nocase GLOB 'x*'")]
    [Arguments("s COLLATE nocase SIMILAR TO 'x'")]
    [Arguments("s COLLATE nocase LIKE 'X%'")]
    [Arguments("s COLLATE nocase ILIKE 'X%'")]
    [Arguments("['a' COLLATE nocase] = ['A']")]
    [Arguments("struct_pack(a := 'a' COLLATE nocase) = struct_pack(a := 'A')")]
    [Arguments("instr(s COLLATE nfc, 'a') > 0")]
    [Arguments("regexp_matches(s COLLATE noaccent, 'a')")]
    [Arguments("levenshtein(s COLLATE nocase, 'x') > 0")]
    [Arguments("struct_contains(struct_pack(a := s), 'A' COLLATE nocase)")]
    [Arguments("contains(s)")]
    [Arguments("contains(s, p, 'a')")]
    [Arguments("starts_with()")]
    [Arguments("ends_with(s)")]
    [Arguments("instr(s) > 0")]
    [Arguments("length(s, p) > 0")]
    [Arguments("bit_length() > 0")]
    public async Task InvalidCallsRetainRowErrors(string predicate)
    {
        var database = await CreateAsync();
        var sql = $"SELECT COUNT(*) FROM t WHERE {predicate}";
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates mixed-case, empty and null text inputs.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, s VARCHAR, p VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, 'Alpha', 'A'), (2, 'beta', 'a'), (3, '', ''), (4, NULL, 'a'), (5, 'a', NULL)",
            CancellationToken.None);
        return database;
    }
}
