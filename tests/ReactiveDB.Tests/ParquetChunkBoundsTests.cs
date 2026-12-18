// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical chunk boundary selection independently of page decoding.</summary>
public sealed class ParquetChunkBoundsTests
{
    /// <summary>Dictionary sentinels and dictionary-only chunks select real page starts.</summary>
    /// <param name="dataOffset">Data page start.</param>
    /// <param name="dictionaryOffset">Dictionary page start.</param>
    /// <param name="values">Encoded value count.</param>
    /// <param name="expected">Expected chunk start.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(4L, 0L, 1L, 4L)]
    [Arguments(0L, 4L, 0L, 4L)]
    [Arguments(5L, 4L, 1L, 4L)]
    public async Task SelectStart(long dataOffset, long dictionaryOffset, long values, long expected)
    {
        const int dataField = 9;
        const int dictionaryField = 11;
        const int valueField = 5;
        const int sizeField = 7;
        const long footer = 100;
        const long firstPage = 4;
        var detail = new Dictionary<int, object> { [dataField] = dataOffset, [dictionaryField] = dictionaryOffset, [valueField] = values, [sizeField] = 1L };
        var bounds = Parquet.ReadChunkBounds(detail, footer);
        await Assert.That(bounds.Start).IsEqualTo(expected);
        await Assert.That(bounds.Size).IsEqualTo(1L);
        detail[dataField] = 0L;
        detail[valueField] = 1L;
        detail[dictionaryField] = firstPage;
        await Assert.That(() => Parquet.ReadChunkBounds(detail, footer)).Throws<FormatException>();
    }
}
