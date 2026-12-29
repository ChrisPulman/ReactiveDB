// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>What the Windows installer of the release has registered for the running application. installer/Package.wxs writes the same names.</summary>
internal sealed class WindowsPackage
{
    /// <summary>The entry in the list of installed applications.</summary>
    internal const string EntryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ReactiveDB.UI";

    /// <summary>The key whose value names are the relative paths of the installed files.</summary>
    internal const string FilesKey = @"Software\ReactiveDB.UI";

    /// <summary>The installation folder.</summary>
    internal const string Location = "InstallLocation";

    /// <summary>The version that Windows shows.</summary>
    internal const string DisplayVersion = "DisplayVersion";

    /// <summary>The value that the installer writes and that exists until the application has removed what its updates had added.</summary>
    internal const string CleanupPending = "CleanupPending";

    /// <summary>Accesses the registry.</summary>
    private readonly IWindowsShell _shell;

    /// <summary>Initializes a new instance of the <see cref="WindowsPackage"/> class.</summary>
    /// <param name="shell">Accesses the registry.</param>
    /// <param name="folder">Installation folder.</param>
    private WindowsPackage(IWindowsShell shell, string folder)
    {
        _shell = shell;
        Folder = folder;
    }

    /// <summary>Gets the installation folder.</summary>
    internal string Folder { get; }

    /// <summary>Gets a value indicating whether the files that updates have added must still be removed after an installation.</summary>
    internal bool IsCleanupPending => _shell.Read(EntryKey, CleanupPending) is not null;

    /// <summary>Finds the package of an application. A copy from a ZIP archive has none.</summary>
    /// <param name="shell">Accesses the registry.</param>
    /// <param name="executable">The application.</param>
    /// <returns>The package, or <see langword="null"/>.</returns>
    internal static WindowsPackage? Find(IWindowsShell shell, string executable) =>
        Path.GetDirectoryName(executable) is { } folder
        && shell.Read(EntryKey, Location) is { Length: > 0 } location
        && string.Equals(Path.TrimEndingDirectorySeparator(location), folder, StringComparison.OrdinalIgnoreCase)
            ? new(shell, folder)
            : null;

    /// <summary>Reads the relative paths of the files that Windows Installer manages.</summary>
    /// <returns>The paths with the separators of the system, as in the inventory of the updater. They are equal in any case.</returns>
    internal HashSet<string> ReadFiles() =>
        new(Array.ConvertAll(_shell.ReadNames(FilesKey), static name => name.Replace('/', Path.DirectorySeparatorChar)), StringComparer.OrdinalIgnoreCase);

    /// <summary>Records that nothing of an update is left after an installation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CompleteCleanup() => _shell.DeleteValue(EntryKey, CleanupPending);

    /// <summary>Shows the running version in the list of installed applications, because an update of the application itself does not run the installer.</summary>
    /// <param name="version">The running version.</param>
    internal void ShowVersion(string version)
    {
        if (_shell.Read(EntryKey, DisplayVersion) != version)
        {
            _shell.Write(EntryKey, DisplayVersion, version);
        }
    }
}
