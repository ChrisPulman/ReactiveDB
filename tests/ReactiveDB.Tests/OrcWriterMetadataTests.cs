// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional ORC writer and calendar footer metadata.</summary>
public sealed class OrcWriterMetadataTests
{
    /// <summary>Footer row-index stride field.</summary>
    private const int StrideField = 8;

    /// <summary>Footer writer identifier field.</summary>
    private const int WriterField = 9;

    /// <summary>Footer calendar field.</summary>
    private const int CalendarField = 11;

    /// <summary>Footer software version field.</summary>
    private const int SoftwareField = 12;

    /// <summary>First value outside the unsigned 32-bit range.</summary>
    private const ulong Overflow = (ulong)uint.MaxValue + 1;

    /// <summary>Wire code for the proleptic Gregorian calendar.</summary>
    private const ulong ProlepticCode = 2;

    /// <summary>An unrecognized small calendar code.</summary>
    private const ulong UnknownCode = 3;

    /// <summary>Sample row-index stride.</summary>
    private const uint Stride = 10_000;

    /// <summary>Sample writer identifier.</summary>
    private const uint Writer = 7;

    /// <summary>Sample software version.</summary>
    private const string Software = "writer 1.2";

    /// <summary>Absent optional fields remain null and an absent calendar is unknown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AbsentFieldsRemainAbsent()
    {
        var metadata = OrcMetadataFixture.Read();
        await Assert.That(metadata.RowIndexStride).IsNull();
        await Assert.That(metadata.WriterId).IsNull();
        await Assert.That(metadata.SoftwareVersion).IsNull();
        await Assert.That(metadata.Calendar).IsEqualTo(OrcCalendar.Unknown);
    }

    /// <summary>Present footer fields preserve their exact values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PresentFieldsAreExposed()
    {
        byte[] footer =
        [
            .. OrcMetadataFixture.Int(StrideField, Stride),
            .. OrcMetadataFixture.Int(WriterField, Writer),
            .. OrcMetadataFixture.Int(CalendarField, ProlepticCode),
            .. OrcMetadataFixture.Text(SoftwareField, Software),
        ];
        var metadata = OrcMetadataFixture.Read(footer);
        await Assert.That(metadata.RowIndexStride).IsEqualTo(Stride);
        await Assert.That(metadata.WriterId).IsEqualTo(Writer);
        await Assert.That(metadata.Calendar).IsEqualTo(OrcCalendar.ProlepticGregorian);
        await Assert.That(metadata.SoftwareVersion).IsEqualTo(Software);
    }

    /// <summary>Explicit zero and empty values remain present rather than becoming null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitZeroAndEmptyArePresent()
    {
        byte[] footer =
        [
            .. OrcMetadataFixture.Int(StrideField, 0),
            .. OrcMetadataFixture.Int(WriterField, 0),
            .. OrcMetadataFixture.Int(CalendarField, 0),
            .. OrcMetadataFixture.Text(SoftwareField, string.Empty),
        ];
        var metadata = OrcMetadataFixture.Read(footer);
        await Assert.That(metadata.RowIndexStride).IsEqualTo(0U);
        await Assert.That(metadata.WriterId).IsEqualTo(0U);
        await Assert.That(metadata.Calendar).IsEqualTo(OrcCalendar.Unknown);
        await Assert.That(metadata.SoftwareVersion).IsEqualTo(string.Empty);
    }

    /// <summary>Known calendar codes are retained and every other code is unknown.</summary>
    /// <param name="value">Wire calendar value.</param>
    /// <param name="expected">Public calendar value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0UL, OrcCalendar.Unknown)]
    [Arguments(1UL, OrcCalendar.JulianGregorian)]
    [Arguments(ProlepticCode, OrcCalendar.ProlepticGregorian)]
    [Arguments(UnknownCode, OrcCalendar.Unknown)]
    [Arguments(Overflow, OrcCalendar.Unknown)]
    [Arguments(ulong.MaxValue, OrcCalendar.Unknown)]
    public async Task CalendarCodes(ulong value, OrcCalendar expected)
    {
        var metadata = OrcMetadataFixture.Read(OrcMetadataFixture.Int(CalendarField, value));
        await Assert.That(metadata.Calendar).IsEqualTo(expected);
    }

    /// <summary>Unsigned 32-bit footer values reject overflow.</summary>
    /// <param name="field">Footer field under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(StrideField)]
    [Arguments(WriterField)]
    public async Task UnsignedFieldsRejectOverflow(int field)
    {
        var footer = OrcMetadataFixture.Int(field, Overflow);
        await Assert.That(() => OrcMetadataFixture.Read(footer)).Throws<FormatException>();
    }

    /// <summary>Varint-valued metadata fields reject length-delimited encodings.</summary>
    /// <param name="field">Footer field under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(StrideField)]
    [Arguments(WriterField)]
    [Arguments(CalendarField)]
    public async Task NumericFieldsRejectWrongWireType(int field)
    {
        var footer = OrcMetadataFixture.Blob(field, []);
        await Assert.That(() => OrcMetadataFixture.Read(footer)).Throws<FormatException>();
    }

    /// <summary>Software metadata rejects varint encoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SoftwareRejectsWrongWireType()
    {
        var footer = OrcMetadataFixture.Int(SoftwareField, 0);
        await Assert.That(() => OrcMetadataFixture.Read(footer)).Throws<FormatException>();
    }
}
