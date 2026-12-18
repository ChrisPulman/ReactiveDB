// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Runs child processes and captures standard output.</summary>
internal static class StorageExchangeProcess
{
    /// <summary>Runs a process and requires a normal zero exit.</summary>
    /// <param name="executable">Executable path or name.</param>
    /// <param name="arguments">Arguments.</param>
    /// <returns>Captured standard output.</returns>
    /// <exception cref="InvalidOperationException">The process could not start or did not exit normally with zero.</exception>
    internal static async Task<string> RunAsync(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Unable to start {executable}.");
        var output = await process.StandardOutput.ReadToEndAsync();
        var status = await process.WaitForExitStatusAsync();
        if (status.Signal is not null || status.Canceled || status.ExitCode != 0)
        {
            await Console.Out.WriteLineAsync(output);
            throw new InvalidOperationException($"{Path.GetFileName(executable)} {string.Join(' ', arguments)} failed with status {status}.");
        }

        return output;
    }
}
