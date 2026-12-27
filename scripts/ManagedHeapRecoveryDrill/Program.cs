// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB;
using ReactiveDB.ManagedHeapRecoveryDrill;

const string WriteWorker = "--write-worker";

const string CheckpointWorker = "--checkpoint-worker";

const string HeapLimitVariable = "DOTNET_GCHeapHardLimit";

const string HeapLimitHex = "4000000";

const int HeapLimitBytes = 64 * 1024 * 1024;

const int WorkerObservedOutOfMemory = 10;

const int WorkerCapRejected = 11;

const int Failure = 1;

const int UsageError = 2;

const int WorkerTimeoutSeconds = 30;

const int CheckpointRow = 1;

const int JournalRow = 2;

const int PendingRow = 3;

const int BaselineVersion = 2;

const int RetriedVersion = 3;

const string DatabaseName = "drill.dbrx";

const string TempDirectoryPrefix = "reactivedb-managed-heap-";

const int MaximumFixtureFileBytes = 64 * 1024;

try
{
    if (args is [WriteWorker or CheckpointWorker])
    {
        return await ExerciseAsync(args[0]);
    }

    if (args.Length != 0)
    {
        await Console.Error.WriteLineAsync("Usage: run the ManagedHeapRecoveryDrill apphost with no arguments.");
        return UsageError;
    }

    var executable = Environment.ProcessPath;
    if (executable is null || !string.Equals(Path.GetFileNameWithoutExtension(executable), "ManagedHeapRecoveryDrill", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("Run the apphost, not 'dotnet ManagedHeapRecoveryDrill.dll'.");
    }

    var directory = Directory.CreateTempSubdirectory(TempDirectoryPrefix);
    try
    {
        var path = Path.Combine(directory.FullName, DatabaseName);
        var (table, schema) = CreateSchema(new());
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                async (transaction, token) => _ = await transaction.Create(table).InsertAsync([new(CheckpointRow)], token),
                CancellationToken.None);
            await InsertAsync(database, table, JournalRow);
            VerifySnapshot(database.Current, table, BaselineVersion);
        }

        var baseline = CaptureFiles(directory.FullName);
        var journal = Path.Combine($"{DatabaseName}.wal", $"{BaselineVersion:D20}.wal");
        if (baseline.Count != 2 || !baseline.ContainsKey(DatabaseName) || !baseline.ContainsKey(journal))
        {
            throw new InvalidOperationException("Expected a checkpoint and one published journal segment.");
        }

        foreach (var mode in new[] { WriteWorker, CheckpointWorker })
        {
            await RunWorkerAsync(executable, mode, directory.FullName);
            var actual = CaptureFiles(directory.FullName);
            if (actual.Count != baseline.Count)
            {
                throw new InvalidOperationException($"{mode}: a published file is missing or an unexpected file survived.");
            }

            foreach (var (file, expected) in baseline)
            {
                if (!actual.TryGetValue(file, out var bytes) || !bytes.AsSpan().SequenceEqual(expected))
                {
                    throw new InvalidOperationException($"{mode}: published file {file} is missing or its bytes changed.");
                }
            }

            VerifySnapshot(await DatabaseIntegrity.CheckAsync(path, schema, CancellationToken.None), table, BaselineVersion);
            await Console.Out.WriteLineAsync($"PASS: {mode} observed managed OOM; checkpoint and journal bytes, version, rows and staging verified.");
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            await InsertAsync(database, table, PendingRow);
            await database.CheckpointAsync(CancellationToken.None);
        }

        VerifySnapshot(await DatabaseIntegrity.CheckAsync(path, schema, CancellationToken.None), table, RetriedVersion);
        var retried = CaptureFiles(directory.FullName);
        if (retried.Count != 1 || !retried.ContainsKey(DatabaseName))
        {
            throw new InvalidOperationException("Retry did not leave exactly one checkpoint.");
        }
    }
    finally
    {
        await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(directory);
    }

    await Console.Out.WriteLineAsync("PASS: uncapped retry published all three rows and pruned the journal; drill directory removed.");
    return 0;
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync($"FAIL: {error}");
    return Failure;
}

static (TableDefinition<int, DrillRow> Table, DatabaseSchema Schema) CreateSchema(DrillRowConverter converter)
{
    var table = new TableDefinition<int, DrillRow>("drill", static row => row.Id);
    var context = new DrillJsonContext(converter);
    return (table, new DatabaseSchema().Register(table, context.DrillRowArray));
}

