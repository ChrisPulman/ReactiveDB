// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Reads Apache ORC file metadata and rows.</summary>
public static partial class OrcFile
{
    /// <summary>ORC or protobuf format constant.</summary>
    private const int ListKind = 10;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int FourthField = 4;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int StructKind = 12;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int MaximumField = 536_870_911;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int FinalShift = 63;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int SixthField = 6;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int MagicField = 8000;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int MapKind = 11;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int SecondField = 2;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int ValueMask = 127;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int Fixed64Bytes = 8;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int ThirdField = 3;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int ContinuationBit = 128;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int VarintBits = 7;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int MaximumKind = 18;

    /// <summary>ORC or protobuf format constant.</summary>
    private const int FifthField = 5;

    /// <summary>Reads footer metadata from an entire ORC file.</summary>
    /// <param name="file">Complete file bytes.</param>
    /// <returns>Validated types, stripe boundaries and row count.</returns>
    /// <exception cref="FormatException">Malformed file metadata.</exception>
    /// <exception cref="NotSupportedException">Unsupported compression or encryption.</exception>
    public static OrcMetadata ReadMetadata(ReadOnlySpan<byte> file)
    {
        if (file.Length < FourthField || !file[..ThirdField].SequenceEqual("ORC"u8))
        {
            throw new FormatException("Invalid ORC file header.");
        }

        var postLength = file[^1];
        var postStart = file.Length - 1 - postLength;
        if (postLength == 0 || postStart < ThirdField)
        {
            throw new FormatException("Invalid ORC postscript length.");
        }

        var tail = Tail(file.Slice(postStart, postLength), postStart);
        return Footer(file.Slice(postStart - tail.Size, tail.Size), tail.End, tail.Compression, CancellationToken.None);
    }

    /// <summary>Bounds the footer and metadata before reading or allocating them.</summary>
    /// <param name="bytes">Postscript payload.</param>
    /// <param name="position">Postscript file offset.</param>
    /// <returns>Encoded footer size, stripe area end and compression chunk size.</returns>
    /// <exception cref="FormatException">Invalid tail.</exception>
    /// <exception cref="NotSupportedException">Unknown codec.</exception>
    private static (int Size, long End, Compression Compression) Tail(ReadOnlySpan<byte> bytes, long position)
    {
        var post = Parse(bytes);
        var codec = Number(post, SecondField);
        if (!SupportsCompression(codec))
        {
            throw new NotSupportedException("Unsupported ORC compression codec.");
        }

        if (HasInvalidMagic(post))
        {
            throw new FormatException("Invalid ORC postscript magic.");
        }

        var size = Number(post, 1);
        var metadata = Number(post, FifthField);
        var available = (ulong)(position - ThirdField);
        if (size > available || metadata > available - size || size > MaxStreamBytes)
        {
            throw new FormatException("ORC tail exceeds file bounds.");
        }

        var chunk = codec == 0 ? 0 : Number(post, ThirdField);
        if (chunk > MaxStreamBytes || (codec != 0 && chunk == 0))
        {
            throw new FormatException("Invalid ORC compression block size.");
        }

        return ((int)size, position - (long)size - (long)metadata, new(codec, (int)chunk));
    }

    /// <summary>Recognizes ORC compression kinds before interpreting stream data.</summary>
    /// <param name="codec">Postscript codec identifier.</param>
    /// <returns>Whether the reader can decode the selected kind.</returns>
    private static bool SupportsCompression(ulong codec) => codec is 0 or ZlibCodec or SnappyCodec or LzoCodec or Lz4Codec or ZstandardCodec;

    /// <summary>Parses a validated footer range.</summary>
    /// <param name="bytes">Encoded footer.</param>
    /// <param name="end">Stripe area end.</param>
    /// <param name="compression">Compression settings.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Stripe directory and type graph.</returns>
    /// <exception cref="NotSupportedException">Encrypted file.</exception>
    private static OrcMetadata Footer(ReadOnlySpan<byte> bytes, long end, Compression compression, CancellationToken token)
    {
        var footer = Parse(compression.Size == 0 ? bytes : InflateOrc(bytes, compression, MaxStreamBytes, token).Span);
        if (footer.ContainsKey(ListKind))
        {
            throw new NotSupportedException("Encrypted ORC metadata is unsupported.");
        }

        var stripes = ReadStripes(footer, end);
        var calendar = Number(footer, EleventhField) switch
        {
            1 => OrcCalendar.JulianGregorian,
            SecondField => OrcCalendar.ProlepticGregorian,
            _ => OrcCalendar.Unknown,
        };
        var types = ReadTypes(footer, calendar);
        ValidateTypes(types, stripes, Number(footer, SixthField));
        return new(Number(footer, SixthField), stripes.AsReadOnly(), types.AsReadOnly())
        {
            Calendar = calendar,
            RowIndexStride = OptionalUInt32(footer, EighthField),
            WriterId = OptionalUInt32(footer, NinthField),
            SoftwareVersion = OptionalText(footer, TwelfthField),
            UserMetadata = MetadataMap(footer, FifthField, static bytes => bytes),
            Statistics = FileStatistics(footer, token),
        };
    }

