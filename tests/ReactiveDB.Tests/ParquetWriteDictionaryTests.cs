// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks opt-in string dictionary pages.</summary>
public sealed class ParquetWriteDictionaryTests
{
    /// <summary>Test constant 2.</summary>
    private const int Value2 = 2;

    /// <summary>Test constant 3.</summary>
    private const int Value3 = 3;

    /// <summary>Test constant 4.</summary>
    private const int Value4 = 4;

    /// <summary>Test constant 5.</summary>
    private const int Value5 = 5;

    /// <summary>Test constant 7.</summary>
    private const int Value7 = 7;

    /// <summary>Test constant 8.</summary>
    private const int Value8 = 8;

    /// <summary>Test constant 17.</summary>
    private const int Value17 = 17;

    /// <summary>Test constant 1100.</summary>
    private const int Value1100 = 1100;

    /// <summary>Checks dictionary wire identifiers and round trips across row groups and codecs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrips()
    {
        foreach (var codec in Enum.GetValues<ParquetCompression>())
        {
            foreach (var checksums in new[] { false, true })
            {
                foreach (var distinct in new[] { 0, 1, Value3, Value17, Value1100 })
                {
                    await Check(codec, checksums, distinct);
                }
            }
        }
    }

    /// <summary>Checks one encoding configuration.</summary>
    /// <param name="codec">Page codec.</param>
    /// <param name="checksums">Whether to emit checksums.</param>
    /// <param name="distinct">Dictionary size.</param>
    /// <returns>Test completion.</returns>
    private static async Task Check(ParquetCompression codec, bool checksums, int distinct)
    {
        await using var output = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["x"] = typeof(string), ["n"] = typeof(int) };
        await Parquet.WriteAsync(Rows(distinct), schema, output, codec, checksums, true, CancellationToken.None);
        var bytes = output.ToArray();
        var offset = Value4;
        var header = ParquetCompact.Read(bytes, ref offset);
        await Assert.That(Convert.ToInt32(header[1])).IsEqualTo(distinct is 0 or Value1100 ? 0 : Value2);
        if (distinct is not (0 or Value1100))
        {
            var dictionaryHeader = (Dictionary<int, object>)header[Value7];
            await Assert.That(Convert.ToInt32(dictionaryHeader[Value2])).IsEqualTo(0);
            offset += Convert.ToInt32(header[Value3]);
            var data = ParquetCompact.Read(bytes, ref offset);
            var dataHeader = (Dictionary<int, object>)data[Value5];
            await Assert.That(Convert.ToInt32(dataHeader[Value2])).IsEqualTo(Value8);
        }

        output.Position = 0;
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(output, CancellationToken.None))
        {
            await Assert.That(row["x"]).IsEqualTo(distinct == 0 || count % Value5 == 0 ? null : (count % distinct).ToString(System.Globalization.CultureInfo.InvariantCulture));
            count++;
        }

        await Assert.That(count).IsEqualTo(Value1100);
    }

    /// <summary>Produces rows with nulls and a configurable dictionary size.</summary>
    /// <param name="distinct">Number of distinct values.</param>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(int distinct)
    {
        await Task.CompletedTask;
        for (var i = 0; i < Value1100; i++)
        {
            yield return new Dictionary<string, object?> { ["x"] = distinct == 0 || i % Value5 == 0 ? null : (i % distinct).ToString(System.Globalization.CultureInfo.InvariantCulture), ["n"] = i };
        }
    }
}
