// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks managed dictionary export of byte views and mixed variadic layouts.</summary>
public sealed class ArrowByteViewDictionaryTests
{
    /// <summary>Dictionary encoded view column.</summary>
    private const string EncodedColumn = "encoded";

    /// <summary>Ordinary view column following dictionary indices.</summary>
    private const string PlainColumn = "plain";

    /// <summary>Long value requiring an external view buffer.</summary>
    private const string LongValue = "dictionary value longer than twelve bytes 雪";

    /// <summary>Distinct external value belonging to the ordinary view.</summary>
    private const string PlainValue = "ordinary view has its own external buffer";

    /// <summary>Number of rows including repeated, empty and null values.</summary>
    private const int RowCount = 5;

    /// <summary>Round trips dictionary values while assigning variadic counts only to ordinary views.</summary>
    /// <param name="binary">Whether the dictionary contains binary views.</param>
    /// <param name="mixed">Whether an ordinary UTF-8 view follows the dictionary column.</param>
    /// <param name="file">Whether to export file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, false)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    [Arguments(true, true, true)]
    public async Task RoundTripsManagedDictionaryViews(bool binary, bool mixed, bool file)
    {
        var schema = new Dictionary<string, ArrowNestedType> { [EncodedColumn] = binary ? ArrowNestedType.BinaryView() : ArrowNestedType.Utf8View() };
        if (mixed)
        {
            schema.Add(PlainColumn, ArrowNestedType.Utf8View());
        }

        string?[] values = [LongValue, null, string.Empty, "short", LongValue];
        var rows = CreateRows(values, binary, mixed);

        await using var input = new MemoryStream();
        await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, input, CancellationToken.None);
        input.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        var encoding = new ArrowDictionaryEncoding([EncodedColumn]);
        await using var output = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteDictionaryFileAsync(batch, encoding, output, CancellationToken.None)
            : await ArrowIpc.WriteDictionaryStreamAsync(batch, encoding, output, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RowCount);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(output, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        for (var row = 0; row < RowCount; row++)
        {
            if (binary && values[row] is { } text)
            {
                await Assert.That(((byte[])actual[row][EncodedColumn]!).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(text))).IsTrue();
            }
            else
            {
                await Assert.That(actual[row][EncodedColumn]).IsEqualTo(values[row]);
            }

            if (mixed)
            {
                await Assert.That(actual[row][PlainColumn]).IsEqualTo(PlainValue);
            }
        }
    }

    /// <summary>Creates source rows without changing their ordered view columns.</summary>
    /// <param name="values">Dictionary values.</param>
    /// <param name="binary">Whether to encode binary values.</param>
    /// <param name="mixed">Whether to append the ordinary view column.</param>
    /// <returns>The source rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows(string?[] values, bool binary, bool mixed)
    {
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            var row = new Dictionary<string, object?> { [EncodedColumn] = binary && value is not null ? System.Text.Encoding.UTF8.GetBytes(value) : value };
            if (mixed)
            {
                row.Add(PlainColumn, PlainValue);
            }

            rows[index] = row;
        }

        return rows;
    }
}
