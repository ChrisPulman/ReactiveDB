// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stable-storage barrier selection, platform bindings, and fail-closed error handling.</summary>
public sealed class StorageBarrierTests
{
    /// <summary>Staged file name.</summary>
    private const string StagedName = "staged.bin";

    /// <summary>Windows ERROR_FILE_NOT_FOUND.</summary>
    private const int FileNotFound = 2;

    /// <summary>Windows ERROR_ACCESS_DENIED.</summary>
    private const int AccessDenied = 5;

    /// <summary>Windows ERROR_CRC, a real device failure.</summary>
    private const int DataError = 23;

    /// <summary>Windows ERROR_NOT_SUPPORTED.</summary>
    private const int NotSupported = 50;

    /// <summary>Linux EINVAL.</summary>
    private const int InvalidArgument = 22;

    /// <summary>Darwin ENOTSUP.</summary>
    private const int DarwinNotSupported = 45;

    /// <summary>Linux O_CLOEXEC.</summary>
    private const int LinuxCloseOnExec = 0x80000;

    /// <summary>Darwin O_CLOEXEC.</summary>
    private const int DarwinCloseOnExec = 0x1000000;

    /// <summary>Directories flushed successfully in the fail-closed scenario.</summary>
    private const int FlushedDirectories = 2;

    /// <summary>Known staged bytes.</summary>
    private static readonly byte[] Payload = [1, 2, 3];

