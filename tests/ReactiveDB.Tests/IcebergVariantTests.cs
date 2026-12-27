// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks variant encodings that the independent files do not have, and damaged variants.</summary>
public sealed class IcebergVariantTests
{
    /// <summary>Stored typed value.</summary>
    private const int TypedNumber = 7;

    /// <summary>Metadata without field names.</summary>
    private const string NoNames = "010000";

    /// <summary>Metadata with the field names a and b.</summary>
    private const string TwoNames = "01020001026162";

    /// <summary>Variant column name.</summary>
    private const string Column = "v";

    /// <summary>Metadata field.</summary>
    private const string MetadataField = "metadata";

    /// <summary>Binary value field.</summary>
    private const string ValueField = "value";

    /// <summary>Typed value field.</summary>
    private const string TypedField = "typed_value";

    /// <summary>Binary null value.</summary>
    private static readonly byte[] BinaryNull = [0];

    /// <summary>Wide offsets and counts give the same values as narrow ones.</summary>
    /// <param name="metadata">Metadata in hexadecimal digits.</param>
    /// <param name="value">Value in hexadecimal digits.</param>
    /// <param name="expected">Expected JSON text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("C101000000000000000100000061", "1200000000", "{}")]
    [Arguments(TwoNames, "020200010002040C010C02", "{\"a\":1,\"b\":2}")]
    [Arguments(TwoNames, "420200000000010002040C010C02", "{\"a\":1,\"b\":2}")]
    [Arguments(NoNames, "030100020C05", "[5]")]
    [Arguments(NoNames, "130100000000020C05", "[5]")]
    [Arguments(NoNames, "0703000000020004000400", null)]
    public async Task ReadsWideSizes(string metadata, string value, string? expected)
    {
        if (expected is null)
        {
            await Assert.That(async () => await ReadAsync(metadata, value)).Throws<FormatException>();
        }
        else
        {
            await Assert.That(await ReadAsync(metadata, value)).IsEqualTo(expected);
        }
    }

    /// <summary>Damaged variants are errors.</summary>
    /// <param name="metadata">Metadata in hexadecimal digits.</param>
    /// <param name="value">Value in hexadecimal digits.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("020000", "00", "metadata version")]
    [Arguments("", "00", "truncated")]
    [Arguments("C1FFFFFFFF", "00", "size is too large")]
    [Arguments("C1FFFFFF7F", "00", "truncated")]
    [Arguments("0101000261", "00", "outside its value")]
    [Arguments("01020002016162", "00", "outside its value")]
    [Arguments(NoNames, "", "truncated")]
    [Arguments(NoNames, "FC", "primitive type 63")]
    [Arguments(NoNames, "2C000000", "truncated")]
    [Arguments(NoNames, "2CFFFFFF7F", "outside the supported range")]
    [Arguments(NoNames, "44FFFFFFFFFFFFFF7F", "outside the supported range")]
    [Arguments(NoNames, "05FF", "outside the supported range")]
    [Arguments(NoNames, "202701000000", "outside the supported range")]
    [Arguments(TwoNames, "02010200020C01", "unknown or repeated")]
    [Arguments(TwoNames, "020200000002040C010C02", "unknown or repeated")]
    public async Task RejectsDamagedValue(string metadata, string value, string message) =>
        await Assert.That(async () => await ReadAsync(metadata, value)).Throws<FormatException>().WithMessageContaining(message);

    /// <summary>Nesting beyond the engine limit is an error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsDeepNesting()
    {
        const int accepted = 20;
        const int rejected = 40;
        await Assert.That(await ReadAsync(NoNames, Nested(accepted))).IsEqualTo($"{new string('[', accepted)}null{new string(']', accepted)}");
        await Assert.That(static async () => await ReadAsync(NoNames, Nested(rejected))).Throws<FormatException>().WithMessageContaining("depth");
    }

    /// <summary>Typed parts combine with the binary part of an object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinesTypedParts()
    {
        var binary = Convert.FromHexString("02010000020C01");
        var part = ParquetField.Struct("b", [ParquetField.Scalar(ValueField, typeof(byte[])), ParquetField.Scalar(TypedField, typeof(int))]);
        var typed = ParquetField.Struct(TypedField, [part]);
        var number = new Dictionary<string, object?> { [ValueField] = null, [TypedField] = TypedNumber };
        var missing = new Dictionary<string, object?> { [ValueField] = null, [TypedField] = null };

        await Assert.That(await ReadAsync(typed, binary, Record("b", number))).IsEqualTo("{\"a\":1,\"b\":7}");
        await Assert.That(await ReadAsync(typed, null, Record("b", number))).IsEqualTo("{\"b\":7}");
        await Assert.That(await ReadAsync(typed, binary, Record("b", missing))).IsEqualTo("{\"a\":1}");
        await Assert.That(await ReadAsync(typed, null, null)).IsEqualTo("null");
        await Assert.That(async () => await ReadAsync(typed, [0], Record("b", number))).Throws<FormatException>().WithMessageContaining("must be an object");
        await Assert.That(async () => await ReadAsync(typed, Convert.FromHexString("02010100020C01"), Record("b", number))).Throws<FormatException>().WithMessageContaining("overlap");
        await Assert.That(async () => await ReadAsync(typed, binary, Record("b", null))).Throws<FormatException>().WithMessageContaining("typed Iceberg variant field");
        var scalar = ParquetField.Struct(TypedField, [ParquetField.Scalar("b", typeof(int))]);
        await Assert.That(async () => await ReadAsync(scalar, null, Record("b", 1))).Throws<FormatException>().WithMessageContaining("typed Iceberg variant field");
    }

