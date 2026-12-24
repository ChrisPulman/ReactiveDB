// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures static defined-name range recognition for ordinary, quoted and formula expressions.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Excel defined name range recognition")]
public class ExcelDefinedNameBenchmarks
{
    /// <summary>Unquoted absolute range prepared outside measurement.</summary>
    private static readonly ExcelDefinedName PlainName = new("plain", "Data!$A$1:$C$2", null, false);

    /// <summary>Quoted range requiring doubled apostrophe decoding.</summary>
    private static readonly ExcelDefinedName QuotedName = new("quoted", "'O''Brien 2'!$A$1:$C$2", null, false);

    /// <summary>Formula expression requiring rejection without evaluation.</summary>
    private static readonly ExcelDefinedName FormulaName = new("formula", "SUM(Data!$A$1:$C$2)", null, false);

    /// <summary>Checks recognized output and rejected-expression output before measurement.</summary>
    /// <exception cref="InvalidOperationException">Range recognition returns an unexpected result.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var plain = Unquoted();
        var quoted = Quoted();
        var formula = RejectedFormula();
        if (plain != (true, "Data", "$A$1:$C$2") || quoted != (true, "O'Brien 2", "$A$1:$C$2")
            || formula != (false, string.Empty, string.Empty))
        {
            throw new InvalidOperationException("Unexpected Excel defined-name range recognition.");
        }
    }

    /// <summary>Recognizes an unquoted sheet-qualified absolute rectangle.</summary>
    /// <returns>Recognition flag and both output strings.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Success, string Sheet, string Range) Unquoted()
    {
        var success = PlainName.TryGetRange(out var sheet, out var range);
        return (success, sheet, range);
    }

    /// <summary>Recognizes a quoted sheet name containing an escaped apostrophe.</summary>
    /// <returns>Recognition flag and both output strings.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Success, string Sheet, string Range) Quoted()
    {
        var success = QuotedName.TryGetRange(out var sheet, out var range);
        return (success, sheet, range);
    }

    /// <summary>Rejects a formula rather than treating it as a static rectangle.</summary>
    /// <returns>Recognition flag and both output strings.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Success, string Sheet, string Range) RejectedFormula()
    {
        var success = FormulaName.TryGetRange(out var sheet, out var range);
        return (success, sheet, range);
    }
}
