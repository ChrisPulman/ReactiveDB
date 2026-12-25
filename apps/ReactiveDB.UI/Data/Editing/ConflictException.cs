// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Leaves a transaction without storing anything when other writers changed the rows first.</summary>
internal sealed class ConflictException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ConflictException"/> class.</summary>
    public ConflictException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ConflictException"/> class.</summary>
    /// <param name="message">Reason.</param>
    public ConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ConflictException"/> class.</summary>
    /// <param name="message">Reason.</param>
    /// <param name="innerException">Cause.</param>
    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ConflictException"/> class.</summary>
    /// <param name="conflicts">Rows changed by other writers.</param>
    internal ConflictException(IReadOnlyList<RowConflict> conflicts)
        : base("Other writers changed the rows first.") => Conflicts = conflicts;

    /// <summary>Gets the rows changed by other writers.</summary>
    internal IReadOnlyList<RowConflict> Conflicts { get; } = [];
}
