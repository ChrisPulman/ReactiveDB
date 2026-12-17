// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent DATE metadata and signed epoch fixtures.</summary>
public sealed class ParquetDateTests
{
    /// <summary>The Unix epoch year.</summary>
    private const int EpochYear = 1970;

    /// <summary>The year immediately before the epoch.</summary>
    private const int PriorYear = 1969;

    /// <summary>The leap year fixture.</summary>
    private const int LeapYear = 2000;

    /// <summary>The last calendar month.</summary>
    private const int December = 12;

    /// <summary>The last day in December.</summary>
    private const int LastDecemberDay = 31;

    /// <summary>The leap month.</summary>
    private const int February = 2;

    /// <summary>The leap day.</summary>
    private const int LeapDay = 29;

    /// <summary>Fixture wire constant 2.</summary>
    private const int Wire2 = 2;

    /// <summary>Fixture wire constant 3.</summary>
    private const int Wire3 = 3;

    /// <summary>Fixture wire constant 4.</summary>
    private const int Wire4 = 4;

    /// <summary>Fixture wire constant 5.</summary>
    private const int Wire5 = 5;

    /// <summary>Fixture wire constant 6.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant 7.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant 8.</summary>
    private const int Wire8 = 8;

    /// <summary>Fixture wire constant 9.</summary>
    private const int Wire9 = 9;

    /// <summary>Fixture wire constant 10.</summary>
    private const int Wire10 = 10;

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant 17.</summary>
    private const int Wire17 = 17;

    /// <summary>Fixture wire constant 31.</summary>
    private const int Wire31 = 31;

    /// <summary>Fixture wire constant 4L.</summary>
    private const long Wire4L = 4L;

    /// <summary>Fixture wire constant 63.</summary>
    private const int Wire63 = 63;

    /// <summary>Fixture wire constant 128.</summary>
    private const int Wire128 = 128;

    /// <summary>Fixture wire constant 127.</summary>
    private const int Wire127 = 127;

    /// <summary>Checks both annotation generations, nulls, epoch, leap day and range endpoints.</summary>
    /// <param name="mode">Logical, converted, or matching dual annotation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Dates(int mode)
    {
        var epoch = new DateOnly(EpochYear, 1, 1).DayNumber;
        var dates = new[] { DateOnly.MinValue, new DateOnly(PriorYear, December, LastDecemberDay), new DateOnly(EpochYear, 1, 1), new DateOnly(LeapYear, February, LeapDay), DateOnly.MaxValue };
        foreach (var date in dates)
        {
            await using var stream = Fixture(Field(mode), date.DayNumber - epoch);
            var rows = await Rows(stream);
            await Assert.That(rows[0]).IsEqualTo(date);
        }

        await using var nullStream = Fixture(Field(mode), null);
        await Assert.That((await Rows(nullStream))[0]).IsNull();
    }

    /// <summary>Rejects days outside the CLR Gregorian calendar.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Range()
    {
        var epoch = new DateOnly(EpochYear, 1, 1).DayNumber;
        foreach (var days in new[] { int.MinValue, int.MaxValue, -epoch - 1, DateOnly.MaxValue.DayNumber - epoch + 1 })
        {
            await using var stream = Fixture(Field(0), days);
            await Assert.ThrowsAsync<FormatException>(() => Rows(stream));
        }
    }

    /// <summary>Rejects incompatible physical and malformed/conflicting annotations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidMetadata()
    {
        var fields = new List<Dictionary<int, object>>();
        var physical = Field(0);
        physical[1] = Wire2;
        fields.Add(physical);
        var legacyPhysical = Field(1);
        legacyPhysical[1] = Wire2;
        fields.Add(legacyPhysical);
        foreach (var converted in new[] { -1, 0, Wire17 })
        {
            var conflict = Field(0);
            conflict[Wire6] = converted;
            fields.Add(conflict);
        }

        foreach (var logical in new object[]
        {
            new Dictionary<int, object> { [1] = new Dictionary<int, object>() },
            new Dictionary<int, object>(),
            new Dictionary<int, object> { [Wire6] = new Dictionary<int, object>(), [1] = new Dictionary<int, object>() },
            new Dictionary<int, object> { [Wire6] = new Dictionary<int, object> { [1] = 1 } },
            new Dictionary<int, object> { [Wire6] = 1 },
            1,
        })
        {
            var malformed = Field(1);
            malformed[Wire10] = logical;
            fields.Add(malformed);
        }

        var malformedConverted = Field(0);
        malformedConverted[Wire6] = true;
        fields.Add(malformedConverted);
        foreach (var field in fields)
        {
            await using var stream = Fixture(field, 0);
            await Assert.ThrowsAsync<FormatException>(() => Rows(stream));
        }
    }

