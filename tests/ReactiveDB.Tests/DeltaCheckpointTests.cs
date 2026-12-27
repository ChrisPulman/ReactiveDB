// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks checkpoint selection and the rules for inconsistent checkpoints.</summary>
public sealed class DeltaCheckpointTests
{
    /// <summary>Content that is not a valid checkpoint.</summary>
    private const string Damaged = "damaged";

    /// <summary>Reader version with table features.</summary>
    private const int ReaderVersion = 3;

    /// <summary>Writer version with table features.</summary>
    private const int WriterVersion = 7;

    /// <summary>Checkpoint protocol column.</summary>
    private const string ProtocolColumn = "protocol";

    /// <summary>File path field.</summary>
    private const string PathField = "path";

    /// <summary>File action column.</summary>
    private const string AddColumn = "add";

    /// <summary>Partition map field.</summary>
    private const string PartitionField = "partitionValues";

    /// <summary>Checkpoint version column.</summary>
    private const string VersionColumn = "checkpointMetadata";

    /// <summary>Sidecar reference column.</summary>
    private const string SidecarColumn = "sidecar";

    /// <summary>Sidecar size field.</summary>
    private const string SizeField = "sizeInBytes";

    /// <summary>Reader version field.</summary>
    private const string ReaderField = "minReaderVersion";

    /// <summary>Writer version field.</summary>
    private const string WriterField = "minWriterVersion";

    /// <summary>Reader features field.</summary>
    private const string FeaturesField = "readerFeatures";

    /// <summary>Sidecar file name.</summary>
    private const string SidecarName = "part.parquet";

