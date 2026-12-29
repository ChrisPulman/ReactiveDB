// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Updates;

/// <summary>Holds a shared lease until desktop shutdown. Only the external helper takes an exclusive lease.</summary>
internal sealed class UpdateInstallation : IUpdateInstallation, IDisposable
{
    /// <summary>The lock that a start, a helper and Windows Installer take before they change the installation.</summary>
    internal const string Gate = "gate";

    /// <summary>Restart marker.</summary>
    private const string Restart = "restart";

    /// <summary>Instance lease file.</summary>
    private const string Running = "running";

    /// <summary>Marks a cache the helper has finished reading.</summary>
    private const string Retired = "retired";

    /// <summary>Persists installation errors until the next manual check.</summary>
    private const string Failure = "failure";

    /// <summary>Expected helper argument count.</summary>
    private const int HelperArguments = 5;

    /// <summary>Maximum wait for a competing switch in minutes.</summary>
    private const int LockMinutes = 5;

    /// <summary>Gate retry interval in milliseconds.</summary>
    private const int RetryMilliseconds = 100;

    /// <summary>Instance polling interval in milliseconds.</summary>
    private const int PollMilliseconds = 500;

    /// <summary>Internal helper command.</summary>
    private const string ApplySwitch = "--reactivedb-apply-release";

    /// <summary>Installed executable.</summary>
    private readonly string _executable;

    /// <summary>Installation directory or bundle.</summary>
    private readonly string _root;

    /// <summary>Shared coordination directory.</summary>
    private readonly string _storage;

    /// <summary>Process launcher.</summary>
    private readonly IUpdateLauncher _launcher;

    /// <summary>What Windows Installer has registered for this copy. It is found once, because an upgrade removes the registration for a moment.</summary>
    private readonly WindowsPackage? _package;

    /// <summary>Lifetime lease.</summary>
    private FileStream? _lease;

    /// <summary>Whether this process owns first launch.</summary>
    private bool _confirm;

    /// <summary>Initializes a new instance of the <see cref="UpdateInstallation"/> class.</summary>
    /// <param name="executable">Installed application path.</param>
    /// <param name="version">Release version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="storage">Per-installation state directory.</param>
    /// <param name="launcher">Process launcher.</param>
    /// <param name="shell">Accesses the registry of Windows. Without it, this is a copy from an archive.</param>
    internal UpdateInstallation(string executable, string version, string rid, string storage, IUpdateLauncher launcher, IWindowsShell? shell = null)
    {
        _executable = executable;
        _root = MacBundle.Find(executable) ?? Path.GetDirectoryName(executable)!;
        Version = version;
        Rid = rid;
        _storage = storage;
        Cache = Path.Combine(storage, Guid.NewGuid().ToString("N"));
        _launcher = launcher;
        _package = shell is null ? null : WindowsPackage.Find(shell, executable);
    }

    /// <inheritdoc/>
    public string Version { get; }

    /// <inheritdoc/>
    public string Rid { get; }

    /// <inheritdoc/>
    public string Cache { get; }

    /// <summary>Gets the active installation.</summary>
    internal static UpdateInstallation? Current { get; private set; }

    /// <summary>Gets the lock that Windows Installer holds while it changes programs.</summary>
    internal string InstallerLock { get; init; } = @"Global\_MSIExecute";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _lease?.Dispose();

