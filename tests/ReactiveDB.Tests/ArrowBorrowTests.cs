// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Caller-owned columns and independent managed snapshots.</summary>
public sealed class ArrowBorrowTests
{
    /// <summary>The list column name.</summary>
    private const string ItemsName = "items";

    /// <summary>The scalar column name.</summary>
    private const string ValueName = "value";

    /// <summary>The binary child name.</summary>
    private const string BytesName = "bytes";

    /// <summary>Retains input columns, snapshots the schema, and detaches nested mutable data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BorrowsColumnsAndDetachesSlices()
    {
        var schema = new Dictionary<string, ArrowNestedType> { [ItemsName] = ArrowNestedType.List(ArrowNestedType.Scalar(typeof(byte[]))) };
        byte[] bytes = [1];
        object?[] items = [bytes];
        object?[] column = [null, items];
        object?[][] columns = [column];
        var batch = ArrowIpc.BorrowBatch(schema, columns, column.Length);
        var slice = batch.Slice(1, 1);
        var owned = slice.ToOwned();
        schema.Clear();
        columns[0] = [];
        await Assert.That(batch.IsBorrowed).IsTrue();
        await Assert.That(slice.IsBorrowed).IsTrue();
        await Assert.That(owned.IsBorrowed).IsFalse();
        await Assert.That(batch.GetName(0)).IsEqualTo(ItemsName);
        var result = (object?[])slice.GetValue(0, 0)!;
        ((byte[])result[0]!)[0] = 0;
        await Assert.That(bytes[0]).IsEqualTo((byte)1);

        // Reusing the caller's storage after detaching cannot change the owned result.
        bytes[0] = 0;
        column[1] = null;
        await Assert.That(((byte[])((object?[])owned.GetValue(0, 0)!)[0]!)[0]).IsEqualTo((byte)1);
        await Assert.That(owned.ToOwned().GetName(0)).IsEqualTo(ItemsName);
    }

    /// <summary>Exports borrowed windows using the normal stream and file paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportsBorrowedColumns()
    {
        var schema = new Dictionary<string, ArrowNestedType> { [ValueName] = ArrowNestedType.Scalar(typeof(int)) };
        object?[] values = [1, null];
        var batch = ArrowIpc.BorrowBatch(schema, [values], values.Length);
        await using var stream = new MemoryStream();
        await using var file = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteStreamAsync(batch, stream, CancellationToken.None)).IsEqualTo((long)values.Length);
        await Assert.That(await ArrowIpc.WriteFileAsync(batch, file, CancellationToken.None)).IsEqualTo((long)values.Length);
        stream.Position = 0;
        file.Position = 0;
        var read = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        var fileRead = await ArrowIpc.ReadFileBatchesAsync(file, CancellationToken.None).SingleAsync();
        await Assert.That(read.GetValue(0, 0)).IsEqualTo(1);
        await Assert.That(fileRead.GetValue(1, 0)).IsNull();
        await Assert.That(read.IsBorrowed).IsFalse();
        await Assert.That(batch.ToOwned().Length).IsEqualTo(values.Length);
    }

    /// <summary>Read-only struct wrappers preserve their values across copies and encoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BorrowsReadOnlyStructs()
    {
        var children = new Dictionary<string, ArrowNestedType> { [BytesName] = ArrowNestedType.Scalar(typeof(byte[])) };
        var schema = new Dictionary<string, ArrowNestedType> { ["record"] = ArrowNestedType.Struct(children) };
        byte[] bytes = [1];
        const string extra = "extra";
        var fields = new Dictionary<string, object?> { [BytesName] = bytes };
        fields.Add(extra, fields);
        var record = new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(fields);
        var batch = ArrowIpc.BorrowBatch(schema, [[record]], 1);
        var owned = batch.ToOwned();
        var copy = (Dictionary<string, object?>)batch.GetValue(0, 0)!;
        await Assert.That(copy.ContainsKey(extra)).IsFalse();
        ((byte[])copy[BytesName]!)[0] = 0;
        await Assert.That(bytes[0]).IsEqualTo((byte)1);
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch, output, CancellationToken.None);
        output.Position = 0;
        var read = await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(((byte[])((Dictionary<string, object?>)read.GetValue(0, 0)!)[BytesName]!)[0]).IsEqualTo((byte)1);
        bytes[0] = 0;
        await Assert.That(((byte[])((Dictionary<string, object?>)owned.GetValue(0, 0)!)[BytesName]!)[0]).IsEqualTo((byte)1);
    }

    /// <summary>Validates dimensions and values before returning a batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidInputs()
    {
        const int excessiveRows = 16_777_217;
        var scalar = ArrowNestedType.Scalar(typeof(int));
        var schema = new Dictionary<string, ArrowNestedType> { [ValueName] = scalar };
        await Assert.That(static () => ArrowIpc.BorrowBatch(null!, [], 0)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [], excessiveRows)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [], 0)).Throws<ArgumentException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [null!], 0)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [[]], 1)).Throws<ArgumentException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(schema, [["wrong"]], 1)).Throws<ArgumentException>();
        await Assert.That(() => ArrowIpc.BorrowBatch(new Dictionary<string, ArrowNestedType> { [string.Empty] = scalar }, [[]], 0)).Throws<ArgumentException>();
        await Assert.That(static () => ArrowIpc.BorrowBatch(new Dictionary<string, ArrowNestedType> { [ValueName] = null! }, [[]], 0)).Throws<ArgumentNullException>();
        var empty = ArrowIpc.BorrowBatch(new Dictionary<string, ArrowNestedType>(), [], 1);
        await Assert.That(empty.ToOwned().Length).IsEqualTo(1);
        await Assert.That(empty.ColumnCount).IsEqualTo(0);
        await Assert.That(ArrowIpc.BorrowBatch(schema, [[]], 0).ToOwned().Length).IsEqualTo(0);
    }

    /// <summary>Bounds metadata expansion before a batch can retain an oversized schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedSchema()
    {
        const int excessiveFields = 65_537;
        var scalar = ArrowNestedType.Scalar(typeof(int));
        var schema = new Dictionary<string, ArrowNestedType>();
        var columns = new object?[excessiveFields][];
        for (var index = 0; index < columns.Length; index++)
        {
            schema.Add(index.ToString(System.Globalization.CultureInfo.InvariantCulture), scalar);
            columns[index] = [];
        }

        await Assert.That(() => ArrowIpc.BorrowBatch(schema, columns, 0)).Throws<ArgumentException>();
    }
}
