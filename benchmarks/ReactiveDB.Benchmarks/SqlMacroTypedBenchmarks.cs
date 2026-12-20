// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures expansion of typed parameters against equivalent explicit casts and an untyped baseline.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Repeated parameter = {Repeated}")]
public class SqlMacroTypedBenchmarks
{
    /// <summary>Call shared by all three macro catalogs.</summary>
    private const string Query = "SELECT measure(7) AS value";

    /// <summary>Call that requires conversion and checks the typed cast.</summary>
    private const string ConversionQuery = "SELECT measure('7') AS value";

    /// <summary>Expected value when the argument is used once.</summary>
    private const long SingleResult = 8;

    /// <summary>Expected value when the argument is used three times.</summary>
    private const long RepeatedResult = 21;

    /// <summary>Macro with an untyped parameter.</summary>
    private ImmutableDictionary<string, SqlMacro> _untyped = null!;

    /// <summary>Macro with an integer parameter.</summary>
    private ImmutableDictionary<string, SqlMacro> _typed = null!;

    /// <summary>Macro whose body casts each parameter occurrence explicitly.</summary>
    private ImmutableDictionary<string, SqlMacro> _explicitCast = null!;

    /// <summary>Gets or sets whether the body uses the parameter three times.</summary>
    [Params(false, true)]
    public bool Repeated { get; set; }

    /// <summary>Prepares the catalogs and verifies all expansions produce the same expected result.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A query returns an unexpected result or row count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var body = Repeated ? "x + x + x" : "x + 1";
        var castBody = Repeated ? "CAST(x AS INTEGER) + CAST(x AS INTEGER) + CAST(x AS INTEGER)" : "CAST(x AS INTEGER) + 1";
        _untyped = Catalog($"CREATE MACRO measure(x) AS {body}");
        _typed = Catalog($"CREATE MACRO measure(x INTEGER) AS {body}");
        _explicitCast = Catalog($"CREATE MACRO measure(x) AS {castBody}");

        var snapshot = new Database().Current;
        var expected = Repeated ? RepeatedResult : SingleResult;
        await VerifyAsync(snapshot, Untyped(), expected).ConfigureAwait(false);
        await VerifyAsync(snapshot, Typed(), expected).ConfigureAwait(false);
        await VerifyAsync(snapshot, ExplicitCast(), expected).ConfigureAwait(false);
        await VerifyAsync(snapshot, SqlMacroExpander.Expand(ConversionQuery, _typed), expected).ConfigureAwait(false);
        await VerifyAsync(snapshot, SqlMacroExpander.Expand(ConversionQuery, _explicitCast), expected).ConfigureAwait(false);
    }

    /// <summary>Expands the untyped macro.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Untyped() => SqlMacroExpander.Expand(Query, _untyped);

    /// <summary>Expands the typed macro.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Typed() => SqlMacroExpander.Expand(Query, _typed);

    /// <summary>Expands the macro with explicit body casts.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ExplicitCast() => SqlMacroExpander.Expand(Query, _explicitCast);

    /// <summary>Parses one definition into a case-insensitive macro catalog.</summary>
    /// <param name="definition">Macro creation statement.</param>
    /// <returns>Catalog containing the macro.</returns>
    private static ImmutableDictionary<string, SqlMacro> Catalog(string definition)
    {
        var macro = SqlMacro.Parse(definition);
        return ImmutableDictionary.Create<string, SqlMacro>(StringComparer.OrdinalIgnoreCase).Add(macro.Name, macro);
    }

    /// <summary>Checks the expanded query produces exactly one expected value.</summary>
    /// <param name="snapshot">Snapshot used to execute the query.</param>
    /// <param name="sql">Expanded query.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">The result or row count differs from the fixture.</exception>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string sql, long expected)
    {
        var count = 0;
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None).ConfigureAwait(false))
        {
            count++;
            if (!row.TryGetValue("value", out var value) || Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) != expected)
            {
                throw new InvalidOperationException("Macro expansion returned an unexpected value.");
            }
        }

        if (count != 1)
        {
            throw new InvalidOperationException("Macro expansion returned an unexpected row count.");
        }
    }
}
