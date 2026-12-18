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
    Require(File.ReadLines("/proc/self/mountinfo")
        .Select(line => line.Split(' '))
        .Any(fields => fields[3] == "/" && fields[4] == root && fields[Array.IndexOf(fields, "-") + 1] == "tmpfs"),
        "The working directory is not a tmpfs mount root.");
    Require(drive.TotalSize == Capacity && drive.AvailableFreeSpace == Capacity &&
        !Directory.EnumerateFileSystemEntries(root).Any(), "Expected an empty, fresh 1 MiB tmpfs.");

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
        var reservation = Path.Combine(directory, "reservation");
        var schema = new DatabaseSchema();

        DatabaseSnapshot expected;
        string[] expectedRows;
        await using (var database = await DatabaseFile.OpenAsync(source, schema, token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE drill (id INTEGER PRIMARY KEY, label VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO drill VALUES (1, 'checkpoint')", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO drill VALUES (2, 'journal')", token);

            var before = database.Current;
            string[] oldRows = ["1:checkpoint", "2:journal"];
            await VerifyAsync(database.Current, before, oldRows);
            var oldFiles = DatabaseFiles(directory);
            Require(oldFiles.Contains(source, StringComparer.Ordinal) &&
                oldFiles.Any(file => Path.GetDirectoryName(file) == $"{source}.wal"), "Expected a checkpoint and published journal.");
            var oldBytes = oldFiles.Select(File.ReadAllBytes).ToArray();

            var free = drive.AvailableFreeSpace;
            Require(free is > 0 and <= Capacity, "Refusing an invalid reservation size.");
            // Write real pages, not a sparse extension. Never attempt more than 1 MiB per reservation.
            await using (var stream = new FileStream(reservation, FileMode.CreateNew, FileAccess.Write))
            {
                var buffer = new byte[16 * 1024];
                for (var remaining = free; remaining > 0;)
                {
                    var length = (int)Math.Min(remaining, buffer.Length);
                    await stream.WriteAsync(buffer.AsMemory(0, length), token);
                    remaining -= length;
                }
            }

            Require(drive.AvailableFreeSpace == 0, "The reservation did not fill the capped tmpfs.");
            try
            {
                await AttemptAsync(database);
                throw new InvalidOperationException($"{operation} unexpectedly succeeded on the full tmpfs.");
            }
            catch (IOException error) when (error.HResult == LinuxEnospc)
            {
                Console.WriteLine($"{operation}: observed Linux ENOSPC (errno {error.HResult}).");
            }

            Require(ReferenceEquals(database.Current, before), $"Failed {operation} published a new snapshot.");
            await VerifyAsync(database.Current, before, oldRows);
            Require(DatabaseFiles(directory).SequenceEqual(oldFiles, StringComparer.Ordinal), $"Failed {operation} added or removed database files (including staging files).");
            Require(oldFiles.Select(File.ReadAllBytes).Zip(oldBytes).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second)),
                $"Failed {operation} changed existing file bytes.");

            File.Delete(reservation);
            Require(drive.AvailableFreeSpace == free, "Releasing the reservation did not recover exactly the reserved capacity.");
            await AttemptAsync(database);
            expected = database.Current;
            expectedRows = checkpoint ? oldRows : [.. oldRows, "3:retry"];
            Require(expected.Version == before.Version + (checkpoint ? 0 : 1), $"Unexpected version after retrying {operation}.");
            if (checkpoint)
            {
                var checkpointIndex = Array.IndexOf(oldFiles, source);
                Require(!File.ReadAllBytes(source).AsSpan().SequenceEqual(oldBytes[checkpointIndex]) &&
                    !oldFiles.Where(file => Path.GetDirectoryName(file) == $"{source}.wal").Any(File.Exists),
                    "Checkpoint retry did not replace the checkpoint and prune the covered journal.");
            }

            await VerifyAsync(expected, expected, expectedRows);
        }

        await using var reopened = await DatabaseFile.OpenAsync(source, schema, token);
        await VerifyAsync(reopened.Current, expected, expectedRows);
        Console.WriteLine($"PASS: {operation} preserved checkpoint and journal bytes, snapshot, and staging cleanup; retry reopened at version {expected.Version}.");

        async ValueTask AttemptAsync(DatabaseFile database)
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
    }

    async Task VerifyAsync(DatabaseSnapshot actual, DatabaseSnapshot expected, string[] expectedRows)
    {
        Require(actual.Version == expected.Version && actual.CommitId == expected.CommitId, "Snapshot version or commit ID changed.");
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
    Console.Error.WriteLine($"FAIL: {error}");
    return 1;
}

static string[] DatabaseFiles(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
    .Where(file => Path.GetFileName(file) != "reservation")
    .Order(StringComparer.Ordinal)
    .ToArray();

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