static async Task<int> ExerciseAsync(string mode)
{
    var available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    if (available != HeapLimitBytes || !string.Equals(Environment.GetEnvironmentVariable(HeapLimitVariable), HeapLimitHex, StringComparison.Ordinal))
    {
        await Console.Error.WriteLineAsync($"FAIL: worker requires an effective {HeapLimitBytes}-byte managed heap cap; runtime reports {available} bytes. No probe allocation attempted.");
        return WorkerCapRejected;
    }

    var directory = Environment.CurrentDirectory;
    var path = Path.Combine(directory, DatabaseName);
    if (!Path.GetFileName(directory).StartsWith(TempDirectoryPrefix, StringComparison.Ordinal) || !File.Exists(path))
    {
        throw new InvalidOperationException("Worker requires an existing fixture in a drill-created temporary directory.");
    }

    var converter = new DrillRowConverter();
    var (table, schema) = CreateSchema(converter);
    await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
    var before = database.Current;
    VerifySnapshot(before, table, BaselineVersion);
    converter.Armed = true;
    try
    {
        if (mode == CheckpointWorker)
        {
            await database.CheckpointAsync(CancellationToken.None);
        }
        else
        {
            await InsertAsync(database, table, PendingRow);
        }
    }
    catch (OutOfMemoryException error) when (ReferenceEquals(error, converter.AllocationFailure) && ReferenceEquals(before, database.Current))
    {
        return WorkerObservedOutOfMemory;
    }

    throw new InvalidOperationException($"{mode}: expected an OOM from the bounded serializer allocation before publication.");
}

static async Task RunWorkerAsync(string executable, string mode, string directory)
{
    var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = directory };
    start.ArgumentList.Add(mode);
    start.Environment[HeapLimitVariable] = HeapLimitHex;
    using var worker = Process.Start(start) ?? throw new InvalidOperationException("Could not start the capped worker.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(WorkerTimeoutSeconds));
    try
    {
#if NET11_0_OR_GREATER
        var status = await worker.WaitForExitStatusAsync(timeout.Token);
        if (status.Signal is not null || status.Canceled)
        {
            throw new InvalidOperationException($"{mode}: worker did not exit normally: {status}.");
        }

        var exitCode = status.ExitCode;
#else
        await worker.WaitForExitAsync(timeout.Token);
        var exitCode = worker.ExitCode;
#endif
        if (exitCode != WorkerObservedOutOfMemory)
        {
            throw new InvalidOperationException($"{mode}: worker exited {exitCode}; expected {WorkerObservedOutOfMemory} for the bounded allocation OOM.");
        }
    }
    catch (OperationCanceledException error)
    {
        if (!worker.HasExited)
        {
            worker.Kill();
            await worker.WaitForExitAsync();
        }

        throw new TimeoutException($"{mode}: capped worker exceeded {WorkerTimeoutSeconds} seconds.", error);
    }
}

static async Task InsertAsync(DatabaseFile database, TableDefinition<int, DrillRow> table, int id) =>
    _ = await database.WriteAsync(
        async (transaction, token) => _ = await transaction.Open(table).InsertAsync([new(id)], token),
        CancellationToken.None);

static Dictionary<string, byte[]> CaptureFiles(string directory)
{
    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(directory, file);
        if (string.Equals(relative, $"{DatabaseName}.lock", StringComparison.Ordinal))
        {
            continue;
        }

        if (files.Count == 2 || new FileInfo(file).Length > MaximumFixtureFileBytes)
        {
            throw new InvalidOperationException($"Unexpected file in drill fixture: {relative}.");
        }

        files.Add(relative, File.ReadAllBytes(file));
    }

    return files;
}

static void VerifySnapshot(DatabaseSnapshot snapshot, TableDefinition<int, DrillRow> table, int version)
{
    var rows = snapshot.Open(table).Current.Rows;
    if (snapshot.Version != version || rows.Count != version
        || !rows.ContainsKey(CheckpointRow) || !rows.ContainsKey(JournalRow)
        || (version == RetriedVersion && !rows.ContainsKey(PendingRow)))
    {
        throw new InvalidOperationException($"Expected database version {version} with its exact committed rows.");
    }
}
