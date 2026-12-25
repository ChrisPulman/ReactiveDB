// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bound SQLite generated text and binary key expression readers.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite generated text keys")]
public class SqliteTextKeyBenchmarks
{
    /// <summary>Text key and scalar search pattern.</summary>
    private readonly SqliteLogicalRow _text = new(1, ["  café😀key  ", "😀"]);

    /// <summary>Binary key and byte search pattern.</summary>
    private readonly SqliteLogicalRow _blob = new(1, ["abXYZcd"u8.ToArray(), "XYZ"u8.ToArray()]);

    /// <summary>Bound scalar or byte substring reader.</summary>
    private readonly Func<SqliteLogicalRow, object?> _substring = Bind("substr(value, 3, 3)");

    /// <summary>Bound character-set trimming reader.</summary>
    private readonly Func<SqliteLogicalRow, object?> _trim = Bind("trim(value)");

    /// <summary>Bound scalar or byte position reader.</summary>
    private readonly Func<SqliteLogicalRow, object?> _position = Bind("instr(value, pattern)");

    /// <summary>Bound key replacement reader.</summary>
    private readonly Func<SqliteLogicalRow, object?> _replace = Bind("replace(value, 'key', 'id')");

    /// <summary>Bound binary key encoding reader.</summary>
    private readonly Func<SqliteLogicalRow, object?> _hex = Bind("hex(value)");

    /// <summary>Checks values and storage classes before collecting measurements.</summary>
    /// <exception cref="InvalidOperationException">A result differs from the fixture.</exception>
    [GlobalSetup]
    public void Verify()
    {
        const long textPosition = 7;
        const long bytePosition = 3;
        if (TextSubstring() is not "caf"
            || BlobSubstring() is not byte[] bytes || !bytes.AsSpan().SequenceEqual("XYZ"u8)
            || Trim() is not "café😀key"
            || TextPosition() is not textPosition
            || BlobPosition() is not bytePosition
            || Replace() is not "  café😀id  "
            || Hex() is not "616258595A6364")
        {
            throw new InvalidOperationException("Unexpected SQLite generated text key result.");
        }
    }

    /// <summary>Slices a text key by Unicode scalar position.</summary>
    /// <returns>The sliced text.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? TextSubstring() => _substring(_text);

    /// <summary>Slices a binary key by byte position.</summary>
    /// <returns>The sliced bytes.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? BlobSubstring() => _substring(_blob);

    /// <summary>Removes surrounding spaces from a text key.</summary>
    /// <returns>The trimmed key.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Trim() => _trim(_text);

    /// <summary>Locates a scalar pattern in a text key.</summary>
    /// <returns>The one-based scalar position.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? TextPosition() => _position(_text);

    /// <summary>Locates a byte pattern in a binary key.</summary>
    /// <returns>The one-based byte position.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? BlobPosition() => _position(_blob);

    /// <summary>Replaces a text key component.</summary>
    /// <returns>The rewritten key.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Replace() => _replace(_text);

    /// <summary>Encodes a binary key in hexadecimal.</summary>
    /// <returns>The uppercase hexadecimal key.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Hex() => _hex(_blob);

    /// <summary>Binds a generated expression to the fixture's two physical fields.</summary>
    /// <param name="expression">SQLite expression.</param>
    /// <returns>The reusable row reader.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Func<SqliteLogicalRow, object?> Bind(string expression) =>
        SqliteGeneratedExpression.Bind(expression, static name => name switch
        {
            "value" => static row => row.Values[0],
            "pattern" => static row => row.Values[1],
            _ => throw new InvalidOperationException($"Unexpected fixture column: {name}."),
        });
}
