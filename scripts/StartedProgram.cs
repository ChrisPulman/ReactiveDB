// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Verification;

/// <summary>Starts a packaged desktop program and proves that it keeps running.</summary>
internal static class StartedProgram
{
    /// <summary>How long the program must run. A missing library or display ends it much earlier.</summary>
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(20);

    /// <summary>Starts the program, waits and ends it.</summary>
    /// <param name="path">The program.</param>
    /// <returns>The result for the log.</returns>
    /// <exception cref="InvalidOperationException">The program did not start or ended by itself.</exception>
    internal static async Task<string> CheckAsync(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })
            ?? throw new InvalidOperationException($"Cannot start '{path}'.");
        using var limit = new CancellationTokenSource(Duration);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            // Only Windows reports the window of another process here.
            process.Refresh();
            var window = OperatingSystem.IsWindows() ? $", main window: '{process.MainWindowTitle}'" : string.Empty;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            return $"{Path.GetFileName(path)} ran for {Duration.TotalSeconds:0} seconds{window}.";
        }

#if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync();
        var reason = $"exit code {status.ExitCode}, signal {status.Signal?.ToString() ?? "none"}";
#else
        var reason = $"exit code {process.ExitCode}";
#endif
        throw new InvalidOperationException($"'{path}' ended by itself: {reason}.");
    }

    /// <summary>Checks that an extracted macOS bundle still has a complete signature.</summary>
    /// <param name="bundle">The bundle directory.</param>
    /// <returns>A task that completes after the check.</returns>
    /// <exception cref="InvalidOperationException">The signature is not valid.</exception>
    internal static async Task VerifyBundleAsync(string bundle)
    {
        using var process = Process.Start("codesign", ["--verify", "--deep", "--strict", "--verbose=2", bundle]);
#if NET11_0_OR_GREATER
        var succeeded = await process.WaitForExitStatusAsync() is { ExitCode: 0, Signal: null, Canceled: false };
#else
        await process.WaitForExitAsync();
        var succeeded = process.ExitCode == 0;
#endif
        if (!succeeded)
        {
            throw new InvalidOperationException($"codesign rejected '{bundle}'.");
        }
    }
}
