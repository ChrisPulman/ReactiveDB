// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an advisory comparison against a table function column.</summary>
[System.Diagnostics.DebuggerDisplay("Column = {Column}, Operator = {Operator}")]
public sealed class ApplicationTableFilter
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationTableFilter"/> class.</summary>
    /// <param name="column">Resolved ordinal.</param>
    /// <param name="operation">Parsed comparison operator.</param>
    /// <param name="value">Typed literal.</param>
    internal ApplicationTableFilter(int column, string operation, object value)
    {
        Column = column;
        Operator = operation;
        Value = value;
    }

    /// <summary>Gets the zero-based column ordinal.</summary>
    public int Column { get; }

    /// <summary>Gets the SQL comparison operator.</summary>
    public string Operator { get; }

    /// <summary>Gets the non-null literal operand.</summary>
    public object Value { get; }
}
