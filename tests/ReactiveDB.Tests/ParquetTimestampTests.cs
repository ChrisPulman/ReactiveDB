// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Timestamp annotation conversion boundaries.</summary>
public sealed class ParquetTimestampTests
{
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

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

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

    /// <summary>Timestamp format constant 3.</summary>
    private const int TimestampNumber3 = 3;

    /// <summary>Timestamp format constant 10.</summary>
    private const int TimestampNumber10 = 10;

    /// <summary>Timestamp format constant 8.</summary>
    private const int TimestampNumber8 = 8;

    /// <summary>Timestamp format constant 2.</summary>
    private const int TimestampNumber2 = 2;

    /// <summary>Timestamp format constant 0L.</summary>
    private const long TimestampNumber0L = 0L;

    /// <summary>Timestamp format constant 101L.</summary>
    private const long TimestampNumber101L = 101L;

    /// <summary>Timestamp format constant 1010L.</summary>
    private const long TimestampNumber1010L = 1010L;

    /// <summary>Timestamp format constant 9.</summary>
    private const int TimestampNumber9 = 9;

    /// <summary>Timestamp format constant 6.</summary>
    private const int TimestampNumber6 = 6;

    /// <summary>Timestamp format constant 18.</summary>
    private const int TimestampNumber18 = 18;

    /// <summary>Timestamp format constant 7.</summary>
    private const int TimestampNumber7 = 7;

    /// <summary>Timestamp format constant 4.</summary>
    private const int TimestampNumber4 = 4;

    /// <summary>Timestamp format constant 5.</summary>
    private const int TimestampNumber5 = 5;

    /// <summary>Verifies units, legacy annotations, nulls and negative epochs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Units()
    {
        for (var unit = 1; unit <= TimestampNumber3; unit++)
        {
            foreach (var utc in new[] { true, false })
            {
                var units = new Dictionary<int, object> { [unit] = new Dictionary<int, object>() };
                var timestamp = new Dictionary<int, object> { [1] = utc, [TimestampNumber2] = units };
                var annotation = new Dictionary<int, object> { [TimestampNumber8] = timestamp };
                var field = new Dictionary<int, object> { [TimestampNumber10] = annotation };
                object?[] values = [TimestampNumber0L, -TimestampNumber101L, null];
                await Assert.That(Parquet.ReadConvertTimestamp(field, TimestampNumber2, values)).IsTrue();
                var expected = unit switch { 1 => -TimestampNumber101L * TimeSpan.TicksPerMillisecond, TimestampNumber2 => -TimestampNumber1010L, _ => -1L };
                await Assert.That(values[0]).IsEqualTo(new DateTime(DateTime.UnixEpoch.Ticks, utc ? DateTimeKind.Utc : DateTimeKind.Unspecified));
                if (unit == TimestampNumber3)
                {
                    await Assert.That(values[1]).IsEqualTo(new NanosecondTimestamp(-TimestampNumber101L, utc));
                }
                else
                {
                    await Assert.That(((DateTime)values[1]!).Ticks).IsEqualTo(DateTime.UnixEpoch.Ticks + expected);
                    await Assert.That(((DateTime)values[1]!).Kind).IsEqualTo(utc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
                }

                await Assert.That(values[TimestampNumber2]).IsNull();
            }
        }

        foreach (var converted in new[] { TimestampNumber9, TimestampNumber10 })
        {
            object?[] values = [1L];
            await Assert.That(Parquet.ReadConvertTimestamp(new() { [TimestampNumber6] = converted }, TimestampNumber2, values)).IsTrue();
            await Assert.That(((DateTime)values[0]!).Kind).IsEqualTo(DateTimeKind.Utc);
        }
    }

    /// <summary>Rejects invalid annotations, physical types and calendar values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => Parquet.ReadConvertTimestamp(null!, 1, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadConvertTimestamp(new(), 1, null!)).Throws<ArgumentNullException>();
        await Assert.That(Parquet.ReadConvertTimestamp(new(), TimestampNumber2, [])).IsFalse();
        await Assert.That(Parquet.ReadConvertTimestamp(new() { [TimestampNumber6] = TimestampNumber18 }, TimestampNumber2, [])).IsFalse();
        await Assert.That(Parquet.ReadConvertTimestamp(new() { [TimestampNumber10] = new Dictionary<int, object> { [1] = new Dictionary<int, object>() } }, TimestampNumber2, [])).IsFalse();
        foreach (var values in new object?[][] { [1] })
        {
            await Assert.That(() => Parquet.ReadConvertTimestamp(new() { [TimestampNumber6] = TimestampNumber9 }, TimestampNumber2, values)).Throws<FormatException>();
        }

        await Assert.That(static () => Parquet.ReadConvertTimestamp(new() { [TimestampNumber6] = TimestampNumber9 }, 1, [])).Throws<FormatException>();
    }

    /// <summary>Rejects malformed timestamp unions.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidMetadata()
    {
        foreach (var scenario in Enumerable.Range(0, TimestampNumber7))
        {
            var units = new Dictionary<int, object> { [1] = new Dictionary<int, object>() };
            var timestamp = new Dictionary<int, object> { [1] = true, [TimestampNumber2] = units };
            var annotation = new Dictionary<int, object> { [TimestampNumber8] = timestamp };
            switch (scenario)
            {
                case 0:
                    {
                        annotation[1] = new Dictionary<int, object>();
                        break;
                    }

                case 1:
                    {
                        _ = timestamp.Remove(1);
                        break;
                    }

                case TimestampNumber2:
                    {
                        units.Clear();
                        break;
                    }

                case TimestampNumber3:
                    {
                        units[TimestampNumber2] = new Dictionary<int, object>();
                        break;
                    }

                case TimestampNumber4:
                    {
                        units.Clear();
                        units[0] = new Dictionary<int, object>();
                        break;
                    }

                case TimestampNumber5:
                    {
                        units.Clear();
                        units[TimestampNumber4] = new Dictionary<int, object>();
                        break;
                    }

                default:
                    {
                        units[1] = new Dictionary<int, object> { [1] = true };
                        break;
                    }
            }

            await Assert.That(() => Parquet.ReadConvertTimestamp(new() { [TimestampNumber10] = annotation }, TimestampNumber2, [])).Throws<FormatException>();
        }
    }

    /// <summary>Reads a legacy timestamp from an independent INT64 page.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadFile()
    {
        var field = new Dictionary<int, object> { [1] = Wire2, [Wire3] = 0, [Wire4] = "x"u8.ToArray(), [Wire6] = Wire9 };
        var root = new Dictionary<int, object> { [Wire5] = 1 };
        var page = Convert.FromHexString("1500151015102C150215001506150600000100000000000000");
        var detail = new Dictionary<int, object> { [1] = Wire2, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = (long)page.Length, [Wire9] = Wire4L };
        var group = new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { root, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        await using var stream = File(metadata, page);
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            await Assert.That(row["x"]).IsEqualTo(DateTime.UnixEpoch.AddMilliseconds(1));
        }
    }

    /// <summary>Builds an independent required INT32 page and compact footer.</summary>
    /// <param name="metadata">The footer metadata.</param>
    /// <param name="page">An optional replacement data page.</param>
    /// <returns>A seekable file stream.</returns>
    private static MemoryStream File(Dictionary<int, object> metadata, byte[]? page = null)
    {
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(page ?? Convert.FromHexString("1500150815082C150215001506150600002A000000"));
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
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
