// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Reads snapshot rows through actual Avro manifests and Parquet data bytes.</summary>
public sealed class IcebergOcfCoverageTests
{
    /// <summary>Fixture data resolver key.</summary>
    private const string DataPath = "data";

    /// <summary>Fixture column name.</summary>
    private const string ValueName = "value";

    /// <summary>Avro continuation bit.</summary>
    private const int Continuation = 128;

    /// <summary>Avro payload mask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Avro payload bits.</summary>
    private const int PayloadBits = 7;

    /// <summary>Avro synchronization marker size.</summary>
    private const int SyncSize = 16;

    /// <summary>Reads built-in manifest decoding and both completed and disposed row iterators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsSnapshotRows()
    {
        const string listSchema = """{"type":"record","name":"list","fields":[{"name":"manifest_path","type":"string"}]}""";
        const string manifestSchema = """{"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"data_file","type":{"type":"record","name":"file","fields":[{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        await using var parquet = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { [ValueName] = 1 }];
        await Parquet.WriteFieldsAsync(input.ToAsyncEnumerable(), [ParquetField.Scalar(ValueName, typeof(int))], parquet, CancellationToken.None);
        await using var listRow = new MemoryStream();
        WriteText(listRow, "manifest");
        await using var manifestRow = new MemoryStream();
        WriteLong(manifestRow, 0);
        WriteText(manifestRow, DataPath);
        WriteText(manifestRow, "PARQUET");
        WriteLong(manifestRow, 1);
        WriteLong(manifestRow, parquet.Length);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["list"] = Ocf(listSchema, listRow.ToArray()),
            ["manifest"] = Ocf(manifestSchema, manifestRow.ToArray()),
            [DataPath] = parquet.ToArray(),
        };
        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[key], false));
        }

        var snapshot = new IcebergSnapshot(1, "list", null);
        var first = await IcebergTable.ReadAsync(snapshot, Resolve, CancellationToken.None).FirstAsync();
        await Assert.That(first[ValueName]).IsEqualTo(1);
        var rows = await IcebergTable.ReadAsync(snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var descriptors = await IcebergTable.ReadDataFilesAsync(snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(descriptors[0].RecordCount).IsEqualTo(1L);
        using var execution = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var rowCount = 0;
        await foreach (var row in IcebergTable.ReadAsync(snapshot, Resolve, execution.Token).WithCancellation(enumeration.Token))
        {
            await Assert.That(row[ValueName]).IsEqualTo(1);
            rowCount++;
        }

        await Assert.That(rowCount).IsEqualTo(1);
        var fileCount = 0;
        await foreach (var file in IcebergTable.ReadDataFilesAsync(snapshot, Resolve, execution.Token).WithCancellation(enumeration.Token))
        {
            await Assert.That(file.Path).IsEqualTo(DataPath);
            fileCount++;
        }

        await Assert.That(fileCount).IsEqualTo(1);
    }

    /// <summary>Creates a one-record uncompressed Avro object container.</summary>
    /// <param name="schema">Embedded record schema.</param>
    /// <param name="record">Encoded record.</param>
    /// <returns>Container bytes.</returns>
    private static byte[] Ocf(string schema, byte[] record)
    {
        using var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, 1);
        WriteText(output, "avro.schema");
        WriteText(output, schema);
        WriteLong(output, 0);
        var sync = new byte[SyncSize];
        output.Write(sync);
        WriteLong(output, 1);
        WriteLong(output, record.Length);
        output.Write(record);
        output.Write(sync);
        return output.ToArray();
    }

    /// <summary>Writes Avro UTF-8 text.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Text.</param>
    private static void WriteText(Stream output, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a nonnegative Avro integer.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Nonnegative value.</param>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)value << 1;
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= PayloadBits;
        }

        output.WriteByte((byte)encoded);
    }
}
