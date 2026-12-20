// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures macro argument binding and expansion for equivalent expressions.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL macro binding benchmarks")]
public class SqlMacroBindingBenchmarks
{
    /// <summary>Preconstructed macro catalog, excluded from the measurements.</summary>
    private static readonly ImmutableDictionary<string, SqlMacro> Macros = ImmutableDictionary.CreateRange(
        StringComparer.OrdinalIgnoreCase,
        new Dictionary<string, SqlMacro>
        {
            ["fixed_macro"] = new("fixed_macro", [new(["x", "y"], [], false, "x + y")], string.Empty),
            ["default_macro"] = new("default_macro", [new(["x", "y"], ["2"], false, "x + y")], string.Empty),
            ["overloaded_macro"] = new("overloaded_macro", [new(["x", "y"], [], false, "x + y"), new(["x", "y", "z"], [], false, "x + y + z")], string.Empty),
        });

    /// <summary>Expands two positional arguments.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Positional() => SqlMacroExpander.Expand("SELECT fixed_macro(1, 2)", Macros);

    /// <summary>Expands an omitted argument using its default.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Defaulted() => SqlMacroExpander.Expand("SELECT default_macro(1)", Macros);

    /// <summary>Expands named arguments supplied in reverse order.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Named() => SqlMacroExpander.Expand("SELECT default_macro(y := 2, x := 1)", Macros);

    /// <summary>Expands a call selected from two overloads.</summary>
    /// <returns>Expanded SQL.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Overloaded() => SqlMacroExpander.Expand("SELECT overloaded_macro(1, 2)", Macros);
}
