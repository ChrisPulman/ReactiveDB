// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks primitive writer round trips and exact CLR type validation.</summary>
public sealed class AvroPrimitiveWriterTests
{
    /// <summary>Text Length.</summary>
    private const int TextLength = 100_000;

    /// <summary>Value Name.</summary>
    private const string ValueName = "value";

    /// <summary>Binary sample.</summary>
    private static readonly byte[] SampleBytes = [byte.MinValue, byte.MaxValue];

    /// <summary>Round trips primitive boundaries with each supported codec.</summary>
    /// <param name="deflate">Whether to compress the block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsPrimitives(bool deflate)
    {
        await RoundTrip("null", null, deflate);
        await RoundTrip("boolean", false, deflate);
        await RoundTrip("boolean", true, deflate);
        foreach (var value in new[] { int.MinValue, 0, int.MaxValue })
        {
            await RoundTrip("int", value, deflate);
        }

        foreach (var value in new[] { long.MinValue, 0L, long.MaxValue })
        {
            await RoundTrip("long", value, deflate);
        }

        foreach (var value in new[] { float.MinValue, float.MaxValue, float.Epsilon, float.NegativeInfinity, float.PositiveInfinity, float.NaN })
        {
            await RoundTrip("float", value, deflate);
        }

        foreach (var value in new[] { double.MinValue, double.MaxValue, double.Epsilon, double.NegativeInfinity, double.PositiveInfinity, double.NaN })
        {
            await RoundTrip("double", value, deflate);
        }

        await RoundTrip("bytes", Array.Empty<byte>(), deflate);
        await RoundTrip("bytes", SampleBytes, deflate);
        await RoundTrip("string", string.Empty, deflate);
        await RoundTrip("string", $"{new string('界', TextLength)}😀", deflate);
    }

    /// <summary>Rejects a value of the wrong CLR type for every primitive.</summary>
    /// <param name="type">The schema primitive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("boolean")]
    [Arguments("int")]
    [Arguments("long")]
    [Arguments("float")]
    [Arguments("double")]
    [Arguments("bytes")]
    [Arguments("string")]
    public async Task RejectsWrongClrType(string type)
    {
        object value = type switch
        {
            "int" => 1L,
            "long" => 1,
            "float" => 1D,
            "double" => 1F,
            "string" => new byte[] { 1 },
            _ => "wrong",
        };
        await using var output = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(output, Schema(type), Records(value))).Throws<InvalidDataException>();
    }

    /// <summary>Writes and reads one primitive value.</summary>
    /// <param name="type">Schema primitive.</param>
    /// <param name="value">Value to encode.</param>
    /// <param name="deflate">Whether to compress the block.</param>
    /// <returns>Test completion.</returns>
    private static async Task RoundTrip(string type, object? value, bool deflate)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema(type), Records(value), deflate);
        output.Position = 0;
        var row = await AvroFile.ReadAsync(output).SingleAsync();
        if (value is byte[] bytes)
        {
            await Assert.That(Convert.ToHexString((byte[])row[ValueName]!)).IsEqualTo(Convert.ToHexString(bytes));
        }
        else
        {
            await Assert.That(row[ValueName]).IsEqualTo(value);
        }
    }

    /// <summary>Creates the single-field record schema.</summary>
    /// <param name="type">Schema primitive.</param>
    /// <returns>The schema JSON.</returns>
    private static string Schema(string type) => $"{{\"type\":\"record\",\"name\":\"primitive\",\"fields\":[{{\"name\":\"value\",\"type\":\"{type}\"}}]}}";

    /// <summary>Creates a single asynchronous record.</summary>
    /// <param name="value">The field value.</param>
    /// <returns>The record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(object? value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [ValueName] = value };
    }
}