    /// <summary>Creates an independent schema element.</summary>
    /// <param name="mode">Annotation mode.</param>
    /// <returns>Schema metadata.</returns>
    private static Dictionary<int, object> Field(int mode)
    {
        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = 1, [Wire4] = "x"u8.ToArray() };
        if (mode != 1)
        {
            field[Wire10] = new Dictionary<int, object> { [Wire6] = new Dictionary<int, object>() };
        }

        if (mode != 0)
        {
            field[Wire6] = Wire6;
        }

        return field;
    }

    /// <summary>Writes one optional physical value and compact metadata.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="days">Signed epoch day or null.</param>
    /// <returns>A complete seekable file.</returns>
    private static MemoryStream Fixture(Dictionary<int, object> field, int? days)
    {
        var payload = new byte[days.HasValue ? Wire10 : Wire6];
        BinaryPrimitives.WriteInt32LittleEndian(payload, Wire2);
        payload[Wire4] = Wire2;
        payload[Wire5] = days.HasValue ? (byte)1 : (byte)0;
        if (days.HasValue)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(Wire6), days.Value);
        }

        if ((int)field[1] == Wire2)
        {
            Array.Resize(ref payload, payload.Length + Wire4);
        }

        var page = new List<byte> { 0x15, 0, 0x15, (byte)(payload.Length * Wire2), 0x15, (byte)(payload.Length * Wire2) };
        page.AddRange(Convert.FromHexString("2C15021500150615060000"));
        page.AddRange(payload);
        var detail = new Dictionary<int, object> { [1] = field[1], [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = (long)page.Count, [Wire9] = Wire4L };
        var group = new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(page.ToArray());
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Materializes the actual typed result.</summary>
    /// <param name="stream">File input.</param>
    /// <returns>The values.</returns>
    private static async Task<List<object?>> Rows(Stream stream)
    {
        var rows = new List<object?>();
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            rows.Add(row["x"]);
        }

        return rows;
    }

    /// <summary>Writes explicit compact field identifiers without delta headers.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The structure fields.</param>
    private static void Struct(Stream stream, Dictionary<int, object> value)
    {
        foreach (var (key, item) in value)
        {
            stream.WriteByte(Type(item));
            Varint(stream, (ulong)key * Wire2);
            Value(stream, item);
        }

        stream.WriteByte(0);
    }

    /// <summary>Identifies the compact wire type of fixture values.</summary>
    /// <param name="value">A fixture value.</param>
    /// <returns>The compact wire type.</returns>
    private static byte Type(object value) => value switch
    {
        bool flag => flag ? (byte)1 : (byte)Wire2,
        int => Wire5,
        long => Wire6,
        byte[] => Wire8,
        List<object> => Wire9,
        _ => Wire12,
    };

    /// <summary>Writes a compact payload.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The fixture value.</param>
    private static void Value(Stream stream, object value)
    {
        switch (value)
        {
            case bool:
                {
                    break;
                }

            case int number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire31)));
                    break;
                }

            case long number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire63)));
                    break;
                }

            case byte[] bytes:
                {
                    Varint(stream, (ulong)bytes.Length);
                    stream.Write(bytes);
                    break;
                }

            case List<object> list:
                {
                    stream.WriteByte((byte)((Math.Min(list.Count, Wire15) << Wire4) | (list.Count == 0 ? Wire12 : Type(list[0]))));
                    if (list.Count >= Wire15)
                    {
                        Varint(stream, (ulong)list.Count);
                    }

                    foreach (var item in list)
                    {
                        Value(stream, item);
                    }

                    break;
                }

            case Dictionary<int, object> fields:
                {
                    Struct(stream, fields);
                    break;
                }
        }
    }

    /// <summary>Writes an unsigned variable length integer.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The integer.</param>
    private static void Varint(Stream stream, ulong value)
    {
        while (value >= Wire128)
        {
            stream.WriteByte((byte)((value & Wire127) | Wire128));
            value >>= Wire7;
        }

        stream.WriteByte((byte)value);
    }
}
