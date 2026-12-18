// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
using System.Text.Json;
using System.Text.Json.Serialization;
using ReactiveDB;

const int UsageError = 2;

if (args.Length != 0)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run scripts/RecoveryDrill.cs (no arguments)");
    return UsageError;
}

var root = Path.Combine(Path.GetTempPath(), $"reactivedb-recovery-{Guid.NewGuid():N}");

_ = Directory.CreateDirectory(root);

var source = Path.Combine(root, "source.dbrx");

var backup = Path.Combine(root, "backup.dbrx");

var restored = Path.Combine(root, "restored.dbrx");

var damagedDatabase = Path.Combine(root, "damaged.dbrx");

var schema = new DatabaseSchema();

var token = CancellationToken.None;

try
{
    await using (var database = await DatabaseFile.OpenAsync(source, schema, token))
    {
        await database.ExecuteSqlAsync("CREATE TABLE drill (id INTEGER PRIMARY KEY, value VARCHAR)", token);
        await database.ExecuteSqlAsync("INSERT INTO drill VALUES (1, 'checkpoint')", token);
        await database.CheckpointAsync(token);
        await database.ExecuteSqlAsync("INSERT INTO drill VALUES (2, 'journal')", token);
        using var segments = Directory.EnumerateFiles($"{source}.wal").GetEnumerator();
        if (!segments.MoveNext())
        {
            throw new InvalidOperationException("Expected a published journal segment.");
        }

        try
        {
            _ = await DatabaseIntegrity.CheckAsync(source, schema, token);
            throw new InvalidOperationException("Integrity check unexpectedly acquired an occupied database lease.");
        }
        catch (IOException)
        {
            await VerifyAsync(database.Current);
            await Console.Out.WriteLineAsync("PASS: active writer lease rejected offline integrity check (IOException).");
        }

        await DatabaseBackup.WriteAsync(database.Current, backup, schema, token);
    }

    var damagedBytes = await File.ReadAllBytesAsync(backup, token);
    damagedBytes[0] ^= 1;
    await using (var damaged = new MemoryStream(damagedBytes, writable: false))
    {
        try
        {
            await DatabaseRestore.RestoreAsync(damaged, restored, schema, token);
            throw new InvalidOperationException("Restore accepted a damaged backup digest.");
        }
        catch (InvalidDataException)
        {
            using var staging = Directory.EnumerateFiles(root, "restored.dbrx.*.tmp").GetEnumerator();
            if (File.Exists(restored) || Path.Exists($"{restored}.wal") || staging.MoveNext())
            {
                throw new InvalidOperationException("Rejected restore left a checkpoint, journal or staging file.");
            }

            await Console.Out.WriteLineAsync("PASS: damaged backup digest rejected (InvalidDataException); only the destination lock sidecar may remain.");
        }
    }

    await VerifyAsync(await DatabaseIntegrity.CheckAsync(source, schema, token));
    await using (var reopened = await DatabaseFile.OpenAsync(source, schema, token))
    {
        await VerifyAsync(reopened.Current);
    }

    await using (var stream = File.OpenRead(backup))
    {
        await DatabaseRestore.RestoreAsync(stream, restored, schema, token);
    }

    using var publishedSegments = Directory.EnumerateFiles($"{source}.wal").GetEnumerator();
    if (!publishedSegments.MoveNext())
    {
        throw new InvalidOperationException("Expected a published journal segment for the corruption drill.");
    }

    var segmentPath = publishedSegments.Current;
    var damagedSegmentPath = Path.Combine($"{damagedDatabase}.wal", Path.GetFileName(segmentPath));
    _ = Directory.CreateDirectory($"{damagedDatabase}.wal");
    File.Copy(source, damagedDatabase);
    File.Copy(segmentPath, damagedSegmentPath);
    var validSegment = await File.ReadAllBytesAsync(damagedSegmentPath, token);
    await File.WriteAllBytesAsync(damagedSegmentPath, validSegment.AsMemory(0, validSegment.Length - 1), token);
    var damagedCheckpoint = await File.ReadAllBytesAsync(damagedDatabase, token);
    var truncatedSegment = await File.ReadAllBytesAsync(damagedSegmentPath, token);
    try
    {
        _ = await DatabaseIntegrity.CheckAsync(damagedDatabase, schema, token);
        throw new InvalidOperationException("Integrity check accepted a truncated published journal segment.");
    }
    catch (InvalidDataException)
    {
        var checkpointAfterFailure = await File.ReadAllBytesAsync(damagedDatabase, token);
        var segmentAfterFailure = await File.ReadAllBytesAsync(damagedSegmentPath, token);
        if (!damagedCheckpoint.AsSpan().SequenceEqual(checkpointAfterFailure)
            || !truncatedSegment.AsSpan().SequenceEqual(segmentAfterFailure))
        {
            throw new InvalidOperationException("Integrity check changed the damaged checkpoint or journal evidence.");
        }

        await Console.Out.WriteLineAsync("PASS: truncated published journal rejected without changing checkpoint or forensic WAL bytes (InvalidDataException).");
    }

    await VerifyAsync(await DatabaseIntegrity.CheckAsync(restored, schema, token));
    await using (var database = await DatabaseFile.OpenAsync(restored, schema, token))
    {
        await VerifyAsync(database.Current);
    }

    // An occupied destination must fail without replacing its verified contents.
    try
    {
        await using var stream = File.OpenRead(backup);
        await DatabaseRestore.RestoreAsync(stream, restored, schema, token);
        throw new InvalidOperationException("Restore unexpectedly replaced an existing database.");
    }
    catch (IOException)
    {
        await VerifyAsync(await DatabaseIntegrity.CheckAsync(restored, schema, token));
    }

    await VerifyRegistrationRecoveryAsync(root, token);

    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
    {
        await Console.Out.WriteLineAsync($"{Path.GetRelativePath(root, file)}: {new FileInfo(file).Length} bytes");
    }

    await Console.Out.WriteLineAsync("PASS: journal replay, integrity, backup, fresh restore, exact contents, and overwrite refusal.");
    return 0;
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync($"FAIL: {error}");
    return 1;
}
finally
{
    Directory.Delete(root, recursive: true);
    await Console.Out.WriteLineAsync($"Removed drill directory: {root}");
}

