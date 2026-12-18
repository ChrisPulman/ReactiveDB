#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TreatWarningsAsErrors=true
#:property AllowUnsafeBlocks=true
#:property PublishDocumentationFile=false
#:include LinuxDirectoryBarrier.cs
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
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
    Passed => "PASS: every barrier call returned success on every probed qualified filesystem. This is OS call evidence, not proof of physical durability.",
    Unsupported => $"{UnsupportedPrefix}: a probed filesystem is unqualified or rejected a required barrier; publications relying on it are indeterminate.",
    _ => "FAIL: a barrier or verification failed; affected publications are indeterminate.",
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
    await Console.Out.WriteLineAsync($"Target: {root}");
    await Console.Out.WriteLineAsync($"Mount: {LinuxDirectoryBarrier.DescribeMount(root, out var type)}");
    try
    {
        await CheckDirectoryFlagAsync(Path.Combine(root, "regular-file.probe"));
        await PublishAsync(root);
        await PublishNoReplaceAsync(Path.Combine(root, "database"));
        if (LinuxDirectoryBarrier.IsQualifiedFileSystem(type))
        {
            return Passed;
        }

        await Console.Out.WriteLineAsync($"{UnsupportedPrefix}: filesystem type '{type}' is not a qualified local persistent filesystem; successful calls here say nothing about durability.");
        return Unsupported;
    }
    catch (IOException error)
    {
        await Console.Out.WriteLineAsync(error.Message);
        return error.Message.StartsWith(UnsupportedPrefix, StringComparison.Ordinal) ? Unsupported : Failed;
    }
    catch (Exception error) when (error is UnauthorizedAccessException or InvalidOperationException)
    {
        await Console.Out.WriteLineAsync($"FAIL: {error.GetType().Name}: {error.Message}");
        return Failed;
    }
    finally
    {
        Directory.Delete(root, recursive: true);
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
    Stage(checkpoint, Payload("checkpoint-1"), overwrite: false);
    Barrier(database, "initial checkpoint publication", visible: true);
    await Report("stage; Flush(true); File.Move(no overwrite); fsync(database)");

    var journal = $"{checkpoint}.wal";
    _ = Directory.CreateDirectory(journal);
    Barrier(journal, "new journal directory inode", visible: false);
    Barrier(database, "parent entry for new journal directory", visible: true);
    await Report("mkdir journal; fsync(journal); fsync(database)");

    var segment = Path.Combine(journal, $"{1:D20}.wal");
    Stage(segment, Payload("segment-1"), overwrite: false);
    Barrier(journal, "journal segment publication", visible: true);
    await Report("stage segment; Flush(true); File.Move(no overwrite); fsync(journal)");

    var replacement = Payload("checkpoint-2");
    Stage(checkpoint, replacement, overwrite: true);
    Barrier(database, "checkpoint replacement rename", visible: true);
    await Report("stage; Flush(true); File.Move(overwrite); fsync(database) before pruning");

    File.Delete(segment);
    Barrier(journal, "covered segment removal", visible: true);
    await Report("delete covered segment; fsync(journal)");

    Verify(root, checkpoint, replacement, journal);
    await Report("readback matches replacement; journal empty; no staging files remain");
}

// Proves renameat2(RENAME_NOREPLACE) refuses an existing name unchanged, then publishes and synchronizes the held directory descriptor.
static async Task PublishNoReplaceAsync(string directory)
{
    const string Existing = "existing.dbrx";
    const string Published = "published.dbrx";
    var existing = Path.Combine(directory, Existing);
    var original = Payload("existing");
    Stage(existing, original, overwrite: false);
    Barrier(directory, "existing destination publication", visible: true);

    var staging = $"{Published}.{Guid.NewGuid():N}.tmp";
    var candidate = Payload("candidate");
    WriteFlushed(Path.Combine(directory, staging), candidate);
    var refused = LinuxDirectoryBarrier.RenameNoReplaceAndSync(directory, staging, Existing, out var call);
    if (refused == 0)
    {
        throw new IOException("FAIL: renameat2(RENAME_NOREPLACE) replaced an existing destination.");
    }

    if (refused != LinuxDirectoryBarrier.ExpectedExistsError)
    {
        throw Failure(call, refused, "no-replace refusal of an existing destination", visible: false);
    }

    Require(existing, original, "existing destination changed after EEXIST");
    Require(Path.Combine(directory, staging), candidate, "staging file changed after EEXIST");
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

    Require(Path.Combine(directory, Published), candidate, "no-replace publication content differs");
    if (File.Exists(Path.Combine(directory, staging)))
    {
        throw new IOException("FAIL: staging name remains after no-replace publication.");
    }

    await Report("stage; Flush(true); renameat2(dirfd, RENAME_NOREPLACE); fsync(same dirfd)");
}

// Requires a file to hold exactly the expected bytes.
static void Require(string path, byte[] expected, string message)
{
    if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
    {
        throw new IOException($"FAIL: {message}.");
    }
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

// Writes a unique sibling, forces its data with Flush(true) (fsync), then publishes it with File.Move.
static void Stage(string destination, byte[] payload, bool overwrite)
{
    var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
    try
    {
        WriteFlushed(temporary, payload);
        File.Move(temporary, destination, overwrite);
    }
    finally
    {
        File.Delete(temporary);
    }
}

// Creates a new file and forces its data with Flush(true) (fsync).
static void WriteFlushed(string path, byte[] payload)
{
    const int BufferSize = 4096;
    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize);
    stream.Write(payload);
    stream.Flush(flushToDisk: true);
}

// Creates distinguishable content prefixed by its SHA-256 digest.
static byte[] Payload(string label)
{
    var body = Encoding.UTF8.GetBytes($"{label}:{Guid.NewGuid():N}");
    return [.. SHA256.HashData(body), .. body];
}

// Confirms the published namespace state from a fresh read.
static void Verify(string root, string checkpoint, byte[] expected, string journal)
{
    var actual = File.ReadAllBytes(checkpoint);
    var digest = SHA256.HashData(actual.AsSpan(SHA256.HashSizeInBytes));
    if (!actual.AsSpan().SequenceEqual(expected) || !digest.AsSpan().SequenceEqual(actual.AsSpan(0, SHA256.HashSizeInBytes)))
    {
        throw new IOException("FAIL: checkpoint readback differs from the replacement payload.");
    }

    using var entries = Directory.EnumerateFileSystemEntries(journal).GetEnumerator();
    using var staging = Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).GetEnumerator();
    if (entries.MoveNext() || staging.MoveNext())
    {
        throw new IOException("FAIL: unexpected journal or staging entries remain.");
    }
}

// Prints one completed step.
static Task Report(string step) => Console.Out.WriteLineAsync($"  ok: {step}");
