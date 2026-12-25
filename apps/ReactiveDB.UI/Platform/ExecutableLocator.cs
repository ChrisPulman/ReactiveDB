// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Finds the file the desktop should start for this application.</summary>
internal static class ExecutableLocator
{
    /// <summary>The result of registering from a process that is not this application's own executable.</summary>
    internal static readonly AssociationResult Missing = new(
        AssociationState.Unsupported,
        "Start the ReactiveDB.UI executable directly, rather than through dotnet, to associate .dbrx files.");

    /// <summary>Selects the AppImage containing the process, or the process itself.</summary>
    /// <param name="processPath">The running executable.</param>
    /// <param name="getVariable">Reads an environment variable.</param>
    /// <returns>The file to start, or <see langword="null"/> when the shared dotnet host is running the application.</returns>
    /// <remarks>Child processes inherit APPIMAGE, so it counts only when this process lives inside that image's mount.</remarks>
    internal static string? Find(string? processPath, Func<string, string?> getVariable)
    {
        if (string.IsNullOrEmpty(processPath)
            || string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return getVariable("APPIMAGE") is { Length: > 0 } image
            && getVariable("APPDIR") is { Length: > 0 } mount
            && processPath.StartsWith($"{mount.TrimEnd('/')}/", StringComparison.Ordinal)
            ? image
            : processPath;
    }
}
