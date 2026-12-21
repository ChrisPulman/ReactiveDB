// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the supported SQLite generated expression functions.</summary>
public sealed class SqliteGeneratedFunctionTests
{
    /// <summary>First fallback sample.</summary>
    private const string FirstText = "first";

    /// <summary>Second fallback sample.</summary>
    private const string SecondText = "second";

    /// <summary>Integer sample for absolute values.</summary>
    private const long IntegerMagnitude = 17L;

    /// <summary>Real sample for absolute values.</summary>
    private const double RealMagnitude = 2.5D;

    /// <summary>Reads the first input value of a logical row.</summary>
    private static readonly Func<SqliteLogicalRow, object?> First = static row => row.Values[0];

    /// <summary>Reads the second input value of a logical row.</summary>
    private static readonly Func<SqliteLogicalRow, object?> Second = static row => row.Values[1];

    /// <summary>ABS preserves integer and real categories and propagates null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AbsoluteValues()
    {
        var function = SqliteGeneratedFunctions.Bind("AbS", [First]);
        await Assert.That(function(new(0, [-IntegerMagnitude]))).IsEqualTo((object)IntegerMagnitude);
        await Assert.That(function(new(0, [IntegerMagnitude]))).IsEqualTo((object)IntegerMagnitude);
        await Assert.That(function(new(0, [-RealMagnitude]))).IsEqualTo((object)RealMagnitude);
        await Assert.That(function(new(0, [null]))).IsNull();
        await Assert.That(() => function(new(0, [long.MinValue]))).Throws<InvalidDataException>();
        await Assert.That(() => function(new(0, ["17"]))).Throws<InvalidDataException>();
    }

    /// <summary>LENGTH counts Unicode scalar values up to a null character and counts binary bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LengthCountsCharactersAndBytes()
    {
        var function = SqliteGeneratedFunctions.Bind("LeNgTh", [First]);
        const long characterCount = 3;
        const long byteCount = 4;
        await Assert.That(function(new(0, ["a😀é\0ignored"]))).IsEqualTo((object)characterCount);
        await Assert.That(function(new(0, [string.Empty]))).IsEqualTo((object)0L);
        await Assert.That(function(new(0, [new byte[] { 0, 1, 0, 1 }]))).IsEqualTo((object)byteCount);
        await Assert.That(function(new(0, [new Blob([0, 1, 0, 1])]))).IsEqualTo((object)byteCount);
        await Assert.That(function(new(0, [null]))).IsNull();
        await Assert.That(() => function(new(0, [IntegerMagnitude]))).Throws<InvalidDataException>();
    }

    /// <summary>Case conversion changes ASCII only and leaves other Unicode unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AsciiCaseConversion()
    {
        var upper = SqliteGeneratedFunctions.Bind("UPPER", [First]);
        var lower = SqliteGeneratedFunctions.Bind("lower", [First]);
        var row = new SqliteLogicalRow(0, ["aZ éÉ ß"]);
        await Assert.That(upper(row)).IsEqualTo((object)"AZ éÉ ß");
        await Assert.That(lower(row)).IsEqualTo((object)"az éÉ ß");
        await Assert.That(upper(new(0, [null]))).IsNull();
        await Assert.That(lower(new(0, [null]))).IsNull();
        await Assert.That(() => upper(new(0, [IntegerMagnitude]))).Throws<InvalidDataException>();
        await Assert.That(() => lower(new(0, [IntegerMagnitude]))).Throws<InvalidDataException>();
    }

    /// <summary>COALESCE and IFNULL stop at the first non-null value and evaluate fallback expressions as needed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullFallbacksAreLazy()
    {
        var calls = 0;
        object? Fallback(SqliteLogicalRow row)
        {
            calls++;
            return row.Values[1];
        }

        var coalesce = SqliteGeneratedFunctions.Bind("COALESCE", [First, Second, Fallback]);
        var ifnull = SqliteGeneratedFunctions.Bind("IfNuLl", [First, Fallback]);
        await Assert.That(coalesce(new(0, [FirstText, SecondText]))).IsEqualTo((object)FirstText);
        await Assert.That(ifnull(new(0, [FirstText, SecondText]))).IsEqualTo((object)FirstText);
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(coalesce(new(0, [null, SecondText]))).IsEqualTo((object)SecondText);
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(ifnull(new(0, [null, SecondText]))).IsEqualTo((object)SecondText);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(coalesce(new(0, [null, null]))).IsNull();
        await Assert.That(ifnull(new(0, [null, null]))).IsNull();
        const int finalCalls = 3;
        await Assert.That(calls).IsEqualTo(finalCalls);
    }

    /// <summary>Unsupported names and argument counts fail during binding.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="count">Number of argument expressions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("unknown", 1)]
    [Arguments("abs", 0)]
    [Arguments("abs", 2)]
    [Arguments("length", 0)]
    [Arguments("upper", 2)]
    [Arguments("lower", 0)]
    [Arguments("coalesce", 1)]
    [Arguments("ifnull", 1)]
    [Arguments("ifnull", 3)]
    public async Task InvalidBinding(string name, int count)
    {
        var arguments = new Func<SqliteLogicalRow, object?>[count];
        Array.Fill(arguments, First);
        await Assert.That(() => SqliteGeneratedFunctions.Bind(name, arguments)).Throws<InvalidDataException>();
    }
}
