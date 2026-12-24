// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Direct checks of SQLite scalar-aware generated text trimming.</summary>
public sealed class SqliteGeneratedTrimTests
{
    /// <summary>Reads the text operand.</summary>
    private static readonly Func<SqliteLogicalRow, object?> Text = static row => row.Values[0];

    /// <summary>Reads the character set.</summary>
    private static readonly Func<SqliteLogicalRow, object?> Characters = static row => row.Values[1];

    /// <summary>Default trimming removes ASCII spaces only and honors the selected end.</summary>
    /// <param name="function">Function name.</param>
    /// <param name="text">Input text.</param>
    /// <param name="expected">SQLite result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("trim", "  a  ", "a")]
    [Arguments("ltrim", "  a  ", "a  ")]
    [Arguments("rtrim", "  a  ", "  a")]
    [Arguments("trim", "", "")]
    [Arguments("ltrim", "", "")]
    [Arguments("rtrim", "", "")]
    [Arguments("trim", "   ", "")]
    [Arguments("ltrim", "   ", "")]
    [Arguments("rtrim", "   ", "")]
    [Arguments("trim", " \t\r\n\u00a0 ", "\t\r\n\u00a0")]
    [Arguments("trim", "a b", "a b")]
    public async Task DefaultSpace(string function, string text, string expected) =>
        await Assert.That(SqliteGeneratedTrim.Bind(function, [Text])(new(0, [text]))).IsEqualTo((object)expected);

    /// <summary>Explicit sets contain independent scalar values, including supplementary characters, up to the first NUL.</summary>
    /// <param name="function">Function name.</param>
    /// <param name="text">Input text.</param>
    /// <param name="characters">Set of removable scalars.</param>
    /// <param name="expected">SQLite result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("trim", "abbaXbaba", "ab", "X")]
    [Arguments("ltrim", "abbaXbaba", "ab", "Xbaba")]
    [Arguments("rtrim", "abbaXbaba", "ab", "abbaX")]
    [Arguments("trim", "  a  ", "", "  a  ")]
    [Arguments("trim", "", "abc", "")]
    [Arguments("trim", "abc", "abc", "")]
    [Arguments("rtrim", "abc", "abc", "")]
    [Arguments("ltrim", "abc", "abc", "")]
    [Arguments("trim", "😀😁X😁😀", "😀😁😀", "X")]
    [Arguments("ltrim", "😀X😀", "😀", "X😀")]
    [Arguments("rtrim", "😀X😀", "😀", "😀X")]
    [Arguments("trim", "😁X😁", "😀", "😁X😁")]
    [Arguments("trim", "éXé", "é", "X")]
    [Arguments("trim", "e\u0301Xe\u0301", "é", "e\u0301Xe\u0301")]
    [Arguments("trim", "\0X\0", "\0", "\0X\0")]
    [Arguments("trim", "axxa", "\0a", "axxa")]
    [Arguments("trim", "axxa", "a\0", "xx")]
    [Arguments("trim", " X\0Y ", " ", "X\0Y")]
    [Arguments("trim", "AXA", "a", "AXA")]
    public async Task ExplicitScalarSet(string function, string text, string characters, string expected) =>
        await Assert.That(SqliteGeneratedTrim.Bind(function, [Text, Characters])(new(0, [text, characters]))).IsEqualTo((object)expected);

    /// <summary>Both null positions propagate SQL NULL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nulls()
    {
        var unary = SqliteGeneratedTrim.Bind("trim", [Text]);
        var binary = SqliteGeneratedTrim.Bind("trim", [Text, Characters]);
        await Assert.That(unary(new(0, [null]))).IsNull();
        await Assert.That(binary(new(0, [null, " "]))).IsNull();
        await Assert.That(binary(new(0, ["text", null]))).IsNull();
        await Assert.That(binary(new(0, [null, null]))).IsNull();
    }

    /// <summary>Unknown names and invalid arities fail during binding.</summary>
    /// <param name="function">Invalid function or valid function with invalid arity.</param>
    /// <param name="count">Argument count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("unknown", 1)]
    [Arguments("TRIM", 1)]
    [Arguments("trim", 0)]
    [Arguments("trim", 3)]
    [Arguments("ltrim", 0)]
    [Arguments("rtrim", 3)]
    public async Task InvalidBinding(string function, int count)
    {
        var arguments = new Func<SqliteLogicalRow, object?>[count];
        Array.Fill(arguments, Text);
        await Assert.That(() => SqliteGeneratedTrim.Bind(function, arguments)).Throws<InvalidDataException>();
    }

    /// <summary>Non-text storage classes fail in either operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidStorage()
    {
        object[] invalid = [1L, 1D, new byte[] { 1 }, new Blob([1]), true];
        var unary = SqliteGeneratedTrim.Bind("trim", [Text]);
        var binary = SqliteGeneratedTrim.Bind("trim", [Text, Characters]);
        foreach (var value in invalid)
        {
            await Assert.That(() => unary(new(0, [value]))).Throws<InvalidDataException>();
            await Assert.That(() => binary(new(0, ["text", value]))).Throws<InvalidDataException>();
        }
    }

    /// <summary>Readers are evaluated once per row so sets and input can change between rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsEachArgumentOnce()
    {
        const int expectedCalls = 2;
        var textCalls = 0;
        var setCalls = 0;
        object? ReadText(SqliteLogicalRow row)
        {
            textCalls++;
            return Text(row);
        }

        object? ReadSet(SqliteLogicalRow row)
        {
            setCalls++;
            return Characters(row);
        }

        var trim = SqliteGeneratedTrim.Bind("trim", [ReadText, ReadSet]);
        await Assert.That(trim(new(0, ["axa", "a"]))).IsEqualTo((object)"x");
        await Assert.That(trim(new(0, ["bxb", "b"]))).IsEqualTo((object)"x");
        await Assert.That(textCalls).IsEqualTo(expectedCalls);
        await Assert.That(setCalls).IsEqualTo(expectedCalls);
    }
}
