// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>One engine optimization with a query that selects it and a reference that does not.</summary>
/// <param name="Name">Name in the documented list.</param>
/// <param name="Optimized">Query over the indexed tables. Placeholders name tables and seeded constants.</param>
/// <remarks>Tables: <c>{t}</c> has every column type, <c>{n}</c> has only integers and <c>{g}</c> has points.
/// Constants: <c>{id}</c>, <c>{k}</c>, <c>{v}</c>, <c>{few}</c> and <c>{set}</c>.</remarks>
internal sealed record OptimizerCorpusCase(string Name, string Optimized)
{
    /// <summary>Gets the reference query, or null for the same query over the unindexed tables.</summary>
    internal string? Reference { get; init; }

    /// <summary>Gets plan text that only the optimized side may contain.</summary>
    internal string? Marker { get; init; }

    /// <summary>Gets a value indicating whether the optimized side must read fewer rows instead.</summary>
    internal bool ReadsFewer { get; init; }

    /// <summary>Gets a value indicating whether the optimized side must write temporary files.</summary>
    internal bool Spills { get; init; }

    /// <summary>Gets a value indicating whether the query fully orders its output.</summary>
    internal bool Ordered { get; init; }

    /// <summary>Gets the fixed worker count of integer joins.</summary>
    internal int? JoinWorkers { get; init; }

    /// <summary>Gets the settings of the optimized side.</summary>
    internal (string Name, string Value)[] Settings { get; init; } = [];
}
