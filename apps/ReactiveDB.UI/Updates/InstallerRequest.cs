// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Updates;

/// <summary>Does the work that Windows Installer leaves to the application, because only the application knows what it has added. No window opens.</summary>
/// <param name="shell">Accesses the registry and Explorer.</param>
/// <param name="executable">The installed application.</param>
/// <param name="data">The folder of the application for the local data of the user.</param>
internal sealed class InstallerRequest(IWindowsShell shell, string executable, string data)
{
    /// <summary>The package is in place. Every released installer uses this name.</summary>
    internal const string Installed = "--reactivedb-installed";

    /// <summary>The package is about to be removed. Every released installer uses this name.</summary>
    internal const string Removing = "--reactivedb-removing";

    /// <summary>How long a helper of the updater can take to finish.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary>Handles a request of the installer.</summary>
    /// <param name="args">Command line arguments.</param>
    /// <param name="status">Exit code for Windows Installer, which writes it to its log.</param>
    /// <returns>Whether this was a request, so that no window must open.</returns>
    internal static bool TryHandle(string[] args, out int status)
    {
        status = 0;
        if (args is not [Installed or Removing] || !OperatingSystem.IsWindows() || Environment.ProcessPath is not { } path)
        {
            return false;
        }

        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            new InstallerRequest(new WindowsShell(), path, Path.Combine(local, "ReactiveDB")).Handle(args[0] == Removing);
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            status = 1;
        }

        return true;
    }

    /// <summary>Leaves only the files of the package, and before a removal nothing that the application has registered or stored for itself.</summary>
    /// <param name="removing">Whether the package is about to be removed.</param>
    /// <exception cref="IOException">An update does not finish, or a file is in use.</exception>
    internal void Handle(bool removing)
    {
        if (WindowsPackage.Find(shell, executable) is not { } package)
        {
            return;
        }

        if (removing)
        {
            // First, because nothing else can fail before it. A copy in another folder keeps its own registration.
            new WindowsAssociation(shell, executable, data).UnregisterOwn();
        }

        var storage = UpdateInstallation.GetStorage(data, executable);
        using (Lock(storage))
        {
            Replacement.Forget(package.Folder, package.ReadFiles());
            if (removing)
            {
                // Closing the application can have started a helper that waits for Windows Installer. The lock keeps it from changing anything.
                EndHelpers(storage);
            }
            else
            {
                // After an error, the value stays and the next start repeats this work.
                package.CompleteCleanup();
            }
        }

        if (!removing)
        {
            return;
        }

        if (Directory.Exists(storage))
        {
            Directory.Delete(storage, recursive: true);
        }

        var results = Path.Combine(data, Path.GetFileName(ResultStorage.DefaultDirectory));
        ResultStorage.RemoveLeftovers(results);
        DeleteIfEmpty(results);
        DeleteIfEmpty(Path.GetDirectoryName(storage)!);
        DeleteIfEmpty(data);
    }

    /// <summary>Ends the helpers of the updater, which run from its state directory.</summary>
    /// <param name="storage">State directory of the updater.</param>
    private static void EndHelpers(string storage)
    {
        var folder = storage + Path.DirectorySeparatorChar;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName.StartsWith(folder, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        process.Kill();
                        process.WaitForExit();
                    }
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // It belongs to the system or another user, or it has already ended.
                    Trace.TraceInformation(error.Message);
                }
            }
        }
    }

    /// <summary>Deletes a folder unless another copy of the application or the user keeps something in it.</summary>
    /// <param name="folder">The folder.</param>
    private static void DeleteIfEmpty(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        using (var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator())
        {
            if (entries.MoveNext())
            {
                return;
            }
        }

        Directory.Delete(folder);
    }

    /// <summary>Waits until no helper of the updater changes the installation.</summary>
    /// <param name="storage">State directory of the updater.</param>
    /// <returns>The lock, or <see langword="null"/> when the updater was never used here.</returns>
    /// <exception cref="IOException">The helper does not finish.</exception>
    private FileStream? Lock(string storage)
    {
        if (!Directory.Exists(storage))
        {
            return null;
        }

        using var installation = new UpdateInstallation(executable, string.Empty, string.Empty, storage, new UpdateLauncher());
        return installation.WaitForLock(UpdateInstallation.Gate, Limit);
    }
}
