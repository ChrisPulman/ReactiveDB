// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
using ReactiveDB;

const int Capacity = 1024 * 1024;

const int LinuxEnospc = 28;

const string Insert = "INSERT INTO drill VALUES (3, 'retry')";

var token = CancellationToken.None;

try
{
    Require(OperatingSystem.IsLinux() && args.Length == 0, "Use scripts/run-disk-full-drill.sh on Linux; the executable accepts no paths.");
    var root = Directory.GetCurrentDirectory();
    var drive = new DriveInfo(root);
    Require(await IsTmpfsRootAsync(root), "The working directory is not a tmpfs mount root.");
    using var entries = Directory.EnumerateFileSystemEntries(root).GetEnumerator();
    Require(drive.TotalSize == Capacity && drive.AvailableFreeSpace == Capacity && !entries.MoveNext(), "Expected an empty, fresh 1 MiB tmpfs.");

    foreach (var checkpoint in new[] { false, true })
    {
        await DrillAsync(checkpoint);
    }

    return 0;

    async Task DrillAsync(bool checkpoint)
    {
        var operation = checkpoint ? "checkpoint" : "journal commit";
        var directory = Directory.CreateDirectory(Path.Combine(root, checkpoint ? "checkpoint" : "journal")).FullName;
        var source = Path.Combine(directory, "drill.dbrx");
        var schema = new DatabaseSchema();

        long expectedVersion;
        string[] expectedRows;
        await using (var database = await DatabaseFile.OpenAsync(source, schema, token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE drill (id INTEGER PRIMARY KEY, label VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO drill VALUES (1, 'checkpoint')", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO drill VALUES (2, 'journal')", token);

            var before = database.Current;
            string[] oldRows = ["1:checkpoint", "2:journal"];
            await VerifyAsync(before, before.Version, oldRows);
            await FailAndRetryAsync(database, before, oldRows, source, directory, checkpoint, operation);
            expectedVersion = before.Version + (checkpoint ? 0 : 1);
            expectedRows = checkpoint ? oldRows : [.. oldRows, "3:retry"];
            await VerifyAsync(database.Current, expectedVersion, expectedRows);
        }

        await using var reopened = await DatabaseFile.OpenAsync(source, schema, token);
        await VerifyAsync(reopened.Current, expectedVersion, expectedRows);
        await Console.Out.WriteLineAsync($"PASS: {operation} preserved checkpoint and journal bytes, snapshot, and staging cleanup; retry reopened at version {expectedVersion}.");
    }

    async Task FailAndRetryAsync(DatabaseFile database, DatabaseSnapshot before, string[] oldRows, string source, string directory, bool checkpoint, string operation)
    {
        var reservation = Path.Combine(directory, "reservation");
        var lease = $"{source}.lock";
        Require(File.Exists(lease), "Expected an active database lease.");
        var oldBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            if (file != lease)
            {
                oldBytes.Add(file, await File.ReadAllBytesAsync(file, token));
            }
        }

        var journal = Directory.GetFiles($"{source}.wal");
        Require(oldBytes.ContainsKey(source) && journal.Length > 0, "Expected a checkpoint and published journal.");
        var free = drive.AvailableFreeSpace;
        await ReserveAsync(reservation, free);
        Require(drive.AvailableFreeSpace == 0, "The reservation did not fill the capped tmpfs.");

        try
        {
            await AttemptAsync(database, checkpoint);
            throw new InvalidOperationException($"{operation} unexpectedly succeeded on the full tmpfs.");
        }
        catch (IOException error) when (error.HResult == LinuxEnospc)
        {
            await Console.Out.WriteLineAsync($"{operation}: observed Linux ENOSPC (errno {error.HResult}).");
        }

        Require(ReferenceEquals(database.Current, before), $"Failed {operation} published a new snapshot.");
        await VerifyAsync(database.Current, before.Version, oldRows);
        var files = new List<string>(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories));
        Require(files.Remove(reservation) && files.Remove(lease) && files.Count == oldBytes.Count, $"Failed {operation} added or removed database files (including staging files).");
        foreach (var file in files)
        {
            Require(oldBytes.TryGetValue(file, out var bytes), $"Unexpected file after failed {operation}: {file}.");
            var actual = await File.ReadAllBytesAsync(file, token);
            Require(actual.AsSpan().SequenceEqual(bytes), $"Failed {operation} changed existing file bytes: {file}.");
        }

        File.Delete(reservation);
        Require(drive.AvailableFreeSpace == free, "Releasing the reservation did not recover exactly the reserved capacity.");
        await AttemptAsync(database, checkpoint);
        if (!checkpoint)
        {
            return;
        }

        var replacement = await File.ReadAllBytesAsync(source, token);
        Require(ReferenceEquals(database.Current, before), "Checkpoint retry changed the committed snapshot.");
        Require(!replacement.AsSpan().SequenceEqual(oldBytes[source]), "Checkpoint retry did not replace the checkpoint.");
        Require(!Array.Exists(journal, File.Exists), "Checkpoint retry did not prune the covered journal.");
    }

    async ValueTask ReserveAsync(string reservation, long free)
    {
        const int BufferSize = 16 * 1024;
        Require(free is > 0 and <= Capacity, "Refusing an invalid reservation size.");

        // Write real pages, not a sparse extension.
        await using var stream = new FileStream(reservation, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[BufferSize];
        for (var remaining = free; remaining > 0;)
        {
            var length = (int)Math.Min(remaining, buffer.Length);
            await stream.WriteAsync(buffer.AsMemory(0, length), token);
            remaining -= length;
        }
    }

    async ValueTask AttemptAsync(DatabaseFile database, bool checkpoint)
    {
        if (checkpoint)
        {
            await database.CheckpointAsync(token);
        }
        else
        {
            _ = await database.ExecuteSqlAsync(Insert, token);
        }
    }

    async ValueTask VerifyAsync(DatabaseSnapshot actual, long expectedVersion, string[] expectedRows)
    {
        Require(actual.Version == expectedVersion, "Unexpected snapshot version.");
        var rows = new List<string>();
        await foreach (var row in actual.QuerySql("SELECT id, label FROM drill ORDER BY id", token))
        {
            rows.Add($"{row["id"]}:{row["label"]}");
        }

        Require(rows.SequenceEqual(expectedRows, StringComparer.Ordinal), "Snapshot rows do not match.");
    }
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync($"FAIL: {error}");
    return 1;
}

static async ValueTask<bool> IsTmpfsRootAsync(string root)
{
    await foreach (var line in File.ReadLinesAsync("/proc/self/mountinfo"))
    {
        var fields = line.Split(' ');
        if (fields[3] == "/" && fields[4] == root && fields[Array.IndexOf(fields, "-") + 1] == "tmpfs")
        {
            return true;
        }
    }

    return false;
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