    /// <summary>Selects a barrier for every platform combination and exercises it against real storage on the host when it matches.</summary>
    /// <param name="windows">Windows flag.</param>
    /// <param name="macOS">macOS flag.</param>
    /// <param name="linux">Linux flag.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, false, false)]
    public async Task SelectsPlatform(bool windows, bool macOS, bool linux)
    {
        var barrier = StorageBarrier.Select(windows, macOS, linux);
        await Assert.That(barrier).IsNotNull();
        if (windows != OperatingSystem.IsWindows() || macOS != OperatingSystem.IsMacOS() || linux != OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(directory.FullName, StagedName);
            await File.WriteAllBytesAsync(file, Payload);
            barrier.SyncFile(file);
            barrier.SyncDirectory(directory.FullName);
            StorageBarrier.Platform.SyncDirectory(directory.FullName);
            await Assert.That(await File.ReadAllBytesAsync(file)).IsEquivalentTo(Payload, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Calls every platform binding; the host binding must succeed and foreign bindings are only exercised.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BindsPlatformCalls()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(directory.FullName, StagedName);
            await File.WriteAllBytesAsync(file, Payload);
            var windows = Exercise(new WindowsBarrierCalls(), directory.FullName, file);
            var darwin = Exercise(new DarwinBarrierCalls(DarwinCloseOnExec), directory.FullName, file);
            var posix = Exercise(new PosixBarrierCalls(OperatingSystem.IsLinux() ? LinuxCloseOnExec : 0), directory.FullName, file);
            await Assert.That(windows).IsEqualTo(OperatingSystem.IsWindows() ? true : windows);
            await Assert.That(darwin).IsEqualTo(OperatingSystem.IsMacOS() ? true : darwin);
            await Assert.That(posix).IsEqualTo(OperatingSystem.IsWindows() ? null : true);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Treats only unsupported Windows directory flushes as optional.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ClassifiesDirectoryErrors()
    {
        var windows = new WindowsBarrierCalls();
        await Assert.That(windows.IgnoresDirectoryError(1)).IsTrue();
        await Assert.That(windows.IgnoresDirectoryError(AccessDenied)).IsTrue();
        await Assert.That(windows.IgnoresDirectoryError(NotSupported)).IsTrue();
        await Assert.That(windows.IgnoresDirectoryError(FileNotFound)).IsFalse();
        await Assert.That(windows.IgnoresDirectoryError(DataError)).IsFalse();
        await Assert.That(new PosixBarrierCalls(0).IgnoresDirectoryError(InvalidArgument)).IsFalse();
        await Assert.That(new DarwinBarrierCalls(0).IgnoresDirectoryError(DarwinNotSupported)).IsFalse();
    }

    /// <summary>Fails closed on every reported barrier error unless the platform marks it unsupported.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FailsClosed()
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls { Error = AccessDenied };
        try
        {
            var file = Path.Combine(directory.FullName, StagedName);
            await File.WriteAllBytesAsync(file, Payload);
            var barrier = new StorageBarrier(calls);
            barrier.SyncFile(file);
            barrier.SyncDirectory(directory.FullName);
            await Assert.That(calls.Files).IsEqualTo(1);
            await Assert.That(calls.Flushed).IsEquivalentTo([directory.FullName], TUnit.Assertions.Enums.CollectionOrdering.Matching);

            calls.FailFiles = true;
            var staged = await Assert.That(() => barrier.SyncFile(file)).Throws<IOException>();
            await Assert.That(staged!.Message).Contains($"platform error {AccessDenied}");

            calls.FailOpen = static _ => true;
            var opened = await Assert.That(() => barrier.SyncDirectory(directory.FullName)).Throws<IOException>();
            await Assert.That(opened!.Message).Contains("could not open");
            calls.Ignore = true;
            barrier.SyncDirectory(directory.FullName);

            calls.FailOpen = static _ => false;
            calls.FailDirectory = static _ => true;
            barrier.SyncDirectory(directory.FullName);
            calls.Ignore = false;
            var flushed = await Assert.That(() => barrier.SyncDirectory(directory.FullName)).Throws<IOException>();
            await Assert.That(flushed!.Message).Contains("could not flush");

            calls.FailDirectory = static _ => false;
            calls.FailFiles = false;
            calls.FailClose = static _ => true;
            var closed = await Assert.That(() => barrier.SyncFile(file)).Throws<IOException>();
            await Assert.That(closed!.Message).Contains("could not close");
            calls.Ignore = true;
            barrier.SyncDirectory(directory.FullName);
            await Assert.That(() => barrier.SyncFile(file)).Throws<IOException>();
            await Assert.That(calls.Flushed.Count).IsEqualTo(FlushedDirectories);
            await Assert.That(calls.Leaked).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Opens, flushes, and closes a directory and a file through one binding, calling each binding even after a failure.</summary>
    /// <param name="calls">Binding under test.</param>
    /// <param name="directory">Existing directory.</param>
    /// <param name="file">Existing file.</param>
    /// <returns>Whether every call succeeded, or null when the platform library is unavailable.</returns>
    private static bool? Exercise(IStorageBarrierCalls calls, string directory, string file)
    {
        var forFile = Cycle(calls, file);
        var forDirectory = Cycle(calls, directory);
        return forFile & forDirectory;
    }

    /// <summary>Opens, flushes, and closes one path through a binding.</summary>
    /// <param name="calls">Binding under test.</param>
    /// <param name="path">Existing path.</param>
    /// <returns>Whether every call succeeded, or null when the platform library is unavailable.</returns>
    private static bool? Cycle(IStorageBarrierCalls calls, string path)
    {
        var (available, handle) = Attempt(() => calls.Open(path).Handle, -1);
        var (_, flushed) = Attempt(() => calls.Flush(handle).Succeeded, false);
        var (_, closed) = Attempt(() => calls.Close(handle).Succeeded, false);
        return available ? handle != -1 && flushed && closed : null;
    }

    /// <summary>Runs one binding call.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="call">Binding call.</param>
    /// <param name="unavailable">Result when the platform library is unavailable.</param>
    /// <returns>Whether the library was available, and the call result.</returns>
    private static (bool Available, T Value) Attempt<T>(Func<T> call, T unavailable)
    {
        try
        {
            return (true, call());
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return (false, unavailable);
        }
    }
}