    /// <inheritdoc/>
    public string? Confirm()
    {
        try
        {
            if (_confirm)
            {
                Replacement.Confirm(_root, saved: ReportSaved);
            }

            _package?.ShowVersion(Version);
            foreach (var path in Directory.EnumerateDirectories(_storage))
            {
                if (Guid.TryParseExact(Path.GetFileName(path), "N", out _) && File.Exists(Path.Combine(path, Retired))
                    && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                {
                    Directory.Delete(path, recursive: true);
                }
            }

            var notice = Path.Combine(_storage, "saved-bundle");
            if (File.Exists(notice))
            {
                var message = File.ReadAllText(notice);
                File.Delete(notice);
                return message;
            }
        }
        catch (Exception error)
        {
            RecordFailure(error);
        }

        return null;
    }

    /// <inheritdoc/>
    public bool CanReplace()
    {
        if (MacBundle.IsTranslocated(_root) || (OperatingSystem.IsMacOS() && MacBundle.Find(_executable) is null))
        {
            return false;
        }

        try
        {
            var parent = Directory.GetParent(_root);
            var relative = Path.GetRelativePath(Replacement.PhysicalPath(_root), Replacement.PhysicalPath(_storage));
            if (parent is null || (!Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != ".."))
            {
                return false;
            }

            Probe(parent.FullName);
            if (!Rid.StartsWith("osx-", StringComparison.Ordinal))
            {
                Probe(_root);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void Queue(UpdatePackage package, bool restart)
    {
        try
        {
            var helper = Path.Combine(Cache, Path.GetFileName(_executable));
            File.Copy(_executable, helper);
            _launcher.Start(helper, ApplySwitch, _executable, package.Version, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), restart ? Restart : "exit");
        }
        catch (Exception error)
        {
            RecordFailure(error);
        }
    }

    /// <inheritdoc/>
    public string? TakeFailure()
    {
        try
        {
            var path = Path.Combine(_storage, Failure);
            if (!File.Exists(path))
            {
                return null;
            }

            var reason = File.ReadAllText(path);
            File.Delete(path);
            return $"The previous update could not be installed or confirmed. {reason}";
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            return "The update status could not be read. Try again or use the download page.";
        }
    }

    /// <summary>Registers this instance or processes a helper request.</summary>
    /// <param name="args">Startup arguments.</param>
    /// <param name="handled">Whether normal startup should be skipped.</param>
    /// <returns>The current installation, if eligible.</returns>
    internal static UpdateInstallation? Open(string[] args, out bool handled)
    {
        handled = args is [ApplySwitch, ..];
        var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        var rid = RuntimeInformation.RuntimeIdentifier;
        if (RuntimeFeature.IsDynamicCodeSupported || !Stable(version) || Environment.ProcessPath is not { } path || !Supported(rid))
        {
            return null;
        }

        try
        {
            return Initialize(args, path, version!, rid, ref handled);
        }
        catch (Exception error)
        {
            handled = true;
            Trace.TraceError(error.Message);
            return null;
        }
    }

    /// <summary>Identifies a stable published version.</summary>
    /// <param name="version">Release version.</param>
    /// <returns>Whether the build is eligible.</returns>
    internal static bool Stable(string? version) => version is not null && !version.Contains('-') && ReleaseClient.IsNewer(version, "0.0.0");

    /// <summary>Gets the state directory of an installation.</summary>
    /// <param name="data">Folder of the application for the local data of the user.</param>
    /// <param name="executable">Installed application path.</param>
    /// <returns>The directory.</returns>
    internal static string GetStorage(string data, string executable)
    {
        var key = OperatingSystem.IsWindows() ? executable.ToUpperInvariant() : Replacement.PhysicalPath(executable);
        return Path.Combine(data, "Updates", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
    }

    /// <summary>Acquires a shared application lease.</summary>
    /// <returns>The shared lease.</returns>
    internal FileStream Join() => new(Path.Combine(_storage, Running), FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);

    /// <summary>Attempts to exclude other processes.</summary>
    /// <param name="name">Lock file name.</param>
    /// <returns>The exclusive lease or null if busy.</returns>
    internal FileStream? TryExclusive(string name)
    {
        try
        {
            return new(Path.Combine(_storage, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Waits for a short installation operation.</summary>
    /// <param name="name">Lock file name.</param>
    /// <param name="limit">Longest wait.</param>
    /// <returns>The exclusive lease.</returns>
    /// <exception cref="IOException">The installation remained busy.</exception>
    internal FileStream WaitForLock(string name, TimeSpan limit)
    {
        var wait = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(wait) < limit)
        {
            if (TryExclusive(name) is { } stream)
            {
                return stream;
            }

            Thread.Sleep(RetryMilliseconds);
        }

        throw new IOException("Installation is busy.");
    }

    /// <summary>Determines whether Windows Installer is changing programs, which can include this one. It never changes a copy from an archive.</summary>
    /// <returns>Whether this copy must wait for an installation.</returns>
    internal bool IsInstallerRunning()
    {
        if (_package is null || !OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            if (!Mutex.TryOpenExisting(InstallerLock, out var installer))
            {
                return false;
            }

            using (installer)
            {
                try
                {
                    if (!installer.WaitOne(0))
                    {
                        return true;
                    }
                }
                catch (AbandonedMutexException)
                {
                    // The installer has ended without releasing it. This thread has it now and must not keep it from the next installer.
                }

                installer.ReleaseMutex();
                return false;
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Windows Installer gives everyone access, so this belongs to something else. Waiting for it could block updates for ever.
            return false;
        }
    }

    /// <summary>Revalidates the cache and switches installations.</summary>
    /// <param name="helper">Private helper executable.</param>
    /// <param name="cache">Download directory.</param>
    /// <param name="version">Release version.</param>
    /// <param name="restart">Whether to restart.</param>
    /// <exception cref="IOException">The installation is no longer writable.</exception>
    internal void Install(string helper, string cache, string version, bool restart)
    {
        // An unfinished transaction belongs to another helper, unless an installer has replaced its files and could not remove it.
        if ((Replacement.Pending(_root) && _package is not { IsCleanupPending: true }) || !SameBinary(helper, _executable))
        {
            return;
        }

        var marker = Path.Combine(_storage, Restart);
        var relaunch = restart || File.Exists(marker);
        try
        {
            File.Delete(marker);
            if (IsInstallerRunning())
            {
                throw new IOException("Windows is installing or removing a program. Try again when it has finished.");
            }

            RepeatCleanup();
            if (!CanReplace())
            {
                throw new IOException("The installation location cannot be updated.");
            }

            var package = ReleaseClient.VerifyCached(Version, Rid, cache, version);
            Replacement.Apply(_root, package, Rid);
            if (relaunch)
            {
                _launcher.Start(_executable);
            }
        }
        catch
        {
            // Before the cleanup, a rollback would put older files over those of the installer.
            if (_package is not { IsCleanupPending: true })
            {
                Replacement.Rollback(_root, saved: ReportSaved);
            }

            if (relaunch)
            {
                _launcher.Start(_executable);
            }

            throw;
        }
    }

    /// <summary>Registers this process before opening a window.</summary>
    /// <param name="args">Startup arguments.</param>
    /// <param name="handled">Whether recovery restarted the app.</param>
    /// <returns>The registered installation.</returns>
    internal UpdateInstallation? Register(string[] args, out bool handled)
    {
        handled = false;
        PrivateDirectory(_storage);
        PrivateDirectory(Cache);
        using var gate = WaitForLock(Gate, TimeSpan.FromMinutes(LockMinutes));
        if (TryRepeatCleanup() && Replacement.Pending(_root) && TryExclusive(Running) is { } exclusive)
        {
            using (exclusive)
            {
                if (Replacement.RequiresHelper(_root))
                {
                    var helper = Path.Combine(Cache, Path.GetFileName(_executable));
                    File.Copy(_executable, helper);
                    _launcher.Start(helper, ApplySwitch, _executable, "recover", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), Restart);
                    handled = true;
                    return null;
                }

                if (Replacement.Recover(_root, saved: ReportSaved))
                {
                    _launcher.Start(_executable, args);
                    handled = true;
                    return null;
                }

                _confirm = Replacement.Pending(_root);
            }
        }

        _lease = Join();
        return this;
    }

    /// <summary>Resolves installation identity for startup or helper mode.</summary>
    /// <param name="args">Process arguments.</param>
    /// <param name="path">Running image.</param>
    /// <param name="version">Running version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="handled">Whether normal startup should be skipped.</param>
    /// <returns>Registered installation for a normal launch.</returns>
    private static UpdateInstallation? Initialize(string[] args, string path, string version, string rid, ref bool handled)
    {
        var executable = handled && args.Length == HelperArguments ? args[1] : path;
        var storage = GetStorage(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReactiveDB"), executable);
        var installation = new UpdateInstallation(executable, version, rid, storage, new UpdateLauncher(), OperatingSystem.IsWindows() ? new WindowsShell() : null);
        if (handled)
        {
            if (args.Length == HelperArguments && Path.GetDirectoryName(Path.GetDirectoryName(path)) is { } parent && Replacement.SamePath(parent, storage))
            {
                try
                {
                    installation.Apply(path, args[2], int.Parse(args[3], CultureInfo.InvariantCulture), args[4] == Restart);
                }
                catch (Exception error)
                {
                    installation.RecordFailure(error);
                    throw;
                }
            }

            return null;
        }

        Current = installation.Register(args, out handled);
        return Current;
    }

    /// <summary>Checks for a supported release platform.</summary>
    /// <param name="rid">Runtime identifier.</param>
    /// <returns>Whether release assets are supported.</returns>
    private static bool Supported(string rid) => rid is "win-x64" or "win-arm64" or "linux-x64" or "linux-arm64" or "osx-x64" or "osx-arm64";

    /// <summary>Creates a private cache directory.</summary>
    /// <param name="path">Directory to create.</param>
    private static void PrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(path);
        }
        else
        {
            _ = Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Checks write access without leaving a file.</summary>
    /// <param name="directory">Directory to check.</param>
    private static void Probe(string directory)
    {
        using var probe = new FileStream(Path.Combine(directory, Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    /// <summary>Checks for an installation changed by another helper.</summary>
    /// <param name="helper">Private helper executable.</param>
    /// <param name="executable">Installed executable.</param>
    /// <returns>Whether the binaries match.</returns>
    private static bool SameBinary(string helper, string executable)
    {
        using var first = File.OpenRead(helper);
        using var second = File.OpenRead(executable);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(first), SHA256.HashData(second));
    }

    /// <summary>Persists the notice across a rollback restart.</summary>
    /// <param name="path">Preserved bundle path.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReportSaved(string path) =>
        File.WriteAllText(Path.Combine(_storage, "saved-bundle"), $"Files inside the app are unsupported. Check the previous bundle for personal files at {path}");

    /// <summary>Traces and persists a helper or confirmation failure.</summary>
    /// <param name="error">Installation error.</param>
    private void RecordFailure(Exception error)
    {
        Trace.TraceError(error.ToString());
        try
        {
            PrivateDirectory(_storage);
            File.WriteAllText(Path.Combine(_storage, Failure), error.Message);
        }
        catch (Exception persistenceError)
        {
            Trace.TraceError(persistenceError.ToString());
        }
    }

    /// <summary>Removes what updates had added before an installation, when the application could not do it then. The caller holds the gate, and no other instance runs.</summary>
    /// <exception cref="IOException">A file is still in use.</exception>
    private void RepeatCleanup()
    {
        if (_package is not { IsCleanupPending: true })
        {
            return;
        }

        Replacement.Forget(_root, _package.ReadFiles());
        _package.CompleteCleanup();
    }

    /// <summary>Repeats the cleanup at a start. The application also opens when it fails, and the next start or update tries again.</summary>
    /// <returns>Whether an unfinished transaction belongs to the installed files, so that it can be recovered.</returns>
    private bool TryRepeatCleanup()
    {
        if (_package is not { IsCleanupPending: true })
        {
            return true;
        }

        using var exclusive = TryExclusive(Running);
        if (exclusive is null)
        {
            return false;
        }

        try
        {
            RepeatCleanup();
            return true;
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            return false;
        }
    }

    /// <summary>Waits for the last instance to exit.</summary>
    /// <param name="helper">Private helper executable.</param>
    /// <param name="version">Release version.</param>
    /// <param name="parentId">Closing process identifier.</param>
    /// <param name="restart">Whether to restart.</param>
    private void Apply(string helper, string version, int parentId, bool restart)
    {
        try
        {
            using var parent = Process.GetProcessById(parentId);
            parent.WaitForExit();
        }
        catch (ArgumentException)
        {
            // The closing process exited before its helper reached this point.
        }

        // Windows Installer can have closed the application to replace the same files. Afterwards, the executable differs from this helper and nothing is left to do.
        var wait = Stopwatch.GetTimestamp();
        while (IsInstallerRunning() && Stopwatch.GetElapsedTime(wait) < TimeSpan.FromMinutes(LockMinutes))
        {
            Thread.Sleep(PollMilliseconds);
        }

        var cache = Path.GetDirectoryName(helper)!;
        while (true)
        {
            using (var gate = WaitForLock(Gate, TimeSpan.FromMinutes(LockMinutes)))
            {
                using var exclusive = TryExclusive(Running);
                if (exclusive is not null)
                {
                    try
                    {
                        if (version == "recover")
                        {
                            Restore(helper);
                        }
                        else
                        {
                            Install(helper, cache, version, restart);
                        }
                    }
                    finally
                    {
                        File.WriteAllText(Path.Combine(cache, Retired), version);
                    }

                    return;
                }

                if (restart)
                {
                    File.WriteAllText(Path.Combine(_storage, Restart), version);
                }
            }

            Thread.Sleep(PollMilliseconds);
        }
    }

    /// <summary>Restores an unconfirmed Windows image after the launching process exits.</summary>
    /// <param name="helper">Copy of the running executable.</param>
    private void Restore(string helper)
    {
        if (!SameBinary(helper, _executable) || !Replacement.RequiresHelper(_root))
        {
            return;
        }

        Replacement.Rollback(_root, saved: ReportSaved);
        RecordFailure(new IOException("The new version did not open. The previous release was restored."));
        _launcher.Start(_executable);
    }
}
