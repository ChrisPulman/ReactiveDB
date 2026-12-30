// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Browser;

/// <summary>Reports that another tab or handle stored newer data, which this save did not replace.</summary>
/// <remarks>The unsaved data stays in memory. Open the database again, apply the changes to the newer data and save.</remarks>
public sealed class BrowserCheckpointConflictException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="BrowserCheckpointConflictException"/> class.</summary>
    public BrowserCheckpointConflictException()
        : this("Another tab or handle has stored newer data. Nothing was replaced. Reload the database, apply the changes again and save.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="BrowserCheckpointConflictException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    public BrowserCheckpointConflictException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="BrowserCheckpointConflictException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    /// <param name="innerException">Failure reported by the storage.</param>
    public BrowserCheckpointConflictException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the failure for a revision that the storage module refused.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="error">Failure of the storage module.</param>
    /// <returns>The failure to throw.</returns>
    internal static BrowserCheckpointConflictException Create(string name, Exception error) =>
        new($"Another tab or handle has stored newer data for '{name}'. Nothing was replaced. Reload the database, apply the changes again and save.", error);
}
