// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Leaves the transaction of an undo whose rows were changed again.</summary>
internal sealed class UndoConflictException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="UndoConflictException"/> class.</summary>
    public UndoConflictException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UndoConflictException"/> class.</summary>
    /// <param name="message">Reason.</param>
    public UndoConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UndoConflictException"/> class.</summary>
    /// <param name="message">Reason.</param>
    /// <param name="innerException">Cause.</param>
    public UndoConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UndoConflictException"/> class.</summary>
    /// <param name="conflicts">Rows that were changed again.</param>
    internal UndoConflictException(IReadOnlyList<UndoConflict> conflicts)
        : base("The rows were changed again.") => Conflicts = conflicts;

    /// <summary>Gets the rows that were changed again.</summary>
    internal IReadOnlyList<UndoConflict> Conflicts { get; } = [];
}
