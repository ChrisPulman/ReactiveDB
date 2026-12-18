// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Independent boolean hybrid page fixtures.</summary>
public sealed class ParquetBooleanRleTests
{
    /// <summary>Physical boolean type.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Optional fixture rows.</summary>
    private const int OptionalRows = 2;

    /// <summary>Reads framed boolean values and optional zero-width repetitions.</summary>
    /// <param name="hex">Independent compact wire bytes.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments("1500150C150C2C15021506150615060000020000000201")]
    [Arguments("1506150C150C5C150215001502150615001500120000020000000201")]
    [Arguments("1506150E150E5C15021500150215061500150212000002020000000201")]
    public async Task ReadsTrue(string hex)
    {
        var values = ParquetPages.Decode(Convert.FromHexString(hex), BooleanType, 0, false, 0, 1, default);
        await Assert.That((bool)values[0]!).IsTrue();
    }

    /// <summary>Rejects malformed value framing.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task RejectsBadBooleanLength()
    {
        var page = Convert.FromHexString("1500150C150C2C15021506150615060000030000000201");
        await Assert.That(() => ParquetPages.Decode(page, BooleanType, 0, false, 0, 1, default)).Throws<FormatException>();
    }

    /// <summary>Interleaves nulls with boolean values.</summary>
    /// <param name="hex">Independent compact wire bytes.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments("1500151815182C15041506150615060000020000000302020000000201")]
    [Arguments("1506151015105C1504150215041506150415001200000302020000000201")]
    public async Task ReadsOptional(string hex)
    {
        var values = ParquetPages.Decode(Convert.FromHexString(hex), BooleanType, 0, true, 0, OptionalRows, default);
        await Assert.That(values[0]).IsNull();
        await Assert.That((bool)values[1]!).IsTrue();
    }

    /// <summary>Rejects invalid repetition stream framing.</summary>
    /// <param name="hex">Malformed compact page.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments("1506150015005C1502150015021506150015010000")]
    [Arguments("1506150015045C15021500150215061500150400000200")]
    [Arguments("1506150415045C15021500150215061500150400000201")]
    [Arguments("1506150215025C150215001502150615001502000000")]
    public async Task RejectsRepetitions(string hex) =>
        await Assert.That(() => ParquetPages.Decode(Convert.FromHexString(hex), BooleanType, 0, false, 0, 1, default)).Throws<FormatException>();

    /// <summary>Reads an all-null value stream with an empty framed payload.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task ReadsAllNull()
    {
        var page = Convert.FromHexString("1500151415142C1502150615061506000002000000020000000000");
        var values = ParquetPages.Decode(page, BooleanType, 0, true, 0, 1, default);
        await Assert.That(values[0]).IsNull();
    }
}
