// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks typed multi-stripe ORC export in the Native AOT smoke application.</summary>
internal static class OrcExportChecks
{
    /// <summary>Rows per stripe, forcing a partial final stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Expected number of stripes.</summary>
    private const int StripeCount = 2;

    /// <summary>Exact decimal scale.</summary>
    private const int DecimalScale = 2;

    /// <summary>Exact decimal precision.</summary>
    private const int DecimalPrecision = 8;

    /// <summary>Fixture calendar year.</summary>
    private const int CalendarYear = 1969;

    /// <summary>Fixture signed decimal coefficient.</summary>
    private const int Coefficient = -125;

    /// <summary>Fixture timestamp fraction in nanoseconds.</summary>
    private const int Fraction = 100;

    /// <summary>Identifier in the final partial stripe.</summary>
    private const int FinalId = 3;

    /// <summary>Small compression blocks exercise multiple framed blocks.</summary>
    private const int BlockSize = 1024;

    /// <summary>Compressible text crossing block boundaries.</summary>
    private const int TextLength = 4096;

    /// <summary>Exports primitives, exact calendar values and a fully null row.</summary>
    /// <returns>Whether metadata and decoded values match the typed fixture.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        OrcColumn[] columns =
        [
            new("id", OrcColumnKind.Int), new("text", OrcColumnKind.String), new("flag", OrcColumnKind.Boolean),
            new("bytes", OrcColumnKind.Binary), new("day", OrcColumnKind.Date),
            new("amount", OrcColumnKind.Decimal) { Precision = DecimalPrecision, Scale = DecimalScale },
            new("stamp", OrcColumnKind.TimestampInstant),
        ];
        object?[][] expected =
        [
            [1, $"ORC 😀{new string('x', TextLength)}", true, new byte[] { 0, byte.MaxValue }, new DateOnly(CalendarYear, 1, 1),
                new OrcDecimal(Coefficient, DecimalScale), new OrcTimestamp(-1, Fraction, true, null)],
            [null, null, null, null, null, null, null],
            [FinalId, string.Empty, false, Array.Empty<byte>(), new DateOnly(CalendarYear + 1, 1, 1), new OrcDecimal(0, DecimalScale), new OrcTimestamp(0, 0, true, null)],
        ];
        OrcCompression[] codecs = [OrcCompression.None, OrcCompression.Zlib, OrcCompression.Snappy, OrcCompression.Lzo, OrcCompression.Lz4, OrcCompression.Zstandard];
        foreach (var codec in codecs)
        {
            if (!await VerifyCodecAsync(columns, expected, codec).ConfigureAwait(false))
            {
                return false;
            }
        }

