// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a table function scan and its advisory pushdown hints.</summary>
[System.Diagnostics.DebuggerDisplay("Arguments = {Arguments.Count}, Projection = {Projection.Count}, Filters = {Filters.Count}, Limit = {Limit}")]
public sealed class ApplicationTableScan
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationTableScan"/> class.</summary>
    /// <param name="arguments">Engine-owned argument values.</param>
    /// <param name="projection">Engine-owned requested column ordinals.</param>
    /// <param name="filters">Engine-owned advisory filters.</param>
    /// <param name="limit">Advisory maximum row count, if available.</param>
    /// <param name="estimatedRows">Estimate of the binding, if available.</param>
    internal ApplicationTableScan(object?[] arguments, int[] projection, ApplicationTableFilter[] filters, int? limit, long? estimatedRows = null)
    {
        Arguments = Array.AsReadOnly(arguments);
        Projection = Array.AsReadOnly(projection);
        Filters = Array.AsReadOnly(filters);
        Limit = limit;
        EstimatedRows = estimatedRows;
    }

    /// <summary>Gets the SQL argument values, including nulls.</summary>
    public IReadOnlyList<object?> Arguments { get; }

    /// <summary>Gets requested zero-based column ordinals, including filter columns, in ascending order.</summary>
    public IReadOnlyList<int> Projection { get; }

    /// <summary>Gets advisory filters; the engine also applies the complete predicate.</summary>
    public IReadOnlyList<ApplicationTableFilter> Filters { get; }

    /// <summary>Gets an advisory row limit, if safe to push down.</summary>
    public int? Limit { get; }

    /// <summary>Gets the declared estimate of the unfiltered row count, or null when it is unknown.</summary>
    public long? EstimatedRows { get; }
}
