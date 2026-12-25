// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>How a database file is opened.</summary>
internal sealed record NativeOpenOptions
{
    /// <summary>Gets a value indicating whether the file must be new.</summary>
    internal bool Create { get; init; }

    /// <summary>Gets a value indicating whether every change is refused.</summary>
    internal bool IsReadOnly { get; init; }

    /// <summary>Gets what belongs to the opened database and is disposed after it was closed, such as a temporary copy, or null.</summary>
    internal IDisposable? Owned { get; init; }

    /// <summary>
    /// Gets the question asked for each table that a .NET application created: which of its fields identifies a row. A null answer keeps
    /// every distinct row. Without a question the suggested field is used.
    /// </summary>
    internal Func<UnknownTable, CancellationToken, Task<string?>>? AskKey { get; init; }
}
