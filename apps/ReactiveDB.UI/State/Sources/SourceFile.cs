// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Sources;

/// <summary>Content of the file that remembers sources.</summary>
/// <param name="Files">Database files, latest first.</param>
/// <param name="Connections">Saved server connections in the order of their names.</param>
internal sealed record SourceFile(IReadOnlyList<SourceRecord> Files, IReadOnlyList<SavedConnection> Connections)
{
    /// <summary>Gets the content before anything was remembered.</summary>
    internal static SourceFile Empty { get; } = new([], []);
}
