// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies storage measurement formatting.</summary>
public sealed class SqlStorageBytesTests
{
    /// <summary>Sample Bytes.</summary>
    private const int SampleBytes = 1536;

    /// <summary>Formats byte and binary unit boundaries without overflow.</summary>
    /// <param name="bytes">Input bytes.</param>
    /// <param name="expected">Expected measurement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, "0 bytes")]
    [Arguments(1L, "1 byte")]
    [Arguments(512L, "512 bytes")]
    [Arguments(1023L, "1023 bytes")]
    [Arguments(1024L, "1 KiB")]
    [Arguments(1536L, "1.5 KiB")]
    [Arguments(1264L, "1.23 KiB")]
    [Arguments(1265L, "1.24 KiB")]
    [Arguments(1_048_576L, "1 MiB")]
    [Arguments(1_073_741_824L, "1 GiB")]
    [Arguments(1_099_511_627_776L, "1 TiB")]
    [Arguments(1_125_899_906_842_624L, "1 PiB")]
    [Arguments(1_152_921_504_606_846_976L, "1 EiB")]
    [Arguments(long.MaxValue, "8 EiB")]
    public async Task FormatsBoundaries(long bytes, string expected) =>
        await Assert.That(SqlStorageBytes.Format(bytes)).IsEqualTo(expected);

    /// <summary>Keeps decimal punctuation invariant under alternate cultures.</summary>
    /// <param name="culture">The ambient culture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("fr-FR")]
    [Arguments("de-DE")]
    [Arguments("ar-SA")]
    public async Task UsesInvariantCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            await Assert.That(SqlStorageBytes.Format(SampleBytes)).IsEqualTo("1.5 KiB");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
