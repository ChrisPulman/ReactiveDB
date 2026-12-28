// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Observes each write, flush and rename of encrypted storage, and can copy the files or fail at one of them.</summary>
/// <param name="database">Database whose files are observed.</param>
internal sealed class EncryptedStepRecorder(string database) : IStorageBarrierCalls
{
    /// <summary>Platform error reported by failed barriers.</summary>
    private const int AccessDenied = 5;

    /// <summary>First fake handle.</summary>
    private const nint FirstHandle = 100;

    /// <summary>Divisor that keeps the first part of a failed write.</summary>
    private const int Half = 2;

    /// <summary>Paths behind the fake handles.</summary>
    private readonly Dictionary<nint, string> _open = [];

    /// <summary>Next fake handle.</summary>
    private nint _next = FirstHandle;

    /// <summary>Gets or sets a value indicating whether steps are observed.</summary>
    internal bool Enabled { get; set; }

    /// <summary>Gets or sets the directory that receives a copy of the files at each step.</summary>
    internal string? Copies { get; set; }

    /// <summary>Gets or sets the step that fails, or a negative number.</summary>
    internal int FailAt { get; set; } = -1;

    /// <summary>Gets the names of the observed steps, in order.</summary>
    internal List<string> Steps { get; } = [];

    /// <summary>Gets the paths of the copied databases.</summary>
    internal List<string> States { get; } = [];

    /// <summary>Gets or sets work that runs once before the next observed write.</summary>
    internal Func<Task>? OnWrite { get; set; }

    /// <summary>Gets a value indicating whether <see cref="OnWrite"/> has not run yet.</summary>
    internal bool Waiting => OnWrite is not null;

    /// <inheritdoc/>
    public (nint Handle, int Error) Open(string path)
    {
        var handle = _next;
        _next++;
        _open.Add(handle, path);
        return (handle, 0);
    }

    /// <inheritdoc/>
    public (bool Succeeded, int Error) Flush(nint handle) =>
        Reaches(Directory.Exists(_open[handle]) ? "directory" : "flush") ? (false, AccessDenied) : (true, 0);

    /// <inheritdoc/>
    public (bool Succeeded, int Error) Close(nint handle)
    {
        _ = _open.Remove(handle, out var path);
        if (File.Exists(path) && Reaches("rename"))
        {
            // The rename that follows this barrier then fails, because its source is gone.
            File.Delete(path);
        }

        return (true, 0);
    }

    /// <summary>Writes one encrypted batch, or only half of it when this step fails.</summary>
    /// <param name="stream">Staged file.</param>
    /// <param name="block">Encrypted batch.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Completion of the write.</returns>
    /// <exception cref="IOException">This step was selected to fail.</exception>
    internal async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> block, CancellationToken token)
    {
        if (OnWrite is { } work)
        {
            OnWrite = null;
            await work();
        }

        if (Reaches("write"))
        {
            await stream.WriteAsync(block[..(block.Length / Half)], token);
            throw new IOException("Injected write failure.");
        }

        await stream.WriteAsync(block, token);
    }

    /// <summary>Records a step and copies the files that a crash at this moment would leave.</summary>
    /// <param name="step">Step name.</param>
    /// <returns>Whether the step must fail.</returns>
    private bool Reaches(string step)
    {
        if (!Enabled)
        {
            return false;
        }

        var number = Steps.Count;
        Steps.Add(step);
        if (Copies is not null)
        {
            var target = Path.Combine(Directory.CreateDirectory(Path.Combine(Copies, $"{number}")).FullName, "secure.dbrx");
            EncryptedFixture.Copy(database, target);
            File.WriteAllBytes($"{target}.{Guid.NewGuid():N}.tmp", [0]);
            States.Add(target);
        }

        return number == FailAt;
    }
}
