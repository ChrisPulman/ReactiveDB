// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dictionary text and null alignment in projected ORC batch row slices.</summary>
public sealed class OrcBatchDictionaryTests
{
    /// <summary>ORC structure type.</summary>
    private const int StructKind = 12;

    /// <summary>ORC string type.</summary>
    private const int StringKind = 7;

    /// <summary>The row count.</summary>
    private const int Four = 4;

    /// <summary>The dictionary entry count and length stream kind.</summary>
    private const int Two = 2;

    /// <summary>The dictionary bytes stream kind.</summary>
    private const int Three = 3;

    /// <summary>Dictionary indexes remain aligned when skipped rows include present and null values.</summary>
    /// <param name="offset">First logical row to return.</param>
    /// <param name="limit">Maximum returned row count.</param>
    /// <param name="expected">Rendered projected values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, 4L, "red,_,blue,red")]
    [Arguments(1L, 2L, "_,blue")]
    [Arguments(2L, 2L, "blue,red")]
    [Arguments(3L, 1L, "red")]
    [Arguments(4L, 1L, "")]
    public async Task ProjectedDictionarySlices(long offset, long limit, string expected)
    {
        await using var stream = Fixture();
        var options = new OrcReadOptions { Columns = ["v"], Offset = offset, Limit = limit };
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        var values = new List<string>();
        var next = (ulong)offset;
        foreach (var batch in batches)
        {
            await Assert.That(batch.Offset).IsEqualTo(next);
            var column = batch.GetColumn(0).ToArray();
            await Assert.That(column.Length).IsEqualTo(batch.RowCount);
            foreach (var value in column)
            {
                if (value is not null)
                {
                    await Assert.That(value).IsTypeOf<string>();
                }

                values.Add(value is string text ? text : "_");
            }

            next += (ulong)batch.RowCount;
        }

        await Assert.That(string.Join(',', values)).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds logical dictionary values red, null, blue, red with a separate unselected numeric column.</summary>
    /// <returns>The independently encoded ORC file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        Four,
        [(StructKind, [1, Two], ["v", "ignored"]), (StringKind, [], []), (Three, [], [])],
        [(1, 0, [0xff, 0xb0]), (Two, 1, [1, 0, 0x54]), (1, 1, [0xfd, 0, 1, 0]),
         (1, Two, [0xfe, Three, Four]), (1, Three, "redblue"u8.ToArray())],
        [(0, 0), (1, Two), (0, 0)]);
}
