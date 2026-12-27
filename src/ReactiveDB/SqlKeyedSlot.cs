// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Retains one key's reductions, published row and discovery position.</summary>
/// <param name="states">Private payload accumulators.</param>
/// <param name="position">Ordinal of the first candidate for this key.</param>
internal sealed class SqlKeyedSlot(SqlAggregate<Row>.Payload[] states, long position)
{
    /// <summary>Gets the running reductions.</summary>
    internal SqlAggregate<Row>.Payload[] States { get; } = states;

    /// <summary>Gets or sets the ordinal that orders keys by discovery.</summary>
    internal long Position { get; set; } = position;

    /// <summary>Gets or sets the ordinal that orders the changes of one generation.</summary>
    internal long Touched { get; set; } = position;

    /// <summary>Gets or sets the most recent unpublished candidate.</summary>
    internal Row? Last { get; set; }

    /// <summary>Gets or sets the row of the last completed generation.</summary>
    internal Row? Published { get; set; }

    /// <summary>Gets or sets the retained memory charge.</summary>
    internal long Charge { get; set; }

    /// <summary>Folds one candidate in encounter order.</summary>
    /// <param name="row">Candidate.</param>
    internal void Fold(Row row)
    {
        Last = row;
        foreach (ref var state in States.AsSpan())
        {
            state.Add(row);
        }
    }

    /// <summary>Commits the touched key once.</summary>
    /// <param name="plan">Key layout.</param>
    /// <param name="mode">Whether finishing waits for convergence and whether unchanged rows stay in place.</param>
    /// <returns>The row to forward, or null when the key converged.</returns>
    internal Row? Publish(SqlRecursiveKey plan, (bool Defer, bool Changes) mode)
    {
        var result = mode.Defer ? Last! : plan.Finish(Last!, States);
        Last = null;
        if (mode.Changes && Published is { } previous && plan.Contents.Equals(previous, result))
        {
            return null;
        }

        Published = result;
        return result;
    }
}
