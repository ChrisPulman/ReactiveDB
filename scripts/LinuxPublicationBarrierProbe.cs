#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TreatWarningsAsErrors=true
#:property AllowUnsafeBlocks=true
#:property PublishDocumentationFile=false
#:include DirectoryCleanup.cs
#:include LinuxDirectoryBarrier.cs
#:include LinuxProbeFiles.cs
using System.Runtime.InteropServices;
using ReactiveDB.Verification;

const int Passed = 0;

const int Failed = 1;

const int UsageError = 2;

const int Unsupported = 3;

const string UnsupportedPrefix = "UNSUPPORTED";

foreach (var argument in args)
{
    if (Path.IsPathFullyQualified(argument) && Directory.Exists(argument))
    {
        continue;
    }

    await Console.Error.WriteLineAsync("Usage: dotnet run scripts/LinuxPublicationBarrierProbe.cs [-- <existing absolute parent directory>...]");
    return UsageError;
}

await Console.Out.WriteLineAsync($"Platform: {RuntimeInformation.OSDescription}; {RuntimeInformation.RuntimeIdentifier}; {RuntimeInformation.FrameworkDescription}");

await Console.Out.WriteLineAsync($"Process: {Environment.ProcessPath}");

if (!OperatingSystem.IsLinux())
{
    await Console.Out.WriteLineAsync($"{UnsupportedPrefix}: platform is not Linux. No directory barrier was attempted and no durability conclusion is drawn.");
    return Unsupported;
}

if (!LinuxDirectoryBarrier.IsArchitectureSupported)
{
    await Console.Out.WriteLineAsync($"{UnsupportedPrefix}: no verified O_DIRECTORY value for {RuntimeInformation.ProcessArchitecture}. No directory barrier was attempted.");
    return Unsupported;
}

await Console.Out.WriteLineAsync($"Kernel: {(await File.ReadAllTextAsync("/proc/sys/kernel/osrelease")).Trim()}");

var worst = Passed;

foreach (var parent in args.Length == 0 ? [Path.GetTempPath()] : args)
{
    var outcome = await ProbeAsync(Path.GetFullPath(parent));
    worst = outcome == Failed || worst == Failed ? Failed : Math.Max(worst, outcome);
}

await Console.Out.WriteLineAsync(worst switch
{
    Passed => "PASS: every call returned success on every probed target, and each target is an allowlisted filesystem type. This is OS call evidence only; no filesystem is qualified for durability.",
    Unsupported => $"{UnsupportedPrefix}: a probed target is not an allowlisted filesystem type or rejected a required call as unsupported; no result is drawn for it.",
    _ => "FAIL: a call or verification failed; a target line marked INDETERMINATE had already made its change visible.",
});

return worst;

// Runs the complete publication sequence inside one uniquely named child directory and removes only that child.
static async Task<int> ProbeAsync(string parent)
{
    var root = Path.Combine(parent, $"reactivedb-barrier-{Guid.NewGuid():N}");
    if (Path.Exists(root))
    {
        await Console.Error.WriteLineAsync($"FAIL: refusing to reuse existing path {root}.");
        return Failed;
    }

    _ = Directory.CreateDirectory(root);
    try
    {
        await Console.Out.WriteLineAsync($"Target: {root}");
        await Console.Out.WriteLineAsync($"Mount: {LinuxDirectoryBarrier.DescribeMount(root, out var type)}");
        await CheckDirectoryFlagAsync(Path.Combine(root, "regular-file.probe"));
        await PublishAsync(root);
        await PublishNoReplaceAsync(Path.Combine(root, "database"));
        if (LinuxDirectoryBarrier.IsAllowlistedFileSystem(type))
        {
            return Passed;
        }

        await Console.Out.WriteLineAsync($"{UnsupportedPrefix}: filesystem type '{type}' is not on the probe allowlist (ext4, xfs, btrfs); its successful calls are not reported as a pass.");
        return Unsupported;
    }
    catch (IOException error)
    {
        var unsupported = error.Message.StartsWith(UnsupportedPrefix, StringComparison.Ordinal);
        var labelled = unsupported || error.Message.StartsWith("FAIL", StringComparison.Ordinal);
        await Console.Out.WriteLineAsync(labelled ? error.Message : $"FAIL: {error.GetType().Name}: {error.Message} No retry was attempted.");
        await LinuxProbeFiles.ReportInventoryAsync(root);
        return unsupported ? Unsupported : Failed;
    }
    catch (Exception error) when (error is UnauthorizedAccessException or InvalidOperationException)
    {
        await Console.Out.WriteLineAsync($"FAIL: {error.GetType().Name}: {error.Message}");
        await LinuxProbeFiles.ReportInventoryAsync(root);
        return Failed;
    }
    finally
    {
        await DirectoryCleanup.DeleteAsync(new(root));
        await Console.Out.WriteLineAsync($"Removed probe directory: {root}");
    }
}

