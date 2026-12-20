// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks zero-based checksum failure locations in physical column chunks.</summary>
public sealed class ParquetChecksumLocationTests
{
    /// <summary>Physical type of both page fixtures.</summary>
    private const string IntegerType = "INT32";

    /// <summary>One plain dictionary entry containing the integer 42.</summary>
    private const string DictionaryPage = "1504150815084C1502150000002A000000";

    /// <summary>One data page declaring a zero checksum for a nonempty integer payload.</summary>
    private const string CorruptPage = "15001508150815001C150215001506150600002A000000";

    /// <summary>Both paths report the corrupt header start and count any preceding dictionary.</summary>
    /// <param name="prefix">Encoded pages before the checksum failure.</param>
    /// <param name="page">Expected page ordinal.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("", 0)]
    [Arguments(DictionaryPage, 1)]
    public async Task ReportsChunkLocation(string prefix, int page)
    {
        var data = Convert.FromHexString(prefix + CorruptPage);
        var offset = Convert.FromHexString(prefix).Length;
        var message = $"Parquet checksum mismatch on page {page} at byte offset {offset}.";
        await Assert.That(() => ParquetPages.Decode(data, IntegerType, 0, false, 0, 1, default)).Throws<FormatException>().WithMessage(message);
        await Assert.That(() => ParquetPages.DecodeNested(data, IntegerType, 0, 0, 1, (0, 0), default)).Throws<FormatException>().WithMessage(message);
    }
}
