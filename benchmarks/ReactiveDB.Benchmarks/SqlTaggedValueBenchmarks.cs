// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures positional conversion and declared union member lookup.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Tagged SQL value conversion")]
public class SqlTaggedValueBenchmarks
{
    /// <summary>Expected numeric field.</summary>
    private const int ExpectedNumber = 42;

    /// <summary>Expected text field.</summary>
    private const string ExpectedText = "answer";

    /// <summary>Bound pair converter.</summary>
    private readonly SqlColumn _tupleColumn = new("value TUPLE(INTEGER, VARCHAR)", [], []);

    /// <summary>Bound structure converter.</summary>
    private readonly SqlColumn _structColumn = new("value STRUCT(number INTEGER, text VARCHAR)", [], []);

    /// <summary>Narrow union declaration.</summary>
    private readonly SqlColumn _smallUnion = new("value UNION(first INTEGER, active VARCHAR)", [], []);

    /// <summary>Wide union declaration.</summary>
    private readonly SqlColumn _wideUnion = new("value UNION(a INTEGER, b INTEGER, c INTEGER, d INTEGER, e INTEGER, f INTEGER, g INTEGER, active VARCHAR)", [], []);

    /// <summary>Source tuple.</summary>
    private readonly SqlTuple _tuple = new([ExpectedNumber, ExpectedText]);

    /// <summary>Source structure.</summary>
    private readonly SqlStructValue _structure = new(new Dictionary<string, object?> { ["number"] = ExpectedNumber, ["text"] = ExpectedText });

    /// <summary>Active member with different casing.</summary>
    private readonly SqlUnion.Value _union = new("ACTIVE", ExpectedText);

    /// <summary>Checks that both shapes preserve the expected fields and both union widths accept the active label.</summary>
    /// <exception cref="InvalidOperationException">Conversion changed a benchmark value.</exception>
    [GlobalSetup]
    public void Setup()
    {
        if (ConvertTuple() is not SqlTuple tuple || tuple.Count != 2 || !Equals(tuple[0], ExpectedNumber) || !Equals(tuple[1], ExpectedText)
            || ConvertStruct() is not SqlStructValue structure || !Equals(structure["number"], ExpectedNumber) || !Equals(structure["text"], ExpectedText)
            || LookupSmallUnion() is not SqlUnion.Value { Label: "active", Member: ExpectedText }
            || LookupWideUnion() is not SqlUnion.Value { Label: "active", Member: ExpectedText })
        {
            throw new InvalidOperationException("Tagged value benchmark conversion failed.");
        }
    }

    /// <summary>Converts two unnamed fields.</summary>
    /// <returns>Converted tuple.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? ConvertTuple() => _tupleColumn.ConvertValue(_tuple);

    /// <summary>Converts two equivalent named fields.</summary>
    /// <returns>Converted structure.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? ConvertStruct() => _structColumn.ConvertValue(_structure);

    /// <summary>Resolves the final active label in a small declaration.</summary>
    /// <returns>Converted union.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? LookupSmallUnion() => _smallUnion.ConvertValue(_union);

    /// <summary>Resolves the final active label in a wider declaration.</summary>
    /// <returns>Converted union.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? LookupWideUnion() => _wideUnion.ConvertValue(_union);
}
