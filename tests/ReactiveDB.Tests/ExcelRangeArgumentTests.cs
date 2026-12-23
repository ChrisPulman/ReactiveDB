// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks synchronous validation of worksheet range arguments.</summary>
public sealed class ExcelRangeArgumentTests
{
    /// <summary>Number of public range overloads.</summary>
    private const int OverloadCount = 4;

    /// <summary>Named-sheet overload without a token.</summary>
    private const int NamedOverload = 2;

    /// <summary>Rejects malformed, reversed and out-of-bounds addresses before reading a workbook.</summary>
    /// <param name="range">Invalid A1 range.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments(" A1")]
    [Arguments("A1 ")]
    [Arguments("A1:B2\n")]
    [Arguments("A1 : B2")]
    [Arguments("A")]
    [Arguments("1")]
    [Arguments("1A")]
    [Arguments("A0")]
    [Arguments("A01")]
    [Arguments("$A$01")]
    [Arguments("$1")]
    [Arguments("A+1")]
    [Arguments("A-1")]
    [Arguments("A1.0")]
    [Arguments("A1A2")]
    [Arguments(":A1")]
    [Arguments("A1:")]
    [Arguments("A1:B")]
    [Arguments("A1:B2:C3")]
    [Arguments("A1;B2")]
    [Arguments("Sheet!A1")]
    [Arguments("B2:A1")]
    [Arguments("B1:A2")]
    [Arguments("A2:B1")]
    [Arguments("XFE1")]
    [Arguments("A1048577")]
    [Arguments("ZZZZZZZZZZZZZZZZZZZZ1")]
    [Arguments("A9999999999999999999999999999")]
    public async Task RejectsInvalidRange(string range)
    {
        await using var stream = new MemoryStream();
        for (var overload = 0; overload < OverloadCount; overload++)
        {
            await Assert.That(() => Read(stream, range, overload)).Throws<ArgumentException>();
            await Assert.That(stream.Position).IsEqualTo(0L);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Every overload rejects null stream and range arguments synchronously.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        await using var stream = new MemoryStream();
        for (var overload = 0; overload < OverloadCount; overload++)
        {
            await Assert.That(() => Read(null!, "A1", overload)).Throws<ArgumentNullException>();
            await Assert.That(() => Read(stream, null!, overload)).Throws<ArgumentNullException>();
        }

        await Assert.That(stream.Position).IsEqualTo(0L);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Valid endpoints and absolute markers bind without opening the workbook.</summary>
    /// <param name="range">Valid A1 address or rectangle.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("A1")]
    [Arguments("a1:b2")]
    [Arguments("$A$1:B$2")]
    [Arguments("$XFD$1048576")]
    public async Task AcceptsBoundarySyntaxLazily(string range)
    {
        await using var stream = new MemoryStream();
        for (var overload = 0; overload < OverloadCount; overload++)
        {
            await Assert.That(Read(stream, range, overload)).IsNotNull();
            await Assert.That(stream.Position).IsEqualTo(0L);
        }
    }

    /// <summary>Invokes one public overload without starting enumeration.</summary>
    /// <param name="stream">Workbook stream.</param>
    /// <param name="range">Address to validate.</param>
    /// <param name="overload">Overload selector.</param>
    /// <returns>Deferred worksheet rows.</returns>
    private static IAsyncEnumerable<object?[]> Read(Stream stream, string range, int overload) => overload switch
    {
        0 => ExcelWorkbook.ReadRangeAsync(stream, range),
        1 => ExcelWorkbook.ReadRangeAsync(stream, range, CancellationToken.None),
        NamedOverload => ExcelWorkbook.ReadRangeAsync(stream, range, (string?)null),
        _ => ExcelWorkbook.ReadRangeAsync(stream, range, null, CancellationToken.None),
    };
}
