// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>A private copy of an earlier state that remembers where it came from. Closing its source removes the file.</summary>
/// <param name="origin">Database that the state belongs to.</param>
/// <param name="earlier">Earlier state.</param>
internal sealed class EarlierCopy(NativeStore origin, VersionChoice earlier) : IDisposable
{
    /// <summary>File of the copy.</summary>
    private readonly TemporaryCopy _copy = new();

    /// <summary>Gets the path of the copy.</summary>
    internal string Path => _copy.Path;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _copy.Dispose();

    /// <summary>Reports whether this is a copy of a state.</summary>
    /// <param name="store">Database.</param>
    /// <param name="choice">Earlier state of the database.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsOf(NativeStore store, VersionChoice choice) => ReferenceEquals(origin, store) && earlier == choice;
}
