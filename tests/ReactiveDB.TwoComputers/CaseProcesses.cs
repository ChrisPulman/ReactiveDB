// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;

namespace ReactiveDB.TwoComputers;

/// <summary>Tracks the processes owned by one case until they have exited.</summary>
internal sealed class CaseProcesses
{
    /// <summary>Serializes starting and stopping children.</summary>
    private readonly Lock _sync = new();

    /// <summary>Tracks children until they exit and their handles are released.</summary>
    private readonly HashSet<Process> _running = [];

    /// <summary>Whether the case is forbidden from starting more children.</summary>
    private bool _stopped;

    /// <summary>Gets whether a child still needs to be released.</summary>
    internal bool HasChildren
    {
        get
        {
            lock (_sync)
            {
                return _running.Count != 0;
            }
        }
    }

    /// <summary>Starts a process unless the case has been stopped.</summary>
    /// <param name="start">Child start information.</param>
    /// <returns>The tracked child.</returns>
    /// <exception cref="InvalidOperationException">The case stopped or the process failed to start.</exception>
    internal Process Start(ProcessStartInfo start)
    {
        lock (_sync)
        {
            if (_stopped)
            {
                throw new InvalidOperationException("The case has stopped starting child processes.");
            }

            var process = Process.Start(start) ?? throw new InvalidOperationException("The child process did not start.");
            _ = _running.Add(process);
            return process;
        }
    }

    /// <summary>Terminates one child during normal disposal.</summary>
    /// <param name="process">The tracked child.</param>
    internal void Kill(Process process)
    {
        lock (_sync)
        {
            KillIfRunning(process);
        }
    }

    /// <summary>Releases the handle after the child exits.</summary>
    /// <param name="process">The tracked child.</param>
    internal void Release(Process process)
    {
        lock (_sync)
        {
            if (process.HasExited)
            {
                _ = _running.Remove(process);
                process.Dispose();
            }
        }
    }

    /// <summary>Prevents further starts and terminates all remaining children.</summary>
    /// <returns>Any errors encountered while terminating children.</returns>
    internal List<string> Stop()
    {
        List<string> errors = [];
        lock (_sync)
        {
            _stopped = true;
            foreach (var process in _running)
            {
                try
                {
                    KillIfRunning(process);
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or AggregateException)
                {
                    errors.Add(error.Message);
                }
            }
        }

        return errors;
    }

    /// <summary>Ends a child tree if the process has not already exited.</summary>
    /// <param name="process">The tracked child.</param>
    private static void KillIfRunning(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException) when (process.HasExited)
        {
            // The process exited on its own between the check and the kill.
        }
    }
}
