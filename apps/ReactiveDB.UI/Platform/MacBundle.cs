// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>Defines the application bundle shared by packaging and the running application.</summary>
internal static class MacBundle
{
    /// <summary>The bundle directory name.</summary>
    internal const string Name = "ReactiveDB.app";

    /// <summary>The bundle identifier.</summary>
    internal const string Identifier = "io.github.chrispulman.reactivedb";

    /// <summary>The exported type identifier for databases.</summary>
    internal const string ContentType = "io.github.chrispulman.reactivedb.database";

    /// <summary>The directory that holds executable code.</summary>
    private const string CodeDirectory = "/Contents/MacOS/";

    /// <summary>Finds the bundle that contains an executable.</summary>
    /// <param name="executable">The absolute executable path.</param>
    /// <returns>The bundle directory, or <see langword="null"/> when the executable is not the main code of a bundle.</returns>
    internal static string? Find(string executable)
    {
        var position = executable.LastIndexOf(CodeDirectory, StringComparison.Ordinal);
        return position > 0
            && executable.IndexOf('/', position + CodeDirectory.Length) < 0
            && executable.AsSpan(0, position).EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            ? executable[..position]
            : null;
    }

    /// <summary>Determines whether macOS is running a quarantined copy from a temporary location.</summary>
    /// <param name="bundle">The bundle directory.</param>
    /// <returns>Whether the bundle path will disappear.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsTranslocated(string bundle) => bundle.Contains("/AppTranslocation/", StringComparison.Ordinal);
}
