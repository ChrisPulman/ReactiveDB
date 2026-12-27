// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Projects affected rows before a write can publish its new index.</summary>
/// <typeparam name="T">Typed table row.</typeparam>
internal sealed class SqlReturning<T>
{
    /// <summary>Bound output expressions.</summary>
    private readonly SqlRowProjector<T> _projector;

    /// <summary>Results private to the executing command.</summary>
    private readonly List<Row> _rows;

    /// <summary>Action visible while projecting a merge result.</summary>
    private string? _action;

    /// <summary>Initializes a new instance of the <see cref="SqlReturning{T}"/> class.</summary>
    /// <param name="command">Parsed mutation.</param>
    /// <param name="columns">Table schema.</param>
    /// <param name="rows">Destination for projected values.</param>
    /// <param name="started">Transaction start.</param>
    /// <exception cref="InvalidOperationException">A wildcard requires mapped columns.</exception>
    internal SqlReturning(Match command, IReadOnlyDictionary<string, Func<T, object?>> columns, List<Row> rows, SqlTransactionContext? started)
    {
        var bindings = new Dictionary<string, Func<T, object?>>(columns, StringComparer.OrdinalIgnoreCase);
        if (command.Groups["merge"].Success)
        {
            bindings["merge_action"] = _ => _action;
        }

        var names = SqlProjection.Bind(command, command.Groups["output"].Value.Trim(), columns, bindings, null);
        if (names.Length == 0)
        {
            throw new InvalidOperationException("Register SQL columns before requesting RETURNING *.");
        }

        SqlClock.MapWrite(command.Groups["output"].Value, started, bindings);
        var aliases = SqlProjection.BindAliases(names, bindings);
        _projector = new(names, aliases, SqlQuotedNames.Decode(names));
        _rows = rows;
    }

    /// <summary>Projects a known-size batch without growing the result list repeatedly.</summary>
    /// <param name="batch">Rows accepted for insertion.</param>
    /// <param name="token">Cancellation before publication.</param>
    internal void AddBatch(List<T> batch, CancellationToken token)
    {
        _ = _rows.EnsureCapacity(batch.Count);
        foreach (var row in batch)
        {
            token.ThrowIfCancellationRequested();
            Add(row);
        }
    }

    /// <summary>Projects a single changed target with its merge action.</summary>
    /// <param name="row">Affected target.</param>
    /// <param name="action">Action label.</param>
    internal void Add(T row, string action)
    {
        _action = action;
        Add(row);
    }

    /// <summary>Evaluates each requested field for one accepted row.</summary>
    /// <param name="row">Deleted original or final replacement.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(T row) => _rows.Add(_projector.Project(row));
}