    /// <summary>Typed lists and scalars keep their type, and cannot have a second binary value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTypedLists()
    {
        var element = ParquetField.Struct("element", [ParquetField.Scalar(ValueField, typeof(byte[])), ParquetField.Scalar(TypedField, typeof(string))]);
        var list = ParquetField.List(TypedField, element);
        object?[] items =
        [
            new Dictionary<string, object?> { [ValueField] = null, [TypedField] = "x" },
            new Dictionary<string, object?> { [ValueField] = BinaryNull, [TypedField] = null },
        ];
        var instant = ParquetField.Timestamp(TypedField, ParquetTimeUnit.Microseconds, true);
        var local = ParquetField.Timestamp(TypedField, ParquetTimeUnit.Microseconds, false);

        await Assert.That(await ReadAsync(list, null, items)).IsEqualTo("[\"x\",null]");
        await Assert.That(async () => await ReadAsync(list, [0], items)).Throws<FormatException>().WithMessageContaining("both as binary");
        await Assert.That(await ReadAsync(instant, null, DateTime.UnixEpoch)).IsEqualTo("1970-01-01T00:00:00.0000000+00:00");
        await Assert.That(await ReadAsync(local, null, DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified))).IsEqualTo("1970-01-01T00:00:00.0000000");
    }

    /// <summary>A group without variant fields is not a variant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOtherGroups()
    {
        await Assert.That(static async () => await ReadAsync([ParquetField.Scalar(ValueField, typeof(byte[]))], Record(ValueField, BinaryNull)))
            .Throws<FormatException>().WithMessageContaining("Variant");
        ParquetField[] fields = [ParquetField.Scalar(MetadataField, typeof(byte[])), ParquetField.Scalar(ValueField, typeof(string))];
        var record = new Dictionary<string, object?> { [MetadataField] = Convert.FromHexString(NoNames), [ValueField] = "x" };
        await Assert.That(async () => await ReadAsync(fields, record)).Throws<FormatException>().WithMessageContaining("must be binary");
    }

    /// <summary>Encodes nested arrays around a null value.</summary>
    /// <param name="depth">Number of arrays.</param>
    /// <returns>Value in hexadecimal digits.</returns>
    private static string Nested(int depth)
    {
        byte[] value = [0];
        for (var index = 0; index < depth; index++)
        {
            value = [0x07, 1, 0, 0, (byte)value.Length, (byte)(value.Length >> 8), .. value];
        }

        return Convert.ToHexString(value);
    }

    /// <summary>Creates a record with one field.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="value">Field value.</param>
    /// <returns>The record.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Record(string name, object? value) => new() { [name] = value };

    /// <summary>Reads one binary variant.</summary>
    /// <param name="metadata">Metadata in hexadecimal digits.</param>
    /// <param name="value">Value in hexadecimal digits.</param>
    /// <returns>JSON text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> ReadAsync(string metadata, string value) => ReadAsync(
        [ParquetField.Scalar(MetadataField, typeof(byte[])), ParquetField.Scalar(ValueField, typeof(byte[]))],
        new() { [MetadataField] = Convert.FromHexString(metadata), [ValueField] = Convert.FromHexString(value) });

    /// <summary>Reads one variant with a typed part.</summary>
    /// <param name="typed">Typed field.</param>
    /// <param name="binary">Binary value.</param>
    /// <param name="value">Typed value.</param>
    /// <returns>JSON text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> ReadAsync(ParquetField typed, byte[]? binary, object? value) => ReadAsync(
        [ParquetField.Scalar(MetadataField, typeof(byte[])), ParquetField.Scalar(ValueField, typeof(byte[])), typed],
        new() { [MetadataField] = Convert.FromHexString(TwoNames), [ValueField] = binary, [TypedField] = value });

    /// <summary>Reads one variant column.</summary>
    /// <param name="fields">Physical fields.</param>
    /// <param name="record">Physical record.</param>
    /// <returns>JSON text.</returns>
    private static async Task<string> ReadAsync(ParquetField[] fields, Dictionary<string, object?> record)
    {
        var table = new IcebergLineageFixture { Fields = """{"id":1,"name":"v","required":true,"type":"variant"}""" };
        table.AddData(await LakehouseFixture.ParquetAsync([ParquetField.Struct(Column, fields).WithFieldId(1)], new Dictionary<string, object?> { [Column] = record }), 1);
        var rows = await (await table.OpenAsync(new())).ToArrayAsync();
        return rows[0][Column]!.ToString()!;
    }
}
