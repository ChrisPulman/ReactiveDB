#:package Apache.Arrow@23.0.0
#:package Apache.Arrow.Compression@23.0.0
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

// Regenerates the Arrow IPC reader fixtures with the independent Apache Arrow C# implementation.
// Copy this file to an empty directory outside the repository, then run: dotnet run Generate.cs -- <output directory>
using Apache.Arrow;
using Apache.Arrow.Compression;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;

var output = args[0];
Directory.CreateDirectory(output);

var schema = new Schema.Builder()
    .Field(f => f.Name("i32").DataType(Int32Type.Default).Nullable(true))
    .Field(f => f.Name("u64").DataType(UInt64Type.Default).Nullable(false))
    .Field(f => f.Name("i8").DataType(Int8Type.Default).Nullable(true))
    .Field(f => f.Name("i16").DataType(Int16Type.Default).Nullable(true))
    .Field(f => f.Name("i64").DataType(Int64Type.Default).Nullable(true))
    .Field(f => f.Name("u8").DataType(UInt8Type.Default).Nullable(true))
    .Field(f => f.Name("u16").DataType(UInt16Type.Default).Nullable(true))
    .Field(f => f.Name("u32").DataType(UInt32Type.Default).Nullable(true))
    .Field(f => f.Name("flag").DataType(BooleanType.Default).Nullable(true))
    .Field(f => f.Name("text").DataType(StringType.Default).Nullable(true))
    .Metadata("producer", "Apache.Arrow 23.0.0")
    .Build();

RecordBatch Batch(int?[] i32, ulong[] u64, sbyte?[] i8, short?[] i16, long?[] i64, byte?[] u8, ushort?[] u16, uint?[] u32, bool?[] flag, string?[] text)
{
    var a = new Int32Array.Builder(); foreach (var v in i32) { if (v is { } x) a.Append(x); else a.AppendNull(); }
    var b = new UInt64Array.Builder(); foreach (var v in u64) b.Append(v);
    var c = new Int8Array.Builder(); foreach (var v in i8) { if (v is { } x) c.Append(x); else c.AppendNull(); }
    var d = new Int16Array.Builder(); foreach (var v in i16) { if (v is { } x) d.Append(x); else d.AppendNull(); }
    var e = new Int64Array.Builder(); foreach (var v in i64) { if (v is { } x) e.Append(x); else e.AppendNull(); }
    var f = new UInt8Array.Builder(); foreach (var v in u8) { if (v is { } x) f.Append(x); else f.AppendNull(); }
    var g = new UInt16Array.Builder(); foreach (var v in u16) { if (v is { } x) g.Append(x); else g.AppendNull(); }
    var h = new UInt32Array.Builder(); foreach (var v in u32) { if (v is { } x) h.Append(x); else h.AppendNull(); }
    var i = new BooleanArray.Builder(); foreach (var v in flag) { if (v is { } x) i.Append(x); else i.AppendNull(); }
    var j = new StringArray.Builder(); foreach (var v in text) { if (v is null) j.AppendNull(); else j.Append(v); }
    return new RecordBatch(schema, [a.Build(), b.Build(), c.Build(), d.Build(), e.Build(), f.Build(), g.Build(), h.Build(), i.Build(), j.Build()], text.Length);
}

var first = Batch(
    [1, null, int.MinValue],
    [ulong.MaxValue, 0, 1],
    [sbyte.MinValue, null, sbyte.MaxValue],
    [short.MinValue, null, short.MaxValue],
    [long.MinValue, null, long.MaxValue],
    [byte.MaxValue, null, 0],
    [ushort.MaxValue, null, 0],
    [uint.MaxValue, null, 0],
    [true, false, null],
    ["a", "", null]);
var empty = Batch([], [], [], [], [], [], [], [], [], []);
var n = 11;
var wide = Batch(
    Enumerable.Range(0, n).Select(x => x % 3 == 0 ? (int?)null : x).ToArray(),
    Enumerable.Range(0, n).Select(x => (ulong)x).ToArray(),
    Enumerable.Range(0, n).Select(x => (sbyte?)(x - 5)).ToArray(),
    Enumerable.Range(0, n).Select(x => (short?)null).ToArray(),
    Enumerable.Range(0, n).Select(x => (long?)(x * 1_000_000_000_000L)).ToArray(),
    Enumerable.Range(0, n).Select(x => (byte?)x).ToArray(),
    Enumerable.Range(0, n).Select(x => (ushort?)x).ToArray(),
    Enumerable.Range(0, n).Select(x => (uint?)x).ToArray(),
    Enumerable.Range(0, n).Select(x => x % 4 == 1 ? (bool?)null : x % 2 == 0).ToArray(),
    Enumerable.Range(0, n).Select(x => x % 5 == 4 ? null : x == 7 ? "東京😀" : new string('x', x)).ToArray());

void WriteStream(string name, Schema s, IEnumerable<RecordBatch> batches, IpcOptions? options = null)
{
    using var stream = File.Create(Path.Combine(output, name));
    using var writer = new ArrowStreamWriter(stream, s, leaveOpen: true, options);
    foreach (var batch in batches) writer.WriteRecordBatch(batch);
    writer.WriteEnd();
}