// Mirrors checkpoint, new journal directory, segment, replacement and pruning publication with explicit barriers.
static async Task PublishAsync(string root)
{
    var database = Path.Combine(root, "database");
    _ = Directory.CreateDirectory(database);
    Barrier(database, "new database directory inode", visible: false);
    Barrier(root, "parent entry for new database directory", visible: true);
    await Report("mkdir database; fsync(database); fsync(parent)");

    var checkpoint = Path.Combine(database, "probe.dbrx");
    LinuxProbeFiles.Stage(checkpoint, LinuxProbeFiles.Payload("checkpoint-1"), overwrite: false);
    Barrier(database, "initial checkpoint publication", visible: true);
    await Report("stage; fsync(staged file); File.Move(no overwrite); fsync(database)");

    var journal = $"{checkpoint}.wal";
    _ = Directory.CreateDirectory(journal);
    Barrier(journal, "new journal directory inode", visible: false);
    Barrier(database, "parent entry for new journal directory", visible: true);
    await Report("mkdir journal; fsync(journal); fsync(database)");

    var segment = Path.Combine(journal, $"{1:D20}.wal");
    LinuxProbeFiles.Stage(segment, LinuxProbeFiles.Payload("segment-1"), overwrite: false);
    Barrier(journal, "journal segment publication", visible: true);
    await Report("stage segment; fsync(staged file); File.Move(no overwrite); fsync(journal)");

    var replacement = LinuxProbeFiles.Payload("checkpoint-2");
    LinuxProbeFiles.Stage(checkpoint, replacement, overwrite: true);
    Barrier(database, "checkpoint replacement rename", visible: true);
    await Report("stage; fsync(staged file); File.Move(overwrite); fsync(database) before pruning");

    File.Delete(segment);
    Barrier(journal, "covered segment removal", visible: true);
    await Report("delete covered segment; fsync(journal)");

    LinuxProbeFiles.Verify(root, checkpoint, replacement, journal);
    await Report("readback matches replacement; journal empty; no staging files remain");
}

// Proves renameat2(RENAME_NOREPLACE) refuses an existing name unchanged, then publishes and synchronizes the held directory descriptor.
static async Task PublishNoReplaceAsync(string directory)
{
    const string Existing = "existing.dbrx";
    const string Published = "published.dbrx";
    var existing = Path.Combine(directory, Existing);
    var original = LinuxProbeFiles.Payload("existing");
    LinuxProbeFiles.Stage(existing, original, overwrite: false);
    Barrier(directory, "existing destination publication", visible: true);

    var staging = $"{Published}.{Guid.NewGuid():N}.tmp";
    var candidate = LinuxProbeFiles.Payload("candidate");
    LinuxProbeFiles.WriteFlushed(Path.Combine(directory, staging), candidate);
    var refused = LinuxDirectoryBarrier.RenameNoReplaceAndSync(directory, staging, Existing, out var call);
    if (refused == 0)
    {
        throw new IOException("FAIL: renameat2(RENAME_NOREPLACE) replaced an existing destination.");
    }

    if (refused != LinuxDirectoryBarrier.ExpectedExistsError)
    {
        throw Failure(call, refused, "no-replace refusal of an existing destination", visible: false);
    }

    LinuxProbeFiles.Require(existing, original, "existing destination changed after EEXIST");
    LinuxProbeFiles.Require(Path.Combine(directory, staging), candidate, "staging file changed after EEXIST");
    await Report("renameat2(RENAME_NOREPLACE) onto an existing name returns EEXIST; both files unchanged");

    var published = LinuxDirectoryBarrier.RenameNoReplaceAndSync(directory, staging, Published, out call);
    var visible = call is "fsync" or "close";
    if (published != 0 && !visible && File.Exists(Path.Combine(directory, Published)))
    {
        throw new IOException("FAIL: destination appeared although renameat2 failed.");
    }

    if (published != 0)
    {
        throw Failure(call, published, "no-replace publication", visible);
    }

    LinuxProbeFiles.Require(Path.Combine(directory, Published), candidate, "no-replace publication content differs");
    if (File.Exists(Path.Combine(directory, staging)))
    {
        throw new IOException("FAIL: staging name remains after no-replace publication.");
    }

    await Report("stage; fsync(staged file); renameat2(dirfd, RENAME_NOREPLACE); fsync(same dirfd)");
}

// Proves the architecture's O_DIRECTORY value is honored before trusting directory opens.
static async Task CheckDirectoryFlagAsync(string file)
{
    await File.WriteAllBytesAsync(file, []);
    try
    {
        var error = LinuxDirectoryBarrier.OpenFileAsDirectory(file);
        if (error != LinuxDirectoryBarrier.ExpectedSelfCheckError)
        {
            throw new IOException($"FAIL: open(O_DIRECTORY) on a regular file returned {error} instead of ENOTDIR; the flag value is not trusted.");
        }
    }
    finally
    {
        File.Delete(file);
    }

    await Report("open(O_DIRECTORY) rejects a regular file with ENOTDIR");
}

// Synchronizes one directory once and classifies a failure without retrying.
static void Barrier(string directory, string step, bool visible)
{
    var errno = LinuxDirectoryBarrier.Sync(directory, out var call);
    if (errno == 0)
    {
        return;
    }

    throw Failure(call, errno, step, visible);
}

// Classifies a failed call without retrying or falling back to another rename.
static IOException Failure(string call, int errno, string step, bool visible)
{
    var kind = LinuxDirectoryBarrier.IsUnsupported(errno) ? UnsupportedPrefix : "FAIL";
    var outcome = visible
        ? " Outcome INDETERMINATE: the namespace change is visible but may not survive power loss. Report no success, do not retry automatically and do not prune WAL."
        : " No fallback was attempted.";
    return new($"{kind}: {call} failed with errno {errno} ({Marshal.GetPInvokeErrorMessage(errno)}) during {step}.{outcome}");
}

// Prints one completed step.
static Task Report(string step) => Console.Out.WriteLineAsync($"  ok: {step}");
