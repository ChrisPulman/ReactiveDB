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

    /// <summary>Releases a suspended producer after early termination.</summary>
    /// <returns>Disposal completion.</returns>
    internal ValueTask CloseAsync() => _cursor?.DisposeAsync() ?? ValueTask.CompletedTask;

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
