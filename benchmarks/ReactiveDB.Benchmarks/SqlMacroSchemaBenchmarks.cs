// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures qualified and search-path scalar macro expansion.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL macro schema expansion")]
public class SqlMacroSchemaBenchmarks
{
    /// <summary>Unqualified scalar invocation.</summary>
    private const string UnqualifiedQuery = "SELECT measure(7) AS value";

    /// <summary>Explicitly qualified scalar invocation.</summary>
    private const string QualifiedQuery = "SELECT metrics.measure(7) AS value";

    /// <summary>Expected scalar result.</summary>
    private const long ExpectedResult = 8;

    /// <summary>Catalog containing the same target for every invocation.</summary>
    private static readonly ImmutableDictionary<string, SqlMacro> Macros = CreateCatalog();

    /// <summary>Search path with the target first.</summary>
    private static readonly string[] EarlyPath = ["metrics", "north", "south", "west"];

    /// <summary>Search path with the target last.</summary>
    private static readonly string[] LatePath = ["north", "south", "west", "metrics"];

    /// <summary>Verifies all expansions match and evaluate to the expected value.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Expansion or its result differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var qualified = Qualified();
        if (!string.Equals(qualified, EarlyHit(), StringComparison.Ordinal) || !string.Equals(qualified, LateHit(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Macro schema expansions differ.");
        }

        var rows = await new Database().Current.QuerySql(qualified, CancellationToken.None).ToArrayAsync();
        if (rows.Length != 1 || !rows[0].TryGetValue("value", out var result) || result is null
            || Convert.ToInt64(result, CultureInfo.InvariantCulture) != ExpectedResult)
        {
            throw new InvalidOperationException("Macro schema expansion returned an unexpected result.");
        }
    }

    /// <summary>Expands a qualified call directly.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Qualified() => SqlMacroExpander.Expand(QualifiedQuery, Macros, null, LatePath);

    /// <summary>Expands an unqualified call found at the start of the search path.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string EarlyHit() => SqlMacroExpander.Expand(UnqualifiedQuery, Macros, null, EarlyPath);

    /// <summary>Expands an unqualified call found at the end of the search path.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string LateHit() => SqlMacroExpander.Expand(UnqualifiedQuery, Macros, null, LatePath);

    /// <summary>Builds the catalog once outside measured operations.</summary>
    /// <returns>Catalog with a single schema-qualified macro.</returns>
    private static ImmutableDictionary<string, SqlMacro> CreateCatalog()
    {
        var key = SqlSchemaNames.Key("metrics", "measure");
        var macro = new SqlMacro(key, [new(["x"], [], false, "x + 1")], string.Empty);
        return ImmutableDictionary.Create<string, SqlMacro>(StringComparer.OrdinalIgnoreCase).Add(key, macro);
    }
}
