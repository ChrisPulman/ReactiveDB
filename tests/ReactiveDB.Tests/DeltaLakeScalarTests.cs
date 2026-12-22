// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar Delta Lake partition values.</summary>
public sealed class DeltaLakeScalarTests
{
    /// <summary>Partitioned fixture file.</summary>
    private const string FilePath = "a.parquet";

    /// <summary>Delta binary schema type.</summary>
    private const string BinaryType = "binary";

    /// <summary>Reads lower-case boolean partition values as booleans.</summary>
    /// <param name="value">Serialized partition value.</param>
    /// <param name="expected">Expected boolean.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("true", true)]
    [Arguments("false", false)]
    public async Task ParsesBooleans(string value, bool expected)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync("boolean", value);
        var parsed = snapshot.GetPartitionValues(FilePath)["p"];
        await Assert.That(parsed).IsEqualTo(expected);
    }

    /// <summary>Rejects values that are not boolean literals.</summary>
    /// <param name="value">Invalid serialized partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("yes")]
    [Arguments("1")]
    public async Task RejectsInvalidBooleans(string value) =>
        await Assert.That(async () => await DeltaLakeFixture.LoadAsync("boolean", value)).Throws<FormatException>();

    /// <summary>Preserves escaped characters and Unicode in string partitions.</summary>
    /// <param name="value">String partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("quote\" slash\\ newline\n")]
    [Arguments("café 東京 😀")]
    public async Task PreservesStrings(string value)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync("string", value);
        var parsed = snapshot.GetPartitionValues(FilePath)["p"];
        await Assert.That(parsed).IsEqualTo(value);
    }

    /// <summary>Reads every byte value, including NUL and JSON-escaped controls.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ParsesAllBinaryByteValues()
    {
        var expected = new byte[byte.MaxValue + 1];
        for (var i = 0; i < expected.Length; i++)
        {
            expected[i] = (byte)i;
        }

        var value = System.Text.Encoding.Latin1.GetString(expected);
        var snapshot = await DeltaLakeFixture.LoadAsync(BinaryType, value);
        var parsed = snapshot.GetPartitionValues(FilePath)["p"];
        await Assert.That(parsed is byte[]).IsTrue();
        await Assert.That(((byte[])parsed!).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects binary characters outside the byte range.</summary>
    /// <param name="value">Invalid binary partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("\u0100")]
    [Arguments("A東京")]
    [Arguments("😀")]
    public async Task RejectsNonByteBinaryCharacters(string value) =>
        await Assert.That(async () => await DeltaLakeFixture.LoadAsync(BinaryType, value)).Throws<FormatException>();

    /// <summary>Maps null and empty partition values to null for supported types.</summary>
    /// <param name="type">Delta schema type.</param>
    /// <param name="value">Null or empty partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("string", null)]
    [Arguments("string", "")]
    [Arguments(BinaryType, null)]
    [Arguments(BinaryType, "")]
    [Arguments("boolean", null)]
    [Arguments("boolean", "")]
    [Arguments("byte", null)]
    [Arguments("byte", "")]
    [Arguments("short", null)]
    [Arguments("short", "")]
    [Arguments("integer", null)]
    [Arguments("integer", "")]
    [Arguments("long", null)]
    [Arguments("long", "")]
    [Arguments("float", null)]
    [Arguments("float", "")]
    [Arguments("double", null)]
    [Arguments("double", "")]
    [Arguments("decimal(10,2)", null)]
    [Arguments("decimal(10,2)", "")]
    [Arguments("date", null)]
    [Arguments("date", "")]
    [Arguments("timestamp", null)]
    [Arguments("timestamp", "")]
    public async Task NullAndEmptyValuesBecomeNull(string type, string? value)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
        var parsed = snapshot.GetPartitionValues(FilePath)["p"];
        await Assert.That(parsed).IsNull();
    }

    /// <summary>Rejects unsupported partition types.</summary>
    /// <param name="type">Unsupported Delta schema type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("interval")]
    [Arguments("timestamp_ntz")]
    public async Task RejectsUnsupportedTypes(string type) =>
        await Assert.That(async () => await DeltaLakeFixture.LoadAsync(type, "value")).Throws<NotSupportedException>();
}
