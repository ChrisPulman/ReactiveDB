// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Marks the plan fields of one nested binding, so structured output can report parent and child nodes.</summary>
internal readonly record struct SqlExplainScope : IDisposable
{
    /// <summary>Role of an operand, derived table or join side.</summary>
    internal const string Input = "input";

    /// <summary>Role of a scalar, existence or membership subquery.</summary>
    internal const string Subquery = "subquery";

    /// <summary>Role of a WITH definition.</summary>
    internal const string Definition = "definition";

    /// <summary>Role of a recursive member.</summary>
    internal const string Step = "step";

    /// <summary>Recorded fields, or null when no plan is captured.</summary>
    private readonly List<object?[]>? _rows;

    /// <summary>Initializes a new instance of the <see cref="SqlExplainScope"/> struct.</summary>
    /// <param name="rows">Recorded fields, or null when no plan is captured.</param>
    /// <param name="role">Relationship to the enclosing node.</param>
    internal SqlExplainScope(List<object?[]>? rows, string role)
    {
        _rows = rows;
        _rows?.Add([null, role]);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _rows?.Add([null, null]);
}
