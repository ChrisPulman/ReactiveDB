// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia;
#if !REACTIVEDB_HEADLESS
using ReactiveDB.UI.Updates;
#endif

namespace ReactiveDB.UI;

/// <summary>Starts the desktop workbench.</summary>
internal static class Program
{
#if REACTIVEDB_HEADLESS
    /// <summary>Prevents a headless acceptance dependency from launching the desktop application.</summary>
    /// <returns>The process exit code.</returns>
    /// <exception cref="InvalidOperationException">The headless build must be used through the acceptance executable.</exception>
    internal static int Main() => throw new InvalidOperationException("Run ReactiveDB.TwoComputers to use the headless desktop build.");
#else
    /// <summary>Runs the application, opening any database paths supplied by the operating system.</summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>The process exit code.</returns>
    [STAThread]
    internal static int Main(string[] args)
    {
        if (InstallerRequest.TryHandle(args, out var status))
        {
            return status;
        }

        using var installation = UpdateInstallation.Open(args, out var handled);
        return handled ? 0 : BuildApplication().StartWithClassicDesktopLifetime(args);
    }
#endif

    /// <summary>Configures the platform backend and the bundled fallback font.</summary>
    /// <returns>The configured builder.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static AppBuilder BuildApplication() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