WriteStream("primitives.arrows", schema, [first, empty, wide]);
using (var s0 = File.Create(Path.Combine(output, "schema-only.arrows"))) using (var w0 = new ArrowStreamWriter(s0, schema, leaveOpen: true)) { w0.WriteStart(); w0.WriteEnd(); }
WriteStream("eos-only.arrows", schema, []);
WriteStream("zstd.arrows", schema, [first], new IpcOptions { CompressionCodecFactory = new CompressionCodecFactory(), CompressionCodec = CompressionCodecType.Zstd });
WriteStream("lz4.arrows", schema, [first], new IpcOptions { CompressionCodecFactory = new CompressionCodecFactory(), CompressionCodec = CompressionCodecType.Lz4Frame });

using (var stream = File.Create(Path.Combine(output, "primitives.arrow")))
using (var writer = new ArrowFileWriter(stream, schema, leaveOpen: true))
{
    writer.WriteRecordBatch(first);
    writer.WriteEnd();
}

var floats = new Schema.Builder()
    .Field(f => f.Name("f16").DataType(HalfFloatType.Default).Nullable(true))
    .Field(f => f.Name("f32").DataType(FloatType.Default).Nullable(true))
    .Field(f => f.Name("f64").DataType(DoubleType.Default).Nullable(true))
    .Field(f => f.Name("required").DataType(DoubleType.Default).Nullable(false))
    .Build();
var f16 = new HalfFloatArray.Builder();
foreach (var v in new Half[] { BitConverter.UInt16BitsToHalf(0x8000), Half.Zero, Half.MaxValue, Half.MinValue, Half.Epsilon, BitConverter.UInt16BitsToHalf(0x7E01), Half.PositiveInfinity, Half.NegativeInfinity }) f16.Append(v);
f16.AppendNull();
var f32 = new FloatArray.Builder();
foreach (var v in new[] { -0.0f, 0.0f, float.MaxValue, float.MinValue, float.Epsilon, BitConverter.Int32BitsToSingle(0x7FC00001), float.PositiveInfinity, float.NegativeInfinity }) f32.Append(v);
f32.AppendNull();
var f64 = new DoubleArray.Builder();
foreach (var v in new[] { -0.0, 0.0, double.MaxValue, double.MinValue, double.Epsilon, BitConverter.Int64BitsToDouble(0x7FF8000000000001), double.PositiveInfinity, double.NegativeInfinity }) f64.Append(v);
f64.AppendNull();
var required = new DoubleArray.Builder();
for (var x = 0; x < 9; x++) required.Append(x + 0.5);
var emptyFloats = new RecordBatch(floats, [new HalfFloatArray.Builder().Build(), new FloatArray.Builder().Build(), new DoubleArray.Builder().Build(), new DoubleArray.Builder().Build()], 0);
WriteStream("floats.arrows", floats, [new RecordBatch(floats, [f16.Build(), f32.Build(), f64.Build(), required.Build()], 9), emptyFloats]);

var dates = new Schema.Builder().Field(f => f.Name("day").DataType(Date32Type.Default).Nullable(true)).Build();
WriteStream("date32.arrows", dates, [new RecordBatch(dates, [new Date32Array.Builder().Append(new DateTime(2024, 2, 29)).AppendNull().Build()], 2)]);

var dictionaryType = new DictionaryType(Int32Type.Default, StringType.Default, false);
var dictSchema = new Schema.Builder().Field(f => f.Name("tag").DataType(dictionaryType).Nullable(true)).Build();
var dictionary = new DictionaryArray(dictionaryType, new Int32Array.Builder().Append(0).Append(1).Append(0).Build(), new StringArray.Builder().Append("x").Append("y").Build());
WriteStream("dictionary.arrows", dictSchema, [new RecordBatch(dictSchema, [dictionary], 3)]);

var large = new Schema.Builder().Field(f => f.Name("big").DataType(LargeStringType.Default).Nullable(true)).Build();
WriteStream("large-utf8.arrows", large, [new RecordBatch(large, [new LargeStringArray.Builder().Append("z").Build()], 1)]);

var smoke = new Schema.Builder()
    .Field(f => f.Name("id").DataType(Int32Type.Default).Nullable(false))
    .Field(f => f.Name("label").DataType(StringType.Default).Nullable(true))
    .Field(f => f.Name("flag").DataType(BooleanType.Default).Nullable(true))
    .Field(f => f.Name("ratio").DataType(DoubleType.Default).Nullable(true))
    .Field(f => f.Name("scale").DataType(FloatType.Default).Nullable(true))
    .Build();
WriteStream("smoke.arrows", smoke, [new RecordBatch(smoke, [
    new Int32Array.Builder().Append(1).Append(2).Build(),
    new StringArray.Builder().Append("東京").AppendNull().Build(),
    new BooleanArray.Builder().Append(true).Append(false).Build(),
    new DoubleArray.Builder().Append(-0.0).Append(double.PositiveInfinity).Build(),
    new FloatArray.Builder().Append(float.NaN).AppendNull().Build()], 2)]);

foreach (var file in Directory.GetFiles(output).Order())
{
    Console.WriteLine($"{Path.GetFileName(file)} {new FileInfo(file).Length}");
}