static async Task VerifyRegistrationRecoveryAsync(string root, CancellationToken token)
{
    const int ExpectedKey = 42;
    var path = Path.Combine(root, "typed.dbrx");
    var definition = new TableDefinition<int, int>("typed", static value => value);
    var schema = new DatabaseSchema().Register(definition, RecoveryDrill.DrillJsonContext.Default.Int32Array);
    long version;
    await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
    {
        version = await database.WriteAsync(
            async (transaction, cancellationToken) =>
            {
                await transaction.Create(definition).InsertAsync([ExpectedKey], cancellationToken);
            },
            token);
    }

    var original = await File.ReadAllBytesAsync(path, token);
    try
    {
        await using var unexpected = await DatabaseFile.OpenAsync(path, new(), token);
        throw new IOException("Open unexpectedly accepted an unregistered typed table.");
    }
    catch (InvalidOperationException)
    {
        var afterFailure = await File.ReadAllBytesAsync(path, token);
        using var staging = Directory.EnumerateFiles(root, "typed.dbrx.*.tmp").GetEnumerator();
        if (!original.AsSpan().SequenceEqual(afterFailure) || Path.Exists($"{path}.wal") || staging.MoveNext())
        {
            throw new InvalidOperationException("Failed open changed the typed checkpoint or left journal or staging files.");
        }
    }

    await using (var reopened = await DatabaseFile.OpenAsync(path, schema, token))
    {
        var snapshot = reopened.Current;
        var rows = snapshot.Open(definition).Current.Rows;
        if (snapshot.Version != version || rows.Count != 1 || !rows.TryGetValue(ExpectedKey, out var value) || value != ExpectedKey)
        {
            throw new InvalidOperationException("Retry with the registered schema did not recover the typed row and version.");
        }
    }

    await Console.Out.WriteLineAsync(
        "PASS: missing registration rejected (InvalidOperationException); checkpoint unchanged and retry recovered the typed row.".AsMemory(),
        token);

    await VerifyCheckpointCancellationAsync(root, path, definition, original, version, ExpectedKey, token);
}

static async Task VerifyCheckpointCancellationAsync(
    string root,
    string path,
    TableDefinition<int, int> definition,
    byte[] original,
    long version,
    int expectedKey,
    CancellationToken token)
{
    using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
    var context = new RecoveryDrill.DrillJsonContext(new() { Converters = { new RecoveryDrill.DrillJsonContext.CheckpointCancellationConverter(cancellation) } });
    var schema = new DatabaseSchema().Register(definition, context.Int32Array);
    await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
    {
        try
        {
            await database.CheckpointPagedAsync(cancellation.Token);
            throw new InvalidOperationException("Checkpoint unexpectedly published after the row encoder requested cancellation.");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == cancellation.Token && cancellation.IsCancellationRequested)
        {
        }
    }

    var afterCancellation = await File.ReadAllBytesAsync(path, token);
    using var staging = Directory.EnumerateFiles(root, "typed.dbrx.*.tmp").GetEnumerator();
    if (!original.AsSpan().SequenceEqual(afterCancellation) || Path.Exists($"{path}.wal") || staging.MoveNext())
    {
        throw new InvalidOperationException("Cancelled checkpoint changed published files or left a staging file.");
    }

    await using var reopened = await DatabaseFile.OpenAsync(path, schema, token);
    var rows = reopened.Current.Open(definition).Current.Rows;
    if (reopened.Current.Version != version || rows.Count != 1 || !rows.TryGetValue(expectedKey, out var value) || value != expectedKey)
    {
        throw new InvalidOperationException("Cancelled checkpoint did not preserve the committed row and version.");
    }

    await Console.Out.WriteLineAsync(
        "PASS: checkpoint cancelled during row encoding (OperationCanceledException); original checkpoint and row preserved.".AsMemory(),
        token);
}

// Checks the complete recovered row set.
static async Task VerifyAsync(DatabaseSnapshot snapshot)
{
    ArgumentNullException.ThrowIfNull(snapshot);
    const int ExpectedCount = 2;
    var count = 0;
    await foreach (var row in snapshot.QuerySql("SELECT id, value FROM drill ORDER BY id", CancellationToken.None))
    {
        count++;
        if (Convert.ToInt64(row["id"]) != count || !Equals(row["value"], count == 1 ? "checkpoint" : "journal"))
        {
            throw new InvalidOperationException("Recovered row content differs from the commit.");
        }
    }

    if (count != ExpectedCount)
    {
        throw new InvalidOperationException("Recovered row count differs from the commit.");
    }
}

namespace RecoveryDrill
{
    /// <summary>Source-generated metadata for the typed checkpoint drill.</summary>
    [JsonSerializable(typeof(int[]))]
    internal sealed partial class DrillJsonContext : JsonSerializerContext
    {
        /// <summary>Requests cancellation on writing the drill's typed row.</summary>
        /// <param name="cancellation">Checkpoint cancellation source.</param>
        internal sealed class CheckpointCancellationConverter(CancellationTokenSource cancellation) : JsonConverter<int>
        {
            /// <inheritdoc/>
            public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetInt32();

            /// <inheritdoc/>
            public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
            {
                writer.WriteNumberValue(value);
                cancellation.Cancel();
            }
        }
    }
}
