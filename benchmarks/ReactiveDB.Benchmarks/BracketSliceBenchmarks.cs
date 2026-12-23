// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bound list slicing and Unicode text slicing against allocating baselines.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Bracket slices over 128 components")]
public class BracketSliceBenchmarks
{
    /// <summary>Input component count.</summary>
    private const int Count = 128;

    /// <summary>One-based inclusive beginning.</summary>
    private const int Begin = 2;

    /// <summary>One-based inclusive ending.</summary>
    private const int End = 96;

    /// <summary>Forward stride.</summary>
    private const int Step = 2;

    /// <summary>Reusable list arguments for the old eager argument-array path.</summary>
    private List<Func<int, object?>> _arguments = null!;

    /// <summary>Current bound list reader.</summary>
    private Func<int, object?> _slice = null!;

    /// <summary>Unicode text containing supplementary characters.</summary>
    private string _text = null!;

    /// <summary>Boxes input components and binds the current reader outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var values = new object?[Count];
        var text = new StringBuilder();
        for (var index = 0; index < Count; index++)
        {
            values[index] = index;
            _ = text.Append(index % Step == 0 ? "😀" : "a");
        }

        _text = text.ToString();
        _arguments = [_ => values, static _ => Begin, static _ => End, static _ => Step];
        _slice = SqlListSlices.Bind("LIST_SLICE", _arguments);
    }

    /// <summary>Reproduces the old argument-array allocation followed by positive list slicing.</summary>
    /// <returns>Detached list slice.</returns>
    [Benchmark(Baseline = true)]
    public object PreviousList()
    {
        var arguments = new object?[_arguments.Count];
        for (var index = 0; index < arguments.Length; index++)
        {
            arguments[index] = _arguments[index](0);
        }

        var list = (object?[])arguments[0]!;
        var first = (int)arguments[1]!;
        var last = (int)arguments[Step]!;
        const int stepIndex = 3;
        var stride = (int)arguments[stepIndex]!;
        var result = new List<object?>(((last - first) / stride) + 1);
        for (var index = first - 1; index < last; index += stride)
        {
            result.Add(list[index]);
        }

        return result.AsReadOnly();
    }

    /// <summary>Invokes the current LIST_SLICE binder on identical arguments.</summary>
    /// <returns>Detached list slice.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? BoundList() => _slice(0);

    /// <summary>Materializes all Unicode runes before selecting the requested slice.</summary>
    /// <returns>Unicode text slice.</returns>
    [Benchmark]
    public string RuneArray()
    {
        var runes = new Rune[Count];
        var position = 0;
        foreach (var rune in _text.EnumerateRunes())
        {
            runes[position] = rune;
            position++;
        }

        var result = new StringBuilder();
        for (var index = Begin - 1; index < End; index += Step)
        {
            _ = result.Append(runes[index]);
        }

        return result.ToString();
    }

    /// <summary>Uses the production Unicode slice implementation on identical text and bounds.</summary>
    /// <returns>Unicode text slice.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? TextSlice() => SqlTextSlice.Slice(_text, Begin, End, Step);
}
