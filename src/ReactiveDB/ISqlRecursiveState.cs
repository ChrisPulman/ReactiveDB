// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Owns the finite-budget state of one recursive member.</summary>
internal interface ISqlRecursiveState : IDisposable
{
    /// <summary>Admits one candidate that the logical limits already charged.</summary>
    /// <param name="row">Candidate.</param>
    /// <param name="budget">Shared logical limits.</param>
    /// <param name="bytes">Logical size of the candidate.</param>
    /// <returns>Whether to stream the candidate immediately.</returns>
    bool Accept(Row row, SqlRecursionBudget budget, long bytes);

    /// <summary>Publishes the completed generation to the bound step.</summary>
    /// <param name="budget">Shared logical limits.</param>
    /// <returns>Whether the next generation has work.</returns>
    ValueTask<bool> AdvanceAsync(SqlRecursionBudget budget);

    /// <summary>Reads rows that become visible only after convergence.</summary>
    /// <returns>Final rows, or an empty stream when rows were streamed on admission.</returns>
    IAsyncEnumerable<Row> ReadFinal();
}
