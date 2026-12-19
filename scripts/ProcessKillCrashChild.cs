// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace ReactiveDB.Drills;

/// <summary>Starts the disposable child, kills it at a chosen point, and records everything it acknowledged.</summary>
/// <param name="root">Working directory shared with the child.</param>
/// <param name="ledger">Acknowledgement ledger.</param>
/// <param name="deadline">Bound on each child and each wait.</param>
internal sealed class ProcessKillCrashChild(string root, ProcessKillCrashLedger ledger, TimeSpan deadline)
{
    /// <summary>Command-line switch that selects the child workload.</summary>
    internal const string Switch = "--child";

    /// <summary>Lease polling interval.</summary>
    private const int LeasePollMilliseconds = 20;

    /// <summary>Windows sharing violation HRESULT.</summary>
    private const int WindowsSharingViolation = unchecked((int)0x80070020);

    /// <summary>Gets a value indicating whether a child may still hold files in the working directory.</summary>
    internal bool OwnsFiles { get; private set; }

    /// <summary>Starts a child, reads acknowledgements, busy-waits, kills it, and records every complete line it printed.</summary>
    /// <param name="acknowledgements">Acknowledgements to read before the delay.</param>
    /// <param name="delayMicroseconds">Delay before the kill.</param>
    /// <returns>The kind of the last acknowledgement before the kill.</returns>
    /// <exception cref="InvalidOperationException">The child could not start or exited before the kill point.</exception>
    /// <exception cref="InvalidDataException">A running child printed an incomplete acknowledgement.</exception>
    internal async Task<string> KillAsync(int acknowledgements, int delayMicroseconds)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate the test executable."))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = root,
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, $"{AppDomain.CurrentDomain.FriendlyName}.dll"));
        }

        start.ArgumentList.Add(Switch);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the disposable child.");
        OwnsFiles = true;
        var errors = child.StandardError.ReadToEndAsync();
        var last = "none";
        try
        {
            using var timeout = new CancellationTokenSource(deadline);
            for (var count = 0; count < acknowledgements; count++)
            {
                var line = await child.StandardOutput.ReadLineAsync(timeout.Token)
                    ?? throw new InvalidOperationException($"The child exited before the kill point: {await errors}");
                last = ledger.Record(line) ?? throw new InvalidDataException($"Incomplete acknowledgement from a running child: {line}");
            }

            var started = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(started).TotalMicroseconds < delayMicroseconds)
            {
                Thread.SpinWait(1);
            }
        }
        finally
        {
            child.Kill(entireProcessTree: true);
            using var exit = new CancellationTokenSource(deadline);
            await child.WaitForExitAsync(exit.Token);
            while (await child.StandardOutput.ReadLineAsync(exit.Token) is { } line)
            {
                last = ledger.Record(line) ?? last;
            }

            await WaitForLeaseReleaseAsync(Path.Combine(root, $"{ProcessKillCrashWorkload.DatabaseName}.lock"), exit.Token);
            OwnsFiles = false;
        }

        return last;
    }

    /// <summary>Waits until the killed child's exclusive lease can be taken.</summary>
    /// <param name="lockPath">Lease file.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private static async Task WaitForLeaseReleaseAsync(string lockPath, CancellationToken token)
    {
        using var retry = new PeriodicTimer(TimeSpan.FromMilliseconds(LeasePollMilliseconds));
        while (true)
        {
            try
            {
                using var lease = File.OpenHandle(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == WindowsSharingViolation)
            {
                // Windows can signal process exit before the exclusive file handle becomes available.
                _ = await retry.WaitForNextTickAsync(token);
            }
        }
    }
}
