// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds the schema, estimate and reader of one table function call.</summary>
[System.Diagnostics.DebuggerDisplay("Columns = {Columns.Count}, EstimatedRows = {EstimatedRows}")]
public sealed class ApplicationTableBinding
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationTableBinding"/> class.</summary>
    /// <param name="columns">Nonempty result schema in row order.</param>
    /// <param name="reader">Reads the rows of this call.</param>
    /// <exception cref="ArgumentException">The schema is empty or invalid.</exception>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public ApplicationTableBinding(IEnumerable<ApplicationTableColumn> columns, ApplicationTableReader reader)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(reader);
        Columns = ApplicationTableFunction.SnapshotColumns(columns);
        Reader = reader;
    }

    /// <summary>Gets the immutable ordered result schema.</summary>
    public IReadOnlyList<ApplicationTableColumn> Columns { get; }

    /// <summary>Gets a value indicating whether the reader uses scan hints.</summary>
    public bool EnablePushdown { get; init; } = true;

    /// <summary>Gets the estimated row count of this call, or null when it is unknown.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The estimate is negative.</exception>
    public long? EstimatedRows
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value.GetValueOrDefault(), nameof(value));
            field = value;
        }
    }

    /// <summary>Gets the batch reader.</summary>
    internal ApplicationTableReader Reader { get; }
}
