// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical conversions within resolved Avro unions.</summary>
public sealed class AvroResolvedLogicalUnionTests
{
    /// <summary>General union with an unannotated integer branch.</summary>
    private const string Writer = """["string","int","null"]""";

    /// <summary>General reader union with a date annotation on its integer branch.</summary>
    private const string DateReader = """[{"type":"int","logicalType":"date"},"null","string"]""";

    /// <summary>Nullable unannotated writer union.</summary>
    private const string NullableWriter = """["null","int"]""";

    /// <summary>Nullable reader union with reversed branch order.</summary>
    private const string NullableDateReader = """[{"type":"int","logicalType":"date"},"null"]""";

    /// <summary>General writer union carrying a decimal byte branch.</summary>
    private const string DecimalWriter = """["null",{"type":"bytes","logicalType":"decimal","precision":6,"scale":2},"string"]""";

    /// <summary>Reordered reader union with matching decimal attributes.</summary>
    private const string DecimalReader = """["boolean","null",{"type":"bytes","logicalType":"decimal","precision":6,"scale":2}]""";

    /// <summary>Reader branch index of the final union member.</summary>
    private const int LastBranch = 2;

    /// <summary>Decimal coefficient represented by the physical bytes.</summary>
    private const int Coefficient = 1234;

    /// <summary>Decimal fractional scale.</summary>
    private const int Scale = 2;

    /// <summary>Epoch year for the date fixture.</summary>
    private const int EpochYear = 1970;

    /// <summary>Second day of the epoch.</summary>
    private const int SecondDayNumber = 2;

    /// <summary>Date represented by the physical integer one.</summary>
    private static readonly DateOnly SecondDay = new(EpochYear, 1, SecondDayNumber);

    /// <summary>Physical big-endian signed coefficient for the decimal fixture.</summary>
    private static readonly byte[] CoefficientBytes = [0x04, 0xd2];

    /// <summary>Maps selected branches to reader tags and applies only the reader's logical type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReorderedTaggedBranches()
    {
        var date = await AvroLogicalResolutionFixture.ValueAsync(Writer, DateReader, new AvroUnion(1, 1));
        await Assert.That(date).IsEqualTo(new AvroUnion(0, SecondDay));
        var text = await AvroLogicalResolutionFixture.ValueAsync(Writer, DateReader, new AvroUnion(0, "hello"));
        await Assert.That(text).IsEqualTo(new AvroUnion(LastBranch, "hello"));
        var missing = await AvroLogicalResolutionFixture.ValueAsync(Writer, DateReader, new AvroUnion(LastBranch, null));
        await Assert.That(missing).IsEqualTo(new AvroUnion(1, null));
    }

    /// <summary>Returns unwrapped payloads for nullable pairs, including reordered null branches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullablePairsStayUnwrapped()
    {
        var date = await AvroLogicalResolutionFixture.ValueAsync(NullableWriter, NullableDateReader, 1);
        await Assert.That(date).IsEqualTo(SecondDay);
        var missing = await AvroLogicalResolutionFixture.ValueAsync(NullableWriter, NullableDateReader, null);
        await Assert.That(missing).IsNull();
        var tagged = await AvroLogicalResolutionFixture.ValueAsync(NullableWriter, DateReader, 1);
        await Assert.That(tagged).IsEqualTo(new AvroUnion(0, SecondDay));
        var unwrapped = await AvroLogicalResolutionFixture.ValueAsync(Writer, NullableDateReader, new AvroUnion(1, 1));
        await Assert.That(unwrapped).IsEqualTo(SecondDay);
    }

    /// <summary>Reader union defaults convert the selected first branch with the correct wrapper.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReaderUnionDefaults()
    {
        var tagged = await AvroLogicalResolutionFixture.DefaultAsync(DateReader, "1");
        await Assert.That(tagged).IsEqualTo(new AvroUnion(0, SecondDay));
        var nullable = await AvroLogicalResolutionFixture.DefaultAsync(NullableDateReader, "1");
        await Assert.That(nullable).IsEqualTo(SecondDay);
    }

    /// <summary>Does not apply a writer annotation when the selected reader branch is physical.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WriterAnnotationDoesNotChangeReaderBranch()
    {
        const string writer = """["string",{"type":"int","logicalType":"date"},"null"]""";
        const string reader = """["null","int","string"]""";
        var result = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, new AvroUnion(1, 1));
        await Assert.That(result).IsEqualTo(new AvroUnion(1, 1));
    }

    /// <summary>Preserves a selected decimal branch while retagging and converting its bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MatchingDecimalUnionBranch()
    {
        var result = await AvroLogicalResolutionFixture.ValueAsync(DecimalWriter, DecimalReader, new AvroUnion(1, CoefficientBytes));
        await Assert.That(result).IsEqualTo(new AvroUnion(LastBranch, new AvroDecimal(Coefficient, Scale)));
        var missing = await AvroLogicalResolutionFixture.ValueAsync(DecimalWriter, DecimalReader, new AvroUnion(0, null));
        await Assert.That(missing).IsEqualTo(new AvroUnion(1, null));
    }

    /// <summary>Rejects a selected decimal branch when precision or scale differs.</summary>
    /// <param name="reader">Reader union with incompatible decimal attributes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[\"boolean\",{\"type\":\"bytes\",\"logicalType\":\"decimal\",\"precision\":7,\"scale\":2},\"null\"]")]
    [Arguments("[\"boolean\",{\"type\":\"bytes\",\"logicalType\":\"decimal\",\"precision\":6,\"scale\":3},\"null\"]")]
    public async Task RejectsDecimalAttributeMismatch(string reader) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync(DecimalWriter, reader, new AvroUnion(1, CoefficientBytes)))
            .Throws<InvalidDataException>();

    /// <summary>An unannotated bytes writer can resolve to a nullable decimal reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalReaderWithPhysicalWriter()
    {
        const string writer = """["null","bytes"]""";
        const string reader = """["null",{"type":"bytes","logicalType":"decimal","precision":6,"scale":2}]""";
        var result = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, CoefficientBytes);
        await Assert.That(result).IsEqualTo(new AvroDecimal(Coefficient, Scale));
        var missing = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, null);
        await Assert.That(missing).IsNull();
    }
}
