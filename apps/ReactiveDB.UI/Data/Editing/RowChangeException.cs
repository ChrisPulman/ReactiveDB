// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A pending change that the source rejected. No change was stored.</summary>
internal sealed class RowChangeException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="RowChangeException"/> class.</summary>
    public RowChangeException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RowChangeException"/> class.</summary>
    /// <param name="message">Reason for the rejection.</param>
    public RowChangeException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RowChangeException"/> class.</summary>
    /// <param name="message">Reason for the rejection.</param>
    /// <param name="innerException">Failure reported by the source.</param>
    public RowChangeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets the position in the submitted changes.</summary>
    internal int Index { get; init; }

    /// <summary>Gets the rejected column, or null when the source did not name one.</summary>
    internal string? Column { get; init; }
}
