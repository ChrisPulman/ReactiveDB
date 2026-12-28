#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property PublishAot=true
#:property AllowUnsafeBlocks=true
#:property TreatWarningsAsErrors=true
#:include DirectoryCleanup.cs
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using ReactiveDB.Verification;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ReactiveDB.Probes;

/// <summary>Observes Windows file publication and directory flush results without testing power loss.</summary>
internal static partial class WindowsPublicationBarrierProbe
{
    /// <summary>Exit code for unsupported invocations or drive types.</summary>
    private const int Unsupported = 2;

    /// <summary>Win32 GENERIC_WRITE access for FlushFileBuffers.</summary>
    private const uint GenericWrite = 0x40000000;

    /// <summary>Combined read, write, and delete sharing flags.</summary>
    private const uint ShareReadWriteDelete = 0x7;

    /// <summary>Win32 OPEN_EXISTING disposition for a directory.</summary>
    private const uint OpenExisting = 3;

    /// <summary>Win32 FILE_FLAG_BACKUP_SEMANTICS for opening a directory.</summary>
    private const uint BackupSemantics = 0x02000000;

    /// <summary>Win32 DRIVE_FIXED result code.</summary>
    private const uint FixedDrive = 3;

    /// <summary>Win32 MOVEFILE_WRITE_THROUGH flag.</summary>
    private const uint MoveWriteThrough = 0x8;

    /// <summary>Win32 MOVEFILE_REPLACE_EXISTING flag.</summary>
    private const uint MoveReplaceExisting = 0x1;

    /// <summary>Win32 ERROR_FILE_EXISTS collision code.</summary>
    private const int ErrorFileExists = 80;

    /// <summary>Win32 ERROR_ALREADY_EXISTS collision code.</summary>
    private const int ErrorAlreadyExists = 183;

    /// <summary>Writes probe results to standard output.</summary>
    /// <param name="args">Command-line arguments; must be empty.</param>
    /// <returns>The probe exit code.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<int> Main(string[] args) => Run(args, Console.Out);

    /// <summary>Identifies the local filesystem and runs the probe in an exclusively created directory.</summary>
    /// <param name="args">Command-line arguments; must be empty.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Zero on completion, one on probe failure, or two on unsupported invocation.</returns>
    private static async Task<int> Run(string[] args, TextWriter output)
    {
        if (args.Length != 0 || !OperatingSystem.IsWindows()
            || RuntimeInformation.ProcessArchitecture != Architecture.X64 || RuntimeFeature.IsDynamicCodeSupported)
        {
            await output.WriteLineAsync("Run the published Windows x64 Native AOT executable without arguments.");
            return Unsupported;
        }

        await output.WriteLineAsync($"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; "
            + $"{RuntimeInformation.ProcessArchitecture}; dynamicCode={RuntimeFeature.IsDynamicCodeSupported}");
        await output.WriteLineAsync("Scope: running-system observations only; namespace and power-loss durability are not established.");
        var temp = Path.GetTempPath();
        var volumeResult = ReportFileSystem(temp, output);
        if (volumeResult != 0)
        {
            return volumeResult;
        }

        var root = Path.Combine(temp, $"reactivedb-windows-barrier-{Guid.NewGuid():N}");
        if (!Report(output, "CreateDirectoryW (exclusive scratch directory)", CreateDirectory(root, 0) != 0))
        {
            return 1;
        }

        var stage = Path.Combine(root, "stage.tmp");
        var destination = Path.Combine(root, "published.bin");
        try
        {
            return ProbePublication(root, stage, destination, output) ? 0 : 1;
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(new(root));
        }
    }

