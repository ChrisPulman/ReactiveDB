// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks substring indexing, storage classes and unsupported operands directly.</summary>
public sealed class SqliteGeneratedSliceTests
{
    /// <summary>Two scalar positions or characters.</summary>
    private const long Two = 2;

    /// <summary>Three scalar characters.</summary>
    private const long Three = 3;

    /// <summary>Second position counted from the end.</summary>
    private const long NegativeTwo = -2;

    /// <summary>Positive, negative, zero and extreme offsets have SQLite semantics.</summary>
    /// <param name="start">One based starting position.</param>
    /// <param name="count">Signed length.</param>
    /// <param name="expected">Expected substring.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1L, 3L, "abc")]
    [Arguments(2L, 99L, "bcdef")]
    [Arguments(0L, 3L, "ab")]
    [Arguments(0L, 0L, "")]
    [Arguments(0L, -3L, "")]
    [Arguments(4L, -2L, "bc")]
    [Arguments(4L, -99L, "abc")]
    [Arguments(-2L, 1L, "e")]
    [Arguments(-2L, -2L, "cd")]
    [Arguments(-8L, 4L, "ab")]
    [Arguments(-8L, 1L, "")]
    [Arguments(-8L, -4L, "")]
    [Arguments(99L, 2L, "")]
    [Arguments(99L, -95L, "def")]
    [Arguments(long.MaxValue, long.MinValue, "abcdef")]
    [Arguments(long.MinValue, long.MaxValue, "abcde")]
    [Arguments(long.MinValue, long.MinValue, "")]
    [Arguments(1L, long.MaxValue, "abcdef")]
    public async Task SignedOffsets(long start, long count, string expected)
    {
        await Assert.That(Evaluate("abcdef", start, count)).IsEqualTo(expected);
        byte[] bytes = [97, 98, 99, 100, 101, 102];
        var expectedBytes = System.Text.Encoding.ASCII.GetBytes(expected);
        var arrayResult = (byte[])Evaluate(bytes, start, count)!;
        var blobResult = (byte[])Evaluate(new Blob(bytes), start, count)!;
        await Assert.That(arrayResult.SequenceEqual(expectedBytes)).IsTrue();
        await Assert.That(blobResult.SequenceEqual(expectedBytes)).IsTrue();
    }

    /// <summary>Omitted lengths extend through the end, including positions before the source.</summary>
    /// <param name="start">Starting position.</param>
    /// <param name="expected">Expected substring.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2L, "bcdef")]
    [Arguments(-2L, "ef")]
    [Arguments(-99L, "abcdef")]
    [Arguments(0L, "abcdef")]
    [Arguments(-1_000_000_001L, "abcde")]
    [Arguments(long.MinValue, "")]
    public async Task OmittedLength(long start, string expected) =>
        await Assert.That(Evaluate("abcdef", start)).IsEqualTo(expected);

    /// <summary>Text positions count Unicode scalars rather than UTF-16 units.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnicodeAndZeroBytes()
    {
        await Assert.That(Evaluate("a😀é𝄞z", Two, Three)).IsEqualTo("😀é𝄞");
        await Assert.That(Evaluate("a😀é𝄞z", NegativeTwo, 1L)).IsEqualTo("𝄞");
        await Assert.That(Evaluate("a\0bc", Two, Three)).IsEqualTo(string.Empty);
        await Assert.That(Evaluate("a\0bc", -1L, 1L)).IsEqualTo("a");
        await Assert.That(Evaluate("\uD800a\uDC00", 1L, Three)).IsEqualTo("\uD800a\uDC00");
        await Assert.That(Evaluate(string.Empty, -1L, Two)).IsEqualTo(string.Empty);
        await Assert.That(Evaluate(Array.Empty<byte>(), 1L, Two)).IsNull();
        await Assert.That(Evaluate(new Blob([]), 0L, 0L)).IsNull();
    }

    /// <summary>Every null operand yields SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOperands()
    {
        await Assert.That(Evaluate(null, 1L, Two)).IsNull();
        await Assert.That(Evaluate("abc", null, Two)).IsNull();
        await Assert.That(Evaluate("abc", 1L, null)).IsNull();
        await Assert.That(Evaluate(null, 1L)).IsNull();
    }

    /// <summary>Unsupported types fail closed instead of coercing storage classes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedOperands()
    {
        object[] invalidValues = [1L, 1.5, true, 1, new object()];
        foreach (var value in invalidValues)
        {
            await Assert.That(() => Evaluate(value, 1L, Two)).Throws<InvalidDataException>();
            if (value is long)
            {
                continue;
            }

            await Assert.That(() => Evaluate("abc", value, Two)).Throws<InvalidDataException>();
            await Assert.That(() => Evaluate("abc", 1L, value)).Throws<InvalidDataException>();
        }

        await Assert.That(static () => Evaluate("abc", "1", Two)).Throws<InvalidDataException>();
        await Assert.That(static () => Evaluate("abc", 1L, "2")).Throws<InvalidDataException>();
    }

    /// <summary>Arity is rejected at binding rather than row evaluation.</summary>
    /// <param name="count">Invalid argument count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(4)]
    public async Task UnsupportedArity(int count) =>
        await Assert.That(() => SqliteGeneratedSlice.Bind(new Func<SqliteLogicalRow, object?>[count])).Throws<InvalidDataException>();

    /// <summary>Builds constant readers for a direct evaluator invocation.</summary>
    /// <param name="values">Function arguments.</param>
    /// <returns>The function result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Evaluate(params object?[] values)
    {
        var readers = new Func<SqliteLogicalRow, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            readers[index] = _ => value;
        }

        return SqliteGeneratedSlice.Bind(readers)(default);
    }
}
