// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validation of temporal Arrow schema metadata and value buffers.</summary>
public sealed class ArrowTemporalSchemaTests
{
    /// <summary>Time Bits.</summary>
    private const int TimeBits = 32;

    /// <summary>Time Tag.</summary>
    private const byte TimeTag = 9;

    /// <summary>Rejects a temporal field without its type descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MissingTemporalDescriptor()
    {
        const byte dateTag = 8;
        const int typeSlot = 3;
        var field = ArrowFlatBuilder.Field("v", dateTag, false);
        _ = field.Remove(typeSlot);
        await using var stream = new MemoryStream(ArrowFlatBuilder.SchemaFrame(field));
        await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects temporal units outside the values defined for the type.</summary>
    /// <param name="kind">The Arrow type union tag.</param>
    /// <param name="unit">The raw unit value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)8, (short)-1)]
    [Arguments((byte)8, (short)2)]
    [Arguments((byte)9, (short)-1)]
    [Arguments((byte)9, (short)4)]
    [Arguments((byte)10, (short)-1)]
    [Arguments((byte)10, (short)4)]
    [Arguments((byte)18, (short)-1)]
    [Arguments((byte)18, (short)4)]
    public async Task Read_InvalidTemporalUnit_ThrowsFormatException(byte kind, short unit) =>
        await Assert.That(() => ArrowTemporalFixture.ReadAsync(kind, unit, TimeBits, null, new byte[sizeof(long)])).Throws<FormatException>();

    /// <summary>Rejects time units paired with an incompatible or unsupported bit width.</summary>
    /// <param name="unit">The raw time unit.</param>
    /// <param name="width">The declared bit width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, 64)]
    [Arguments((short)1, 64)]
    [Arguments((short)2, 32)]
    [Arguments((short)3, 32)]
    [Arguments((short)0, 0)]
    [Arguments((short)1, 16)]
    [Arguments((short)2, 128)]
    public async Task Read_InvalidTimeWidth_ThrowsFormatException(short unit, int width) =>
        await Assert.That(() => ArrowTemporalFixture.ReadAsync(TimeTag, unit, width, null, new byte[sizeof(long)])).Throws<FormatException>();

    /// <summary>Rejects temporal value buffers shorter than one declared value.</summary>
    /// <param name="kind">The Arrow type union tag.</param>
    /// <param name="unit">The temporal unit.</param>
    /// <param name="width">The time bit width, when applicable.</param>
    /// <param name="length">The number of bytes in the value buffer.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)8, (short)0, null, 3)]
    [Arguments((byte)8, (short)1, null, 7)]
    [Arguments((byte)9, (short)0, 32, 3)]
    [Arguments((byte)9, (short)2, 64, 7)]
    [Arguments((byte)10, (short)0, null, 7)]
    [Arguments((byte)18, (short)0, null, 7)]
    public async Task Read_ShortTemporalBuffer_ThrowsFormatException(byte kind, short unit, int? width, int length) =>
        await Assert.That(() => ArrowTemporalFixture.ReadAsync(kind, unit, width, null, new byte[length])).Throws<FormatException>();
}