    /// <summary>Resolves the containing volume (including mounted folders) and reports its filesystem name.</summary>
    /// <param name="temp">The existing temporary directory.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Zero for a local fixed volume, one on query failure, or two for another drive type.</returns>
    private static unsafe int ReportFileSystem(string temp, TextWriter output)
    {
        const int VolumePathCapacity = 32_768;
        const int FileSystemNameCapacity = 261;
        char* volumePath = stackalloc char[VolumePathCapacity];
        if (!Report(output, "GetVolumePathNameW", GetVolumePathName(temp, volumePath, VolumePathCapacity) != 0))
        {
            return 1;
        }

        var volume = new string(volumePath);
        var driveType = GetDriveType(volume);
        output.WriteLine($"GetDriveTypeW: {driveType}");
        if (driveType != FixedDrive)
        {
            output.WriteLine("The temporary path must resolve to a local fixed volume; no files were created.");
            return Unsupported;
        }

        char* fileSystemName = stackalloc char[FileSystemNameCapacity];
        if (!Report(output, "GetVolumeInformationW", GetVolumeInformation(volume, null, 0, null, null, null, fileSystemName, FileSystemNameCapacity) != 0))
        {
            return 1;
        }

        output.WriteLine($"Filesystem: {new string(fileSystemName)}");
        return 0;
    }

    /// <summary>Stages data and verifies fresh publication, collision handling, and replacement.</summary>
    /// <param name="root">The parent directory to probe after publication.</param>
    /// <param name="stage">The source path for each publication.</param>
    /// <param name="destination">The publication path shared by all move attempts.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Whether the regular-file operations and readbacks behaved as expected.</returns>
    private static bool ProbePublication(string root, string stage, string destination, TextWriter output)
    {
        var original = "original"u8;
        var update = "update"u8;
        if (!StageAndFlush(stage, original, output)
            || !Report(output, "MoveFileExW (fresh, WRITE_THROUGH)", MoveFileEx(stage, destination, MoveWriteThrough) != 0)
            || !VerifyMove(stage, destination, original, output)
            || !StageAndFlush(stage, update, output)
            || !VerifyCollision(stage, destination, original, update, output)
            || !Report(
                output,
                "MoveFileExW (replacement, WRITE_THROUGH | REPLACE_EXISTING)",
                MoveFileEx(stage, destination, MoveWriteThrough | MoveReplaceExisting) != 0))
        {
            return false;
        }

        ProbeDirectoryFlush(root, output);
        return VerifyMove(stage, destination, update, output);
    }

    /// <summary>Verifies that no-replace fails with a collision and leaves both byte sequences unchanged.</summary>
    /// <param name="stage">The source path holding the pending update.</param>
    /// <param name="destination">The existing destination path.</param>
    /// <param name="original">The expected bytes at the destination.</param>
    /// <param name="update">The expected bytes at the source.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Whether the move reported a collision and both files retained their bytes.</returns>
    private static bool VerifyCollision(string stage, string destination, ReadOnlySpan<byte> original, ReadOnlySpan<byte> update, TextWriter output)
    {
        var collision = MoveFileEx(stage, destination, MoveWriteThrough);
        var error = collision == 0 ? Marshal.GetLastPInvokeError() : 0;
        PrintOutcome(output, "MoveFileExW (collision, WRITE_THROUGH without REPLACE_EXISTING)", collision != 0, error);
        var originalMatches = ReadBack(destination, original, output);
        var stageMatches = ReadBack(stage, update, output);
        if (collision == 0 && error is ErrorFileExists or ErrorAlreadyExists && originalMatches && stageMatches)
        {
            return true;
        }

        output.WriteLine("No-replace did not produce the expected collision and intact bytes.");
        return false;
    }

