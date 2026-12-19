// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Scripts stable-storage barrier outcomes without faulting real storage or opening native handles.</summary>
internal sealed class ScriptedBarrierCalls : IStorageBarrierCalls
{
    /// <summary>Paths opened through fake handles.</summary>
    private readonly Dictionary<nint, string> _open = [];

    /// <summary>Next fake handle value.</summary>
    private nint _next = 100;

    /// <summary>Gets or sets a value indicating whether staged file flushes fail.</summary>
    public bool FailFiles { get; set; }

    /// <summary>Gets or sets a predicate selecting paths whose open fails.</summary>
    public Func<string, bool> FailOpen { get; set; } = static _ => false;

    /// <summary>Gets or sets a predicate selecting directories whose flush fails.</summary>
    public Func<string, bool> FailDirectory { get; set; } = static _ => false;

    /// <summary>Gets or sets a predicate selecting paths whose close fails.</summary>
    public Func<string, bool> FailClose { get; set; } = static _ => false;

    /// <summary>Gets or sets a value indicating whether failures are reported as unsupported.</summary>
    public bool Ignore { get; set; }

    /// <summary>Gets or sets the platform error reported by failures.</summary>
    public int Error { get; set; }

    /// <summary>Gets the successfully flushed directories, in order.</summary>
    public List<string> Flushed { get; } = [];

    /// <summary>Gets the number of successful file flushes.</summary>
    public int Files { get; private set; }

    /// <summary>Gets the number of handles not yet closed.</summary>
    public int Leaked => _open.Count;

    /// <inheritdoc/>
    public bool IgnoresDirectoryError(int error) => Ignore && error == Error;

    /// <inheritdoc/>
    public (nint Handle, int Error) Open(string path)
    {
        if (FailOpen(path))
        {
            return (-1, Error);
        }

        var handle = _next++;
        _open.Add(handle, path);
        return (handle, 0);
    }

    /// <inheritdoc/>
    public (bool Succeeded, int Error) Flush(nint handle)
    {
        var path = _open[handle];
        var directory = Directory.Exists(path);
        if (directory ? FailDirectory(path) : FailFiles)
        {
            return (false, Error);
        }

        if (directory)
        {
            Flushed.Add(path);
        }
        else
        {
            Files++;
        }

        return (true, 0);
    }

    /// <inheritdoc/>
    public (bool Succeeded, int Error) Close(nint handle)
    {
        var path = _open[handle];
        _ = _open.Remove(handle);
        return FailClose(path) ? (false, Error) : (true, 0);
    }
}