    /// <summary>Checks optional postscript magic.</summary>
    /// <param name="post">Postscript.</param>
    /// <returns>Whether invalid.</returns>
    private static bool HasInvalidMagic(Dictionary<int, List<object>> post) =>
        post.TryGetValue(MagicField, out var magic) && !Bytes(magic[0]).AsSpan().SequenceEqual("ORC"u8);

    /// <summary>Reads stripe metadata.</summary>
    /// <param name="footer">Footer fields.</param>
    /// <param name="limitPosition">Body end.</param>
    /// <returns>Stripes.</returns>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    private static List<OrcStripe> ReadStripes(Dictionary<int, List<object>> footer, long limitPosition)
    {
        var stripes = new List<OrcStripe>();
        ulong totalRows = 0;
        ulong previousEnd = ThirdField;
        foreach (var entry in Values(footer, ThirdField))
        {
            var stripe = Parse(Bytes(entry));
            var offset = Number(stripe, 1);
            var index = Number(stripe, SecondField);
            var data = Number(stripe, ThirdField);
            var tail = Number(stripe, FourthField);
            var rows = Number(stripe, FifthField);
            var limit = (ulong)limitPosition;
            if (offset < previousEnd || offset > limit || index > limit - offset || data > limit - offset - index || tail > limit - offset - index - data || rows > ulong.MaxValue - totalRows)
            {
                throw new FormatException("Invalid ORC stripe bounds.");
            }

            previousEnd = offset + index + data + tail;
            totalRows += rows;
            stripes.Add(new(offset, index, data, tail, rows));
        }

        return stripes;
    }

    /// <summary>Reads type metadata.</summary>
    /// <param name="footer">Footer fields.</param>
    /// <param name="calendar">Date decoding calendar.</param>
    /// <returns>Types.</returns>
    /// <exception cref="FormatException">Invalid type.</exception>
    private static List<OrcType> ReadTypes(Dictionary<int, List<object>> footer, OrcCalendar calendar)
    {
        var types = new List<OrcType>();
        foreach (var entry in Values(footer, FourthField))
        {
            var type = Parse(Bytes(entry));
            if (!type.ContainsKey(1) || Number(type, 1) > MaximumKind)
            {
                throw new FormatException("Invalid ORC type kind.");
            }

            var children = ReadChildren(type);

            var names = new List<string>();
            foreach (var name in Values(type, ThirdField))
            {
                names.Add(DecodeString(Bytes(name)));
            }

            types.Add(new((int)Number(type, 1), children.AsReadOnly(), names.AsReadOnly())
            {
                Calendar = calendar,
                MaximumLength = OptionalUInt32(type, FourthField),
                Precision = OptionalUInt32(type, FifthField),
                Scale = OptionalUInt32(type, SixthField),
                Attributes = MetadataMap(type, SeventhField, static bytes => DecodeString(bytes.Span)),
            });
        }

        return types;
    }

    /// <summary>Reads child identifiers.</summary>
    /// <param name="type">Type fields.</param>
    /// <returns>Identifiers.</returns>
    private static List<ulong> ReadChildren(Dictionary<int, List<object>> type)
    {
        var children = new List<ulong>();
        foreach (var child in Values(type, SecondField))
        {
            if (child is ulong scalar)
            {
                children.Add(scalar);
            }
            else
            {
                var packed = Bytes(child);
                var position = 0;
                while (position < packed.Length)
                {
                    children.Add(Varint(packed, ref position));
                }
            }
        }

        return children;
    }

    /// <summary>Validates schema and row counts.</summary>
    /// <param name="types">Types.</param>
    /// <param name="stripes">Stripes.</param>
    /// <param name="rowCount">Declared rows.</param>
    /// <exception cref="FormatException">Invalid schema.</exception>
    private static void ValidateTypes(List<OrcType> types, List<OrcStripe> stripes, ulong rowCount)
    {
        ulong totalRows = 0;
        foreach (var stripe in stripes)
        {
            totalRows += stripe.RowCount;
        }

        if (types.Count == 0 || types[0].Kind != StructKind || totalRows != rowCount)
        {
            throw new FormatException("ORC root type or row count is invalid.");
        }

        for (var index = 0; index < types.Count; index++)
        {
            var type = types[index];
            ValidateShape(type);

            foreach (var child in type.Children)
            {
                if (child <= (ulong)index || child >= (ulong)types.Count)
                {
                    throw new FormatException("Invalid ORC child type reference.");
                }
            }
        }
    }

    /// <summary>Validates compound cardinality.</summary>
    /// <param name="type">Type.</param>
    /// <exception cref="FormatException">Invalid shape.</exception>
    private static void ValidateShape(OrcType type)
    {
        if ((type.Kind == StructKind && type.FieldNames.Count != type.Children.Count)
            || (type.Kind == ListKind && type.Children.Count != 1)
            || (type.Kind == MapKind && type.Children.Count != SecondField))
        {
            throw new FormatException("Invalid ORC compound type shape.");
        }
    }