    /// <summary>A checkpoint replaces only the commits up to its own version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesLaterCommits()
    {
        var table = Unique(
            DeltaLogFixture.CheckpointMetadata,
            DeltaLogFixture.Protocol,
            DeltaLogFixture.Metadata,
            string.Empty,
            DeltaLogFixture.Add,
            """{"remove":{"path":"old.parquet"}}""",
            """{"txn":{"appId":"a","version":1}}""");
        table.Write(DeltaLogFixture.NextCommit, """{"add":{"path":"next.parquet"}}""");

        await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
        await Assert.That((await DeltaLogFixture.LoadAsync(table, 1)).ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath, "next.parquet"]);
        _ = table.Files.Remove(DeltaLogFixture.NextCommit);
        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table, 1)).Throws<FormatException>().WithMessageContaining("does not contain commit 1");
    }

    /// <summary>Names that are not complete checkpoints of the requested versions are ignored.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("_last_checkpoint")]
    [Arguments("0000000000000000000x.checkpoint.parquet")]
    [Arguments("00000000000000000001.checkpoint.parquet")]
    [Arguments("00000000000000000000.checkpoint.orc")]
    [Arguments("00000000000000000000.checkpoint.not-an-identifier.json")]
    [Arguments("00000000000000000000.checkpoint.6374b053-df23-479b-b2cf-c9c550132b49.orc")]
    [Arguments("00000000000000000000.checkpoint.0000000001.0000000002.parquet")]
    [Arguments("00000000000000000000.checkpoint.0000000000.0000000001.parquet")]
    [Arguments("00000000000000000000.checkpoint.0000000002.0000000001.parquet")]
    [Arguments("00000000000000000000.checkpoint.000000000x.0000000001.parquet")]
    [Arguments("00000000000000000000.checkpoint.0000000001.000000000x.parquet")]
    [Arguments("00000000000000000000.checkpoint.1.0000000001.parquet")]
    [Arguments("00000000000000000000.checkpoint.0000000001.1.parquet")]
    [Arguments("00000000000000000000.crc")]
    [Arguments("00000000000000000000.checkpoint.a.b.c.parquet")]
    [Arguments("00000000000000000000.checkpoint.not-an-identifier.parquet")]
    [Arguments("00000000000000000000.checkpoint")]
    [Arguments("00000000000000000000.checkpoint.0000000001.0000000001.json")]
    public async Task IgnoresOtherNames(string name)
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add);
        table.Write($"_delta_log/{name}", Damaged);

        await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
    }

    /// <summary>The choice between checkpoints of one version does not depend on the listing order.</summary>
    /// <param name="isReversed">Whether the listing is reversed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SelectsOneCheckpointInAnyOrder(bool isReversed)
    {
        const string first = DeltaLogFixture.UniqueCheckpoint;
        var second = first.Replace("6374", "7374", StringComparison.Ordinal);
        var table = Unique(DeltaLogFixture.CheckpointMetadata, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add);
        table.Write(second, Damaged);
        string[] names = [Path.GetFileName(first), Path.GetFileName(second), Path.GetFileName(first)];
        if (isReversed)
        {
            names = [names[1], names[0], names[1]];
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, (_, _) => names.ToAsyncEnumerable(), CancellationToken.None);

        await Assert.That(snapshot.ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
        table.Write(first, Damaged);
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, (_, _) => names.ToAsyncEnumerable(), CancellationToken.None)).Throws<System.Text.Json.JsonException>();
    }

    /// <summary>A repeated part name does not complete a multi-part checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedPartIsNotComplete()
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add);
        string[] names = ["00000000000000000000.json", "00000000000000000000.checkpoint.0000000001.0000000002.parquet", "00000000000000000000.checkpoint.0000000001.0000000002.parquet"];

        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, (_, _) => names.ToAsyncEnumerable(), CancellationToken.None);

        await Assert.That(snapshot.ActiveFiles.Count).IsEqualTo(1);
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Inconsistent V2 checkpoints are errors, also when the JSON log is complete.</summary>
    /// <param name="line">Replaced checkpoint line.</param>
    /// <param name="replacement">New checkpoint line.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DeltaLogFixture.CheckpointMetadata, "", "requires a checkpointMetadata")]
    [Arguments(DeltaLogFixture.CheckpointMetadata, """{"checkpointMetadata":{"version":1}}""", "does not match")]
    [Arguments(DeltaLogFixture.CheckpointMetadata, """{"checkpointMetadata":{"version":"0"}}""", "integer version")]
    [Arguments(DeltaLogFixture.CheckpointMetadata, """{"checkpointMetadata":{"version":0.5}}""", "integer version")]
    [Arguments(DeltaLogFixture.CheckpointMetadata, """{"checkpointMetadata":{}}""", "'version'")]
    [Arguments(DeltaLogFixture.CheckpointMetadata, $"{DeltaLogFixture.CheckpointMetadata}\n{DeltaLogFixture.CheckpointMetadata}", "repeats its checkpointMetadata")]
    [Arguments(DeltaLogFixture.Add, $"{DeltaLogFixture.Add}\n{DeltaLogFixture.Add}", "repeats a live file")]
    [Arguments(DeltaLogFixture.Protocol, $"{DeltaLogFixture.Protocol}\n{DeltaLogFixture.Protocol}", "repeats its protocol")]
    [Arguments(DeltaLogFixture.Metadata, $"{DeltaLogFixture.Metadata}\n{DeltaLogFixture.Metadata}", "repeats its protocol")]
    [Arguments(DeltaLogFixture.Protocol, "", "requires protocol and metadata")]
    [Arguments(DeltaLogFixture.Metadata, "", "requires protocol and metadata")]
    [Arguments(DeltaLogFixture.Add, "[]", "must be an object")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"a/b.parquet","sizeInBytes":1}}""", "without a directory")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"a%2Fb.parquet","sizeInBytes":1}}""", "without a directory")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"..","sizeInBytes":1}}""", "unsafe segment")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"C:%5Cb.parquet","sizeInBytes":1}}""", "safe relative")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"/b.parquet","sizeInBytes":1}}""", "safe relative")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":" ","sizeInBytes":1}}""", "safe relative")]
    [Arguments(DeltaLogFixture.Add, """{"sidecar":{"path":"b.parquet","sizeInBytes":1}}""" + "\n" + """{"sidecar":{"path":"b.parquet","sizeInBytes":1}}""", "distinct file names")]
    public async Task RejectsInconsistentCheckpoint(string line, string replacement, string message)
    {
        var table = Unique(DeltaLogFixture.CheckpointMetadata, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add);
        table.Write(DeltaLogFixture.Commit, string.Join('\n', DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add));
        await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles.Count).IsEqualTo(1);
        table.Replace(DeltaLogFixture.UniqueCheckpoint, line, replacement);

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>A V2 checkpoint needs its table feature.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresCheckpointFeature()
    {
        var table = Unique(DeltaLogFixture.CheckpointMetadata, DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata);

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<NotSupportedException>().WithMessageContaining("v2Checkpoint");
    }

    /// <summary>A sidecar must have its declared size and hold only file actions.</summary>
    /// <param name="column">Sidecar column.</param>
    /// <param name="excess">Difference between the declared and the real size.</param>
    /// <param name="isValid">Whether the sidecar is valid.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AddColumn, 0, true)]
    [Arguments(AddColumn, 1, false)]
    [Arguments("txn", 0, false)]
    public async Task ReadsSidecar(string column, int excess, bool isValid)
    {
        var sidecar = await LakehouseFixture.ParquetAsync([ParquetField.Struct(column, [ParquetField.Scalar(PathField, typeof(string))])], Row(column, Row(PathField, DeltaLogFixture.DataPath)));
        var action = SidecarAction(sidecar.Length + excess);
        var table = Unique(DeltaLogFixture.CheckpointMetadata, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, action);
        table.Files[$"_delta_log/_sidecars/{SidecarName}"] = sidecar;

        if (isValid)
        {
            await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
        }
        else
        {
            await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>().WithMessageContaining("sidecar");
        }
    }

    /// <summary>A classic checkpoint may use sidecars only as a V2 checkpoint, and a part can never be one.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="hasVersion">Whether the checkpoint has its version action.</param>
    /// <param name="message">Expected message part, or null for a valid checkpoint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DeltaLogFixture.Checkpoint, true, null)]
    [Arguments(DeltaLogFixture.Checkpoint, false, "requires a checkpointMetadata")]
    [Arguments("_delta_log/00000000000000000000.checkpoint.0000000001.0000000001.parquet", true, "does not match")]
    public async Task ReadsParquetVersionActions(string path, bool hasVersion, string? message)
    {
        const string version = "version";
        var sidecar = await LakehouseFixture.ParquetAsync([ParquetField.Struct(AddColumn, [ParquetField.Scalar(PathField, typeof(string))])], Row(AddColumn, Row(PathField, DeltaLogFixture.DataPath)));
        var strings = ParquetField.Scalar("element", typeof(string));
        ParquetField[] fields =
        [
            ParquetField.Struct(VersionColumn, [ParquetField.Scalar(version, typeof(long))]),
            ParquetField.Struct(SidecarColumn, [ParquetField.Scalar(PathField, typeof(string)), ParquetField.Scalar(SizeField, typeof(long))]),
            ParquetField.Struct(ProtocolColumn, [.. ProtocolFields(), ParquetField.List("writerFeatures", strings)]),
            ParquetField.Struct("metaData", [ParquetField.Struct("format", [ParquetField.Scalar("provider", typeof(string))]), ParquetField.List("partitionColumns", strings)]),
        ];
        object?[] features = ["v2Checkpoint"];
        var table = new LakehouseFixture();
        table.Files[$"_delta_log/_sidecars/{SidecarName}"] = sidecar;
        var rows = new List<IReadOnlyDictionary<string, object?>>
        {
            Pad(fields, SidecarColumn, new Dictionary<string, object?> { [PathField] = SidecarName, [SizeField] = (long)sidecar.Length }),
            Pad(fields, ProtocolColumn, new Dictionary<string, object?> { [ReaderField] = ReaderVersion, [WriterField] = WriterVersion, [FeaturesField] = features, ["writerFeatures"] = features }),
            Pad(fields, "metaData", new Dictionary<string, object?> { ["format"] = Row("provider", "parquet"), ["partitionColumns"] = Array.Empty<object?>() }),
        };
        if (hasVersion)
        {
            rows.Add(Pad(fields, VersionColumn, Row(version, 0L)));
        }

        table.Files[path] = await LakehouseFixture.ParquetAsync(fields, [.. rows]);
        if (message is null)
        {
            await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
        }
        else
        {
            await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>().WithMessageContaining(message);
        }
    }

    /// <summary>Checkpoint columns with another physical type are errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnexpectedParquetTypes()
    {
        const double number = 1.5;
        var text = ParquetField.Scalar("value", typeof(string));
        var map = ParquetField.Map(PartitionField, ParquetField.Scalar("key", typeof(int)).AsRequired(), text);
        await RejectAsync("must be a record", ParquetField.Scalar(AddColumn, typeof(string)), "data.parquet");
        await RejectAsync("unexpected value type", ParquetField.Struct(AddColumn, [ParquetField.Scalar(PathField, typeof(double))]), Row(PathField, number));
        await RejectAsync("text keys", ParquetField.Struct(AddColumn, [map]), Row(PartitionField, new KeyValuePair<object, object?>[] { new(1, "a") }));
        await RejectAsync("action is empty", ParquetField.Struct(AddColumn, [ParquetField.Scalar(PathField, typeof(string))]), null);
    }

    /// <summary>Null partition values and null list elements stay null when they come from Parquet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsNullPartitionValue()
    {
        var text = ParquetField.Scalar("value", typeof(string));
        var map = ParquetField.Map(PartitionField, ParquetField.Scalar("key", typeof(string)).AsRequired(), text);
        var add = ParquetField.Struct(AddColumn, [ParquetField.Scalar(PathField, typeof(string)), map]);
        KeyValuePair<object, object?>[] values = [new("p", null)];
        var file = new Dictionary<string, object?> { [PathField] = DeltaLogFixture.DataPath, [PartitionField] = values };
        var sidecar = await LakehouseFixture.ParquetAsync([add], Row(AddColumn, file));
        const string metadata = """{"metaData":{"format":{"provider":"parquet"},"""
            + """ "schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"p\",\"type\":\"string\"}]}","partitionColumns":["p"],"configuration":{}}}""";
        var table = Unique(DeltaLogFixture.CheckpointMetadata, DeltaLogFixture.Protocol, metadata, SidecarAction(sidecar.Length));
        table.Files[$"_delta_log/_sidecars/{SidecarName}"] = sidecar;

        var snapshot = await DeltaLogFixture.LoadAsync(table);

        await Assert.That(LakehouseFixture.Describe(snapshot.GetPartitionValues(DeltaLogFixture.DataPath))).IsEqualTo("{p:null}");
        var protocol = new Dictionary<string, object?> { [ReaderField] = ReaderVersion, [WriterField] = WriterVersion, [FeaturesField] = new object?[] { null } };
        await RejectAsync("unique nonempty string", ParquetField.Struct(ProtocolColumn, ProtocolFields()), protocol);
    }

    /// <summary>Creates the protocol version and reader feature fields.</summary>
    /// <returns>The fields.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ParquetField[] ProtocolFields() =>
        [ParquetField.Scalar(ReaderField, typeof(int)), ParquetField.Scalar(WriterField, typeof(int)), ParquetField.List(FeaturesField, ParquetField.Scalar("element", typeof(string)))];

    /// <summary>Creates a sidecar action.</summary>
    /// <param name="size">Declared size.</param>
    /// <returns>The action.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string SidecarAction(int size) => $$$"""{"sidecar":{"path":"{{{SidecarName}}}","sizeInBytes":{{{size}}}}}""";

    /// <summary>Checks that one checkpoint row is an error.</summary>
    /// <param name="message">Expected message part.</param>
    /// <param name="field">Checkpoint column.</param>
    /// <param name="value">Column value.</param>
    /// <returns>Completion.</returns>
    private static async Task RejectAsync(string message, ParquetField field, object? value)
    {
        var table = new LakehouseFixture();
        table.Files[DeltaLogFixture.Checkpoint] = await LakehouseFixture.ParquetAsync([field], Row(field.Name, value));
        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Creates a table that has only a V2 checkpoint.</summary>
    /// <param name="actions">Checkpoint lines.</param>
    /// <returns>The table.</returns>
    private static LakehouseFixture Unique(params string[] actions)
    {
        var table = new LakehouseFixture();
        table.Write(DeltaLogFixture.UniqueCheckpoint, string.Join('\n', actions));
        return table;
    }

    /// <summary>Creates a record with one field.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="value">Field value.</param>
    /// <returns>The record.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(string name, object? value) => new() { [name] = value };

    /// <summary>Creates a checkpoint row with one action and null for the other columns.</summary>
    /// <param name="fields">Checkpoint columns.</param>
    /// <param name="name">Action name.</param>
    /// <param name="value">Action.</param>
    /// <returns>The row.</returns>
    private static Dictionary<string, object?> Pad(ParquetField[] fields, string name, object? value)
    {
        var row = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            row.Add(field.Name, field.Name == name ? value : null);
        }

        return row;
    }
}
