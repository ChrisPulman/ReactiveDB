// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Shares a volatile recursive producer across scans within one execution.</summary>
internal sealed class SqlRecursiveReplay
{
    /// <summary>Accepted rows in encounter order for each member.</summary>
    private readonly List<List<Row>> _buffers = [];

    /// <summary>Column layouts for bounded member replay.</summary>
    private readonly List<string[]> _layouts = [];

    /// <summary>Execution-local packed replay buffers.</summary>
    private SqlRecursiveSpillBuffer[]? _spillBuffers;

    /// <summary>Cursor owned by the enclosing execution, including between partial scans.</summary>
    private IAsyncEnumerator<Row>? _cursor;

    /// <summary>Initializes a new instance of the <see cref="SqlRecursiveReplay"/> class.</summary>
    /// <param name="source">Component stream factory.</param>
    internal SqlRecursiveReplay(Func<SqlRecursiveReplay, IAsyncEnumerable<Row>> source) => Source = source(this);

    /// <summary>Gets or sets the member emitting the current row.</summary>
    internal int Member { get; set; }

    /// <summary>Gets the single producer of the component.</summary>
    private IAsyncEnumerable<Row> Source { get; }

    /// <summary>Registers a member before execution starts.</summary>
    /// <param name="input">Bound member metadata.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Replayable member.</returns>
    internal SqlResult Register(SqlResult input, CancellationToken token)
    {
        var rows = new List<Row>();
        _buffers.Add(rows);
        return input with { Rows = Read(rows, token) };
    }

    /// <summary>Registers a member using the component's chosen storage path.</summary>
    /// <param name="input">Bound member metadata.</param>
    /// <param name="bounded">Whether execution uses packed generations.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Replayable member.</returns>
    internal SqlResult Register(SqlResult input, bool bounded, CancellationToken token) =>
        bounded ? RegisterSpill(input, false, token) : Register(input, token);

    /// <summary>Registers a member whose shared output uses the statement memory and disk accounts.</summary>
    /// <param name="input">Bound member metadata.</param>
    /// <param name="eager">Whether to finish the definition before exposing any row.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Replayable member.</returns>
    internal SqlResult RegisterSpill(SqlResult input, bool eager, CancellationToken token)
    {
        var index = _layouts.Count;
        _layouts.Add(input.Names);
        return input with { Rows = ReadSpill(index, eager, token) };
    }

    /// <summary>Releases a suspended producer after early termination.</summary>
    /// <returns>Disposal completion.</returns>
    internal ValueTask CloseAsync() => _spillBuffers is { } buffers ? CloseSpillAsync(buffers) : _cursor?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>Disposes the producer and all its bounded replay buffers.</summary>
    /// <param name="buffers">Execution-local member output.</param>
    /// <returns>Disposal completion.</returns>
    private async ValueTask CloseSpillAsync(SqlRecursiveSpillBuffer[] buffers)
    {
        try
        {
            await _cursor!.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            foreach (var buffer in buffers)
            {
                buffer.Dispose();
            }
        }
    }

    /// <summary>Replays a bounded prefix and resumes the producer only when necessary.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="eager">Whether to consume the source before returning output.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Accepted rows in encounter order.</returns>
    private async IAsyncEnumerable<Row> ReadSpill(int index, bool eager, [EnumeratorCancellation] CancellationToken token)
    {
        _cursor ??= Source.GetAsyncEnumerator(token);
        var resources = SqlStatementLimits.Resources!;
        var buffers = _spillBuffers ??= _layouts.ConvertAll(names => new SqlRecursiveSpillBuffer(resources, names)).ToArray();
        var buffer = buffers[index];
        if (eager)
        {
            while (await _cursor.MoveNextAsync().ConfigureAwait(false))
            {
                SqlStatementLimits.Active.CheckBuffer(buffer.Count + 1L);
                buffer.Add(_cursor.Current, token);
            }

            await foreach (var row in buffer.WithCancellation(token).ConfigureAwait(false))
            {
                yield return row;
            }

            yield break;
        }

        using var reader = buffer.Read(token).GetEnumerator();
        var position = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (position < buffer.Count)
            {
                _ = reader.MoveNext();
                yield return reader.Current;
                position++;
                continue;
            }

            if (!await _cursor.MoveNextAsync().ConfigureAwait(false))
            {
                yield break;
            }

            buffers[Member].Add(_cursor.Current, token);
        }
    }

    /// <summary>Replays the prefix and pulls only until the next requested row is available.</summary>
    /// <param name="rows">Member output.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Accepted rows for this member.</returns>
    private async IAsyncEnumerable<Row> Read(List<Row> rows, [EnumeratorCancellation] CancellationToken token)
    {
        _cursor ??= Source.GetAsyncEnumerator(token);
        var position = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (position < rows.Count)
            {
                yield return rows[position];
                position++;
                continue;
            }

            if (!await _cursor.MoveNextAsync().ConfigureAwait(false))
            {
                yield break;
            }

            _buffers[Member].Add(_cursor.Current);
        }
    }
}
