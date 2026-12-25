// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Computes rows, records what was asked for and waits while a test holds the gate.</summary>
/// <param name="total">Number of rows.</param>
internal sealed class GeneratedReader(int total) : IRelationReader
{
    /// <summary>Guards the records.</summary>
    private readonly Lock _gate = new();

    /// <summary>Offsets that finished.</summary>
    private readonly List<long> _finished = [];

    /// <summary>Offsets that were stopped.</summary>
    private readonly List<long> _stopped = [];

    /// <summary>Gets or sets a task that every page waits for.</summary>
    internal Func<long, Task> Wait { get; set; } = static _ => Task.CompletedTask;

    /// <summary>Gets or sets a task that the count waits for.</summary>
    internal Task WaitCount { get; set; } = Task.CompletedTask;

    /// <summary>Gets or sets the function that tells the key of the first row. It grows when others delete rows at the start.</summary>
    internal Func<int> First { get; set; } = static () => 0;

    /// <summary>Gets or sets the failure of the next read.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Gets the number of reads that had to wait.</summary>
    internal int Waiting { get; private set; }

    /// <summary>Gets a value indicating whether the reader was closed.</summary>
    internal bool IsClosed { get; private set; }

    /// <summary>Gets the offsets that finished.</summary>
    internal long[] Finished
    {
        get
        {
            lock (_gate)
            {
                return [.. _finished];
            }
        }
    }

    /// <summary>Gets the offsets that were stopped.</summary>
    internal long[] Stopped
    {
        get
        {
            lock (_gate)
            {
                return [.. _stopped];
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        var wait = Wait(offset);
        Waiting += wait.IsCompleted ? 0 : 1;
        try
        {
            await wait.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            lock (_gate)
            {
                _stopped.Add(offset);
            }

            throw;
        }

        if (Failure is { } failure)
        {
            Failure = null;
            throw failure;
        }

        lock (_gate)
        {
            _finished.Add(offset);
        }

        var descending = query.Sort is [{ Descending: true }, ..];
        var rows = new object?[(int)Math.Clamp(total - offset, 0, count)][];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = First() + (descending ? total - 1 - (int)offset - index : (int)offset + index);
            rows[index] = [id, $"name {id}"];
        }

        return rows;
    }

    /// <inheritdoc/>
    public async ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        await WaitCount.WaitAsync(cancellationToken);
        return total;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        IsClosed = true;
        return ValueTask.CompletedTask;
    }
}