    /// <summary>Reads bounded protobuf fields, skipping supported unknown wire types.</summary>
    /// <param name="bytes">Input.</param>
    /// <returns>Parsed fields.</returns>
    /// <exception cref="FormatException">Malformed protobuf.</exception>
    private static Dictionary<int, List<object>> Parse(ReadOnlySpan<byte> bytes)
    {
        var fields = new Dictionary<int, List<object>>();
        var position = 0;
        while (position < bytes.Length)
        {
            var (field, wire) = FieldKey(bytes, ref position);
            object value;
            if (wire == 0)
            {
                value = Varint(bytes, ref position);
            }
            else
            {
                var length = CheckedLength(wire, bytes, ref position);
                value = wire switch
                {
                    1 => BinaryPrimitives.ReadDoubleLittleEndian(bytes[position..]),
                    FifthField => BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]),
                    _ => bytes.Slice(position, length).ToArray(),
                };
                position += length;
            }

            ref var values = ref CollectionsMarshal.GetValueRefOrAddDefault(fields, field, out _);
            values ??= [];
            values.Add(value);
        }

        return fields;
    }

    /// <summary>Reads a validated field identifier and wire type.</summary>
    /// <param name="bytes">Message data.</param>
    /// <param name="position">Cursor before the tag.</param>
    /// <returns>Field and wire type.</returns>
    /// <exception cref="FormatException">Invalid identifier.</exception>
    private static (int Field, ulong Wire) FieldKey(ReadOnlySpan<byte> bytes, ref int position)
    {
        var key = Varint(bytes, ref position);
        if (key >> ThirdField is 0 or > MaximumField)
        {
            throw new FormatException("Invalid protobuf field number.");
        }

        return ((int)(key >> ThirdField), key & VarintBits);
    }

    /// <summary>Validates the payload before slicing it.</summary>
    /// <param name="wire">Wire type.</param>
    /// <param name="bytes">Message data.</param>
    /// <param name="position">Cursor before the length prefix.</param>
    /// <returns>Payload length.</returns>
    /// <exception cref="FormatException">Truncated field.</exception>
    private static int CheckedLength(ulong wire, ReadOnlySpan<byte> bytes, ref int position)
    {
        var length = FieldLength(wire, bytes, ref position);
        return length > (ulong)(bytes.Length - position) ? throw new FormatException("Truncated protobuf field.") : (int)length;
    }

    /// <summary>Resolves a fixed or length-delimited protobuf field.</summary>
    /// <param name="wire">Protobuf wire type.</param>
    /// <param name="bytes">Input containing a possible length prefix.</param>
    /// <param name="position">Cursor immediately after the key.</param>
    /// <returns>Number of payload bytes.</returns>
    /// <exception cref="FormatException">The wire type is unsupported.</exception>
    private static ulong FieldLength(ulong wire, ReadOnlySpan<byte> bytes, ref int position)
    {
        if (wire == 1)
        {
            return Fixed64Bytes;
        }

        if (wire == SecondField)
        {
            return Varint(bytes, ref position);
        }

        if (wire == FifthField)
        {
            return FourthField;
        }

        throw new FormatException("Unsupported protobuf wire type.");
    }

    /// <summary>Reads an unsigned protobuf integer with overflow validation.</summary>
    /// <param name="bytes">Input.</param>
    /// <param name="position">Cursor.</param>
    /// <returns>Integer value.</returns>
    /// <exception cref="FormatException">Malformed protobuf.</exception>
    private static ulong Varint(ReadOnlySpan<byte> bytes, ref int position)
    {
        ulong value = 0;
        var shift = 0;
        while (true)
        {
            if (position >= bytes.Length)
            {
                throw new FormatException("Truncated protobuf integer.");
            }

            var next = bytes[position];
            position++;
            if (shift == FinalShift && next > 1)
            {
                throw new FormatException("Overflowing protobuf integer.");
            }

            value |= (ulong)(next & ValueMask) << shift;
            if (next < ContinuationBit)
            {
                return value;
            }

            shift += VarintBits;
        }
    }

    /// <summary>Gets an optional scalar using protobuf last-value semantics.</summary>
    /// <param name="fields">Input.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Scalar value.</returns>
    /// <exception cref="FormatException">Malformed protobuf.</exception>
    private static ulong Number(Dictionary<int, List<object>> fields, int field) =>
        !fields.TryGetValue(field, out var values) ? 0 : ReadNumber(values[^1]);

    /// <summary>Checks a scalar value.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Integer.</returns>
    /// <exception cref="FormatException">Wrong wire type.</exception>
    private static ulong ReadNumber(object value) => value is ulong number ? number : throw new FormatException("Expected protobuf integer.");

    /// <summary>Gets repeated field values.</summary>
    /// <param name="fields">Input.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Repeated values.</returns>
    private static List<object> Values(Dictionary<int, List<object>> fields, int field) =>
        fields.TryGetValue(field, out var values) ? values : [];

    /// <summary>Checks a length-delimited value.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Bytes.</returns>
    /// <exception cref="FormatException">Malformed protobuf.</exception>
    private static byte[] Bytes(object value) => value as byte[] ?? throw new FormatException("Expected protobuf bytes.");
}
