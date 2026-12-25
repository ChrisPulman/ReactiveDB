// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite text and binary key evaluation, type errors and output limits.</summary>
public sealed class SqliteGeneratedSearchTests
{
    /// <summary>Offset of the replacement argument.</summary>
    private const int Third = 2;

    /// <summary>Text positions count scalars and binary positions count bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchPositions()
    {
        const long afterZero = 4;
        const long second = 2;
        var search = SqliteGeneratedFunctions.Bind("InStr", [static row => row.Values[0], static row => row.Values[1]]);
        await Assert.That(search(new(0, ["😀a\0b", "b"]))).IsEqualTo((object)afterZero);
        await Assert.That(search(new(0, ["abc", "A"]))).IsEqualTo((object)0L);
        await Assert.That(search(new(0, [string.Empty, string.Empty]))).IsEqualTo((object)1L);
        await Assert.That(search(new(0, [new Blob([1, 0, 1]), new byte[] { 0, 1 }]))).IsEqualTo((object)second);
        await Assert.That(search(new(0, [new byte[] { 0 }, new Blob([1])]))).IsEqualTo((object)0L);
        await Assert.That(search(new(0, [null, "a"]))).IsNull();
        await Assert.That(search(new(0, ["a", null]))).IsNull();
        await Assert.That(() => search(new(0, ["a", new Blob([])]))).Throws<InvalidDataException>();
    }

    /// <summary>Replacement preserves case, embedded zeros and nonoverlapping matches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplaceText()
    {
        var replace = SqliteGeneratedFunctions.Bind("replace", [static row => row.Values[0], static row => row.Values[1], static row => row.Values[Third]]);
        await Assert.That(replace(new(0, ["aaaA\0aa", "aa", "😀"]))).IsEqualTo((object)"😀aA\0😀");
        await Assert.That(replace(new(0, ["abc", string.Empty, "x"]))).IsEqualTo((object)"abc");
        await Assert.That(replace(new(0, ["abc", string.Empty, null]))).IsEqualTo((object)"abc");
        await Assert.That(replace(new(0, ["abc", "\0a", "x"]))).IsEqualTo((object)"abc");
        await Assert.That(replace(new(0, [null, string.Empty, "x"]))).IsNull();
        await Assert.That(replace(new(0, ["a", null, "x"]))).IsNull();
        await Assert.That(replace(new(0, ["a", "a", null]))).IsNull();
        await Assert.That(() => replace(new(0, [1L, string.Empty, "a"]))).Throws<InvalidDataException>();
        await Assert.That(() => replace(new(0, ["a", 1L, "a"]))).Throws<InvalidDataException>();
        await Assert.That(() => replace(new(0, ["a", "a", 1L]))).Throws<InvalidDataException>();
        const int width = 1025;
        var repeated = new string('x', width);
        await Assert.That(() => replace(new(0, [repeated, "x", repeated]))).Throws<InvalidOperationException>();
    }

    /// <summary>Exercises nested virtual keys through the shared expression dispatcher.</summary>
    /// <param name="name">SQLite spelling.</param>
    /// <param name="expected">Expected normalized key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("trim", "a")]
    [Arguments("ltrim", "a ")]
    [Arguments("rtrim", " a")]
    public async Task NestedKeys(string name, string expected)
    {
        var trim = SqliteGeneratedFunctions.Bind(name, [static row => row.Values[0]]);
        var slice = SqliteGeneratedFunctions.Bind("substr", [trim, static _ => 1L]);
        var alias = SqliteGeneratedFunctions.Bind("substring", [slice, static _ => 1L]);
        await Assert.That(alias(new(0, [" a "]))).IsEqualTo((object)expected);
    }

    /// <summary>Hexadecimal conversion is uppercase and bounded before allocation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryHex()
    {
        const int digitsPerByte = 2;
        await Assert.That(static () => SqliteGeneratedSearch.Bind("unknown", [])).Throws<InvalidDataException>();
        var encode = SqliteGeneratedFunctions.Bind("HEX", [static row => row.Values[0]]);
        await Assert.That(encode(new(0, [new Blob([0x00, 0xab, 0xff])]))).IsEqualTo((object)"00ABFF");
        await Assert.That(encode(new(0, [null]))).IsEqualTo((object)string.Empty);
        var bytes = new byte[(SqliteGeneratedMath.MaximumTextLength / digitsPerByte) + 1];
        await Assert.That(() => encode(new(0, [bytes]))).Throws<InvalidOperationException>();
        await Assert.That(static () => SqliteGeneratedFunctions.Bind("hex", [])).Throws<InvalidDataException>();
        await Assert.That(static () => SqliteGeneratedFunctions.Bind("replace", [])).Throws<InvalidDataException>();
        await Assert.That(static () => SqliteGeneratedFunctions.Bind("instr", [])).Throws<InvalidDataException>();
    }
}
