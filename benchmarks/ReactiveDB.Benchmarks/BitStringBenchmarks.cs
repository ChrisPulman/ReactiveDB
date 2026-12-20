// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares packed bit operations with equivalent binary text operations.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Length = {Length}")]
public class BitStringBenchmarks
{
    /// <summary>The deterministic binary text fixture.</summary>
    private string _text = string.Empty;

    /// <summary>The packed fixture.</summary>
    private BitString _packed = BitString.Parse(string.Empty);

    /// <summary>The packed search needle.</summary>
    private BitString _needle = BitString.Parse(string.Empty);

    /// <summary>The text search needle.</summary>
    private string _needleText = string.Empty;

    /// <summary>Gets or sets the bit length, including long non-byte-aligned values.</summary>
    [Params(65, 4_099, 65_539)]
    public int Length { get; set; }

    /// <summary>Creates repeatable fixtures outside measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Multiplier = 17;
        const int Modulus = 31;
        const int Threshold = 13;
        const int NeedleLength = 29;
        var characters = new char[Length];
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = ((index * Multiplier) % Modulus) < Threshold ? '1' : '0';
        }

        characters.AsSpan(Length - NeedleLength).Fill('1');
        characters[Length - NeedleLength - 1] = '0';
        _text = new(characters);
        _packed = BitString.Parse(_text);
        _needleText = _text.Substring(Length - NeedleLength, NeedleLength);
        _needle = BitString.Parse(_needleText);
    }

    /// <summary>Searches the packed value.</summary>
    /// <returns>The zero-based position.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int PackedSearch() => _packed.IndexOf(_needle);

    /// <summary>Searches binary text using ordinal comparison.</summary>
    /// <returns>The zero-based position.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int TextSearch() => _text.IndexOf(_needleText, StringComparison.Ordinal);

    /// <summary>Counts set bits in packed storage.</summary>
    /// <returns>The count of set bits.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int PackedCount() => _packed.CountOnes();

    /// <summary>Counts one digits in binary text.</summary>
    /// <returns>The count of one digits.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int TextCount()
    {
        var count = 0;
        foreach (var character in _text)
        {
            if (character == '1')
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Flips the last bit, allocating an immutable packed result.</summary>
    /// <returns>The updated packed value.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BitString PackedUpdate() => _packed.SetBit(Length - 1, !_packed[Length - 1]);

    /// <summary>Flips the last digit, allocating an immutable text result.</summary>
    /// <returns>The updated binary text.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string TextUpdate() => string.Create(_text.Length, _text, static (destination, source) =>
    {
        source.AsSpan().CopyTo(destination);
        destination[^1] = destination[^1] == '1' ? '0' : '1';
    });
}
