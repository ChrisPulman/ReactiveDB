// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises ORC logical types, stream limits and invalid type graphs.</summary>
public sealed class OrcShapeTests
{
    /// <summary>Root structure.</summary>
    private const int Root = 12;

    /// <summary>Signed integer column.</summary>
    private const int Integer = 3;

    /// <summary>Second child column.</summary>
    private const int Child = 2;

    /// <summary>Union column.</summary>
    private const int Union = 13;

    /// <summary>Secondary stream identifier.</summary>
    private const int Secondary = 5;

    /// <summary>Text column.</summary>
    private const int Text = 7;

    /// <summary>Enumerates independent stripes in file order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MultipleStripes()
    {
        const string stripeFooter = "0A060801100118021202080012020800";
        const int stripeBytes = 2;
        const int first = 42;
        const int second = 43;
        const string file = $"4F5243FF54{stripeFooter}FF56{stripeFooter}1A0A080310001802201028011A0A081510001802201028012208080C1201011A01762202080330020828100004";
        await using var source = new MemoryStream(Convert.FromHexString(file));
        var rows = await OrcFile.ReadAsync(source, stripeBytes, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(first);
        await Assert.That(rows[1]["v"]).IsEqualTo(second);
    }

    /// <summary>Counts both the length and data streams against the same budget.</summary>
    /// <param name="compressed">Whether to use zlib.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StripeBudget(bool compressed)
    {
        const int exact = 3;
        await using var source = OrcFixture.Single(Text, 1, "x"u8.ToArray(), lengths: [0xff, 1], codec: compressed ? 1 : 0);
        var rows = await OrcFile.ReadAsync(source, exact, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo("x");
        await Assert.That(async () => await OrcFile.ReadAsync(source, exact - 1, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects invalid stripe limits before opening the input.</summary>
    /// <param name="budget">Invalid byte limit.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(int.MaxValue)]
    public async Task InvalidBudget(int budget) =>
        await Assert.That(() => OrcFile.ReadAsync(Stream.Null, budget, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Reads repeated unsigned lengths and exercises linked cancellation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RepeatingLengths()
    {
        const int count = 3;
        await using var source = OrcFixture.Single(Text, count, "abc"u8.ToArray(), lengths: [0, 0, 1]);
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var rows = await OrcFile.ReadAsync(source, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(rows[^1]["v"]).IsEqualTo("c");
    }

    /// <summary>Rejects malformed UTF-8, trailing data and dictionary binary.</summary>
    /// <param name="kind">ORC type identifier.</param>
    /// <param name="encoding">Column encoding.</param>
    /// <param name="bytes">Hex data.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Text, 0, "FF")]
    [Arguments(Text, 0, "4142")]
    [Arguments(8, 1, "00")]
    public async Task InvalidText(int kind, int encoding, string bytes)
    {
        await using var source = OrcFixture.Single(kind, 1, Convert.FromHexString(bytes), encoding, lengths: [0xff, 0x01]);
        await RejectAsync(source);
    }

    /// <summary>Unsigned nanos and signed decimal scales must fit their exact ranges.</summary>
    /// <param name="kind">Logical type.</param>
    /// <param name="secondary">Encoded scale or fraction.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(9, "FFFFFFFFFFFFFFFFFFFF01")]
    [Arguments(18, "FF8780808001")]
    [Arguments(14, "FF8080808010")]
    [Arguments(14, "FF8180808010")]
    public async Task RejectsInvalidSecondary(int kind, string secondary)
    {
        await using var source = OrcFixture.Create(
            1,
            [(Root, [1], ["v"]), (kind, [], [])],
            [(1, 1, [0xff, 0]), (1, Secondary, Convert.FromHexString(secondary))],
            [(0, 0), (0, 0)]);
        await RejectAsync(source);
    }

    /// <summary>Preserves the full writer-local time and nanosecond payload.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesZone()
    {
        const int timestamp = 9;
        const string zone = "Europe/London";
        await using var source = OrcFixture.Create(
            1,
            [(Root, [1], ["v"]), (timestamp, [], [])],
            [(1, 1, [0xff, 1]), (1, Secondary, [0xff, 0x08])],
            [(0, 0), (0, 0)],
            zone: zone);
        var rows = await OrcFile.ReadAsync(source).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(new OrcTimestamp(-1, 1, false, zone));
    }

    /// <summary>Checks recursive shapes, null field slots and oversized collections.</summary>
    /// <param name="kind">Nested type.</param>
    /// <param name="stream">Encoded stream identifier.</param>
    /// <param name="data">Malformed child stream.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(10, 2, "FFC1843D")]
    [Arguments(Union, 1, "FF01")]
    public async Task BadChildren(int kind, int stream, string data)
    {
        await using var source = OrcFixture.Create(
            1,
            [(Root, [1], ["v"]), (kind, [Child], []), (Integer, [], [])],
            [(1, stream, Convert.FromHexString(data))],
            [(0, 0), (0, 0), (0, 0)]);
        await RejectAsync(source);
    }

    /// <summary>Rejects unions with no child type or more tags than fit a byte.</summary>
    /// <param name="children">Number of variants.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(257)]
    public async Task BadUnion(int children)
    {
        var variants = new int[children];
        Array.Fill(variants, Child);
        await using var source = OrcFixture.Create(
            1,
            [(Root, [1], ["v"]), (Union, variants, []), (Integer, [], [])],
            [],
            [(0, 0), (0, 0), (0, 0)]);
        await RejectAsync(source);
    }

    /// <summary>Rejects duplicate field names.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DuplicateFields()
    {
        await using var source = OrcFixture.Create(
            1,
            [(Root, [1, Child], ["v", "v"]), (Integer, [], []), (Integer, [], [])],
            [(1, 1, [0xff, 0]), (Child, 1, [0xff, 0])],
            [(0, 0), (0, 0), (0, 0)]);
        await RejectAsync(source);
    }

    /// <summary>Bounds nesting even for an empty stripe.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DepthLimit()
    {
        const int size = 66;
        var types = new (int Kind, int[] Children, string[] Names)[size];
        for (var index = 0; index < size - 1; index++)
        {
            types[index] = (Root, [index + 1], ["child"]);
        }

        types[^1] = (Integer, [], []);
        await using var source = OrcFixture.Create(0, types, [], new (int, int)[size]);
        await RejectAsync(source);
    }

    /// <summary>Checks for an explicit decoding error.</summary>
    /// <param name="source">Invalid file.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectAsync(Stream source) =>
        await Assert.That(async () => await OrcFile.ReadAsync(source).ToArrayAsync()).Throws<FormatException>();
}
