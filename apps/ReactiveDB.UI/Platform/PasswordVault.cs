// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Finds the password facility of the operating system.</summary>
internal static class PasswordVault
{
    /// <summary>Tool of the macOS keychain.</summary>
    private const string MacTool = "/usr/bin/security";

    /// <summary>Tool of the Linux secret service.</summary>
    private const string LinuxTool = "secret-tool";

    /// <summary>Finds the facility of this computer.</summary>
    /// <returns>The facility, or null when there is none, so that passwords are never stored.</returns>
    internal static IPasswordVault? Find()
    {
        if (OperatingSystem.IsWindows() && Environment.Is64BitProcess)
        {
            return new WindowsPasswordVault();
        }

        if (OperatingSystem.IsMacOS())
        {
            return File.Exists(MacTool) ? new MacPasswordVault(MacTool) : null;
        }

        return OperatingSystem.IsLinux() && FindTool(Environment.GetEnvironmentVariable("PATH")) is { } tool ? new LinuxPasswordVault(tool) : null;
    }

    /// <summary>Finds the tool of the Linux secret service.</summary>
    /// <param name="searchPath">Directories that contain programs.</param>
    /// <returns>Its full path, or null.</returns>
    internal static string? FindTool(string? searchPath)
    {
        foreach (var directory in (searchPath ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var path = Path.Combine(directory, LinuxTool);
            if (Path.IsPathRooted(path) && File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