    /// <summary>Writes without managed buffering so the native flush covers the staged bytes.</summary>
    /// <param name="path">The unused staging path.</param>
    /// <param name="bytes">The payload to write.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Whether the Win32 flush succeeded.</returns>
    private static bool StageAndFlush(string path, ReadOnlySpan<byte> bytes, TextWriter output)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1);
        stream.Write(bytes);
        return Report(output, "FlushFileBuffers (staged file)", FlushFileBuffers(stream.SafeFileHandle) != 0);
    }

    /// <summary>Reports directory-open and directory-flush results separately.</summary>
    /// <param name="path">The scratch directory containing the published file.</param>
    /// <param name="output">The transcript writer.</param>
    private static void ProbeDirectoryFlush(string path, TextWriter output)
    {
        using var directory = CreateFile(path, GenericWrite, ShareReadWriteDelete, 0, OpenExisting, BackupSemantics, 0);
        if (!Report(output, "CreateFileW (parent directory, GENERIC_WRITE, FILE_FLAG_BACKUP_SEMANTICS)", !directory.IsInvalid))
        {
            output.WriteLine("Parent directory barrier unavailable for this run: open failed; flush was not attempted.");
            return;
        }

        if (!Report(output, "FlushFileBuffers (parent directory)", FlushFileBuffers(directory) != 0))
        {
            output.WriteLine("Parent directory barrier unavailable for this run: flush failed.");
            return;
        }

        output.WriteLine("Parent directory flush returned success; its effect on namespace persistence is unverified.");
    }

    /// <summary>Checks that publication changed the destination bytes and removed the source name.</summary>
    /// <param name="source">The former staging path.</param>
    /// <param name="destination">The path where the staged bytes should now be visible.</param>
    /// <param name="expected">The bytes passed to the staging write.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Whether the expected bytes are visible at the destination and the source is missing.</returns>
    private static bool VerifyMove(string source, string destination, ReadOnlySpan<byte> expected, TextWriter output)
    {
        var matches = ReadBack(destination, expected, output);
        try
        {
            using var stream = File.OpenRead(source);
            output.WriteLine("Source still opens after successful MoveFileExW.");
            return false;
        }
        catch (FileNotFoundException)
        {
            output.WriteLine("Source no longer exists after successful MoveFileExW.");
            return matches;
        }
    }

    /// <summary>Prints and compares the bytes observed at a file name.</summary>
    /// <param name="path">The file to inspect.</param>
    /// <param name="expected">The bytes expected at that name.</param>
    /// <param name="output">The transcript writer.</param>
    /// <returns>Whether the file exists and its bytes match.</returns>
    private static bool ReadBack(string path, ReadOnlySpan<byte> expected, TextWriter output)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            var matches = bytes.AsSpan().SequenceEqual(expected);
            output.WriteLine($"{Path.GetFileName(path)} bytes: actual={Convert.ToHexString(bytes)} expected={Convert.ToHexString(expected)} match={matches}");
            return matches;
        }
        catch (FileNotFoundException)
        {
            output.WriteLine($"{Path.GetFileName(path)} is missing; expected bytes={Convert.ToHexString(expected)}");
            return false;
        }
    }

    /// <summary>Captures the last Win32 error on failure before writing output.</summary>
    /// <param name="output">The transcript writer.</param>
    /// <param name="operation">The Win32 operation just performed.</param>
    /// <param name="succeeded">Whether the operation succeeded.</param>
    /// <returns>The original success flag.</returns>
    private static bool Report(TextWriter output, string operation, bool succeeded)
    {
        PrintOutcome(output, operation, succeeded, succeeded ? 0 : Marshal.GetLastPInvokeError());
        return succeeded;
    }

    /// <summary>Prints an observed success or the captured Win32 failure code.</summary>
    /// <param name="output">The transcript writer.</param>
    /// <param name="operation">The queried Win32 operation.</param>
    /// <param name="succeeded">Whether the operation succeeded.</param>
    /// <param name="error">The captured Win32 code when the operation failed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PrintOutcome(TextWriter output, string operation, bool succeeded, int error) =>
        output.WriteLine(succeeded ? $"{operation}: success" : $"{operation}: failed, Win32 error {error}");

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static unsafe partial int GetVolumePathName(string fileName, char* volumePathName, uint bufferLength);

    [LibraryImport("kernel32.dll", EntryPoint = "GetDriveTypeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetDriveType(string rootPathName);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static unsafe partial int GetVolumeInformation(
        string rootPathName,
        char* volumeName,
        uint volumeNameSize,
        uint* serialNumber,
        uint* maxComponentLength,
        uint* fileSystemFlags,
        char* fileSystemName,
        uint fileSystemNameSize);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int CreateDirectory(string path, nint securityAttributes);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint shareMode, nint securityAttributes, uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    [LibraryImport("kernel32.dll", EntryPoint = "FlushFileBuffers", SetLastError = true)]
    private static partial int FlushFileBuffers(SafeFileHandle file);

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int MoveFileEx(string source, string destination, uint flags);
}