        return await VerifyNestedAsync().ConfigureAwait(false);
    }

    /// <summary>Round-trips nested collection and union values in a structure.</summary>
    /// <returns>Whether nested values retain their shapes and contents.</returns>
    private static async Task<bool> VerifyNestedAsync()
    {
        const string items = "items";
        const string lookup = "lookup";
        const string choice = "choice";
        OrcColumn[] columns =
        [
            new("nested", OrcColumnKind.Struct)
            {
                Children =
                [
                    new(items, OrcColumnKind.List) { Children = [new("item", OrcColumnKind.Int)] },
                    new(lookup, OrcColumnKind.Map) { Children = [new("key", OrcColumnKind.String), new("value", OrcColumnKind.Int)] },
                    new(choice, OrcColumnKind.Union) { Children = [new("number", OrcColumnKind.Int), new("text", OrcColumnKind.String)] },
                ],
            },
        ];
        object?[][] expected =
        [
            [new Dictionary<string, object?>
            {
                [items] = new object?[] { 1, null, FinalId },
                [lookup] = new Dictionary<object, object?> { ["one"] = 1, ["missing"] = null },
                [choice] = new OrcUnion(1, "nested"),
            }],
            [null],
            [new Dictionary<string, object?> { [items] = Array.Empty<object?>(), [lookup] = new Dictionary<object, object?>(), [choice] = new OrcUnion(0, FinalId) }],
        ];
        return await VerifyCodecAsync(columns, expected, OrcCompression.None).ConfigureAwait(false);
    }

    /// <summary>Checks one compression mode through writer metadata and full typed readback.</summary>
    /// <param name="columns">Declared columns.</param>
    /// <param name="expected">Expected rows.</param>
    /// <param name="codec">Compression mode.</param>
    /// <returns>Whether the exported file preserves the fixture.</returns>
    private static async Task<bool> VerifyCodecAsync(OrcColumn[] columns, object?[][] expected, OrcCompression codec)
    {
        await using var stream = new MemoryStream();
        var options = new OrcWriteOptions { Compression = codec, BlockSize = BlockSize, StripeRows = StripeRows };
        await OrcFile.WriteAsync(stream, columns, Rows(expected), options, CancellationToken.None).ConfigureAwait(false);
        if (!stream.CanWrite)
        {
            return false;
        }

        stream.Position = 0;
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        if (metadata.RowCount != (ulong)expected.Length || metadata.Stripes.Count != StripeCount)
        {
            return false;
        }

        stream.Position = 0;
        var index = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (index >= expected.Length || row.Count != columns.Length || !Matches(row, columns, expected[index]))
            {
                return false;
            }

            index++;
        }

        return index == expected.Length && stream.CanRead;
    }

    /// <summary>Checks opaque binary contents and exact scalar carrier types.</summary>
    /// <param name="row">Decoded row.</param>
    /// <param name="columns">Declared column order.</param>
    /// <param name="expected">Expected scalar values.</param>
    /// <returns>Whether every typed cell agrees.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row, OrcColumn[] columns, object?[] expected)
    {
        for (var index = 0; index < columns.Length; index++)
        {
            if (!row.TryGetValue(columns[index].Name, out var actual))
            {
                return false;
            }

            if (!MatchesValue(actual, expected[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares scalar and nested reader values, including their exact carrier types.</summary>
    /// <param name="actual">Decoded value.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Whether the values match recursively.</returns>
    private static bool MatchesValue(object? actual, object? expected) => expected switch
    {
        byte[] bytes => actual is byte[] decoded && decoded.AsSpan().SequenceEqual(bytes),
        object?[] items => actual is object?[] decoded && MatchesItems(decoded, items),
        Dictionary<string, object?> fields => actual is Dictionary<string, object?> decoded && MatchesEntries(decoded, fields),
        Dictionary<object, object?> map => actual is Dictionary<object, object?> decoded && MatchesEntries(decoded, map),
        OrcUnion union => actual is OrcUnion decoded && decoded.Tag == union.Tag && MatchesValue(decoded.Value, union.Value),
        _ => Equals(actual, expected),
    };

    /// <summary>Compares a decoded list element by element.</summary>
    /// <param name="actual">Decoded items.</param>
    /// <param name="expected">Expected items.</param>
    /// <returns>Whether all elements match.</returns>
    private static bool MatchesItems(object?[] actual, object?[] expected)
    {
        if (actual.Length != expected.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            if (!MatchesValue(actual[index], expected[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares structure fields or map entries by key.</summary>
    /// <typeparam name="TKey">Dictionary key type.</typeparam>
    /// <param name="actual">Decoded entries.</param>
    /// <param name="expected">Expected entries.</param>
    /// <returns>Whether all entries match.</returns>
    private static bool MatchesEntries<TKey>(Dictionary<TKey, object?> actual, Dictionary<TKey, object?> expected)
        where TKey : notnull
    {
        if (actual.Count != expected.Count)
        {
            return false;
        }

        foreach (var entry in expected)
        {
            if (!actual.TryGetValue(entry.Key, out var value) || !MatchesValue(value, entry.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Streams fixture rows without provider or engine dependencies.</summary>
    /// <param name="rows">Typed fixture rows.</param>
    /// <returns>Asynchronous export input.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object?[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
#endif
