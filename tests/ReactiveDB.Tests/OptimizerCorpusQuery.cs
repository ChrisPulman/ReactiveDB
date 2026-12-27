// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>One side of a differential comparison.</summary>
/// <param name="Sql">Query text.</param>
internal sealed record OptimizerCorpusQuery(string Sql)
{
    /// <summary>Gets a value indicating whether the vector kernels may run.</summary>
    internal bool Vectorized { get; init; } = true;

    /// <summary>Gets a value indicating whether the structured plan contains measurements, which needs a second execution.</summary>
    internal bool Measured { get; init; } = true;

    /// <summary>Gets the kernel implementation.</summary>
    internal VectorExecution Mode { get; init; } = VectorExecution.Vector;

    /// <summary>Gets the fixed worker count of integer joins, or null for the default.</summary>
    internal int? JoinWorkers { get; init; }

    /// <summary>Gets session settings that apply only to this side.</summary>
    internal (string Name, string Value)[] Settings { get; init; } = [];
}
