// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pattern function metadata against executable signatures.</summary>
public sealed class SignaturePatternsTests
{
    /// <summary>Number of supported predicate arities.</summary>
    private const int PredicateArities = 2;

    /// <summary>Verifies the result and ordered input declarations for both regex predicate arities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegexPredicateMetadata()
    {
        const string sql = "SELECT return_type, parameter_types FROM reactivedb_functions() WHERE function_name = 'regexp_matches'";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PredicateArities);
        var declarations = new List<string>();
        foreach (var row in rows)
        {
            await Assert.That(row["return_type"]).IsEqualTo("BOOLEAN");
            declarations.Add(string.Join(",", (IReadOnlyList<string>)row["parameter_types"]!));
        }

        await Assert.That(declarations).IsEquivalentTo(["VARCHAR,VARCHAR", "VARCHAR,VARCHAR,VARCHAR"]);
    }

    /// <summary>Checks advertised split aliases, LIKE escape and representative execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AliasesAndExecution()
    {
        const string query = "SELECT count(*) AS c FROM reactivedb_functions() "
            + "WHERE function_name IN ('like_escape','regexp_escape','str_split_regex')";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        const long signatures = 4;
        await Assert.That(row["c"]).IsEqualTo(signatures);
        await GroupingAssertions.CheckAsync(
            "SELECT like_escape('a%b','a!%b','!'), regexp_matches('abc','b'), regexp_full_match('abc','b'), "
            + "regexp_extract('a123','([0-9]+)',1), regexp_replace('a1b2','[0-9]','x','g'), str_split_regex('a,b',',')[2]",
            [[true, true, false, "123", "axbx", "b"]]);
    }
}
