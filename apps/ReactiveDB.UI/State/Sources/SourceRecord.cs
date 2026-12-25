// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Sources;

/// <summary>What the application remembers about one database file.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Keys">Field that identifies a row, by table created by a .NET application. A null field keeps every distinct row.</param>
/// <param name="Attachments">Databases that are attached again when this one opens.</param>
/// <param name="WorkingFolder">Folder whose files queries can read, null for the folder of the database, or an empty text for none.</param>
internal sealed record SourceRecord(
    string Path,
    IReadOnlyDictionary<string, string?>? Keys = null,
    IReadOnlyList<SavedAttachment>? Attachments = null,
    string? WorkingFolder = null)
{
    /// <summary>Gets a value indicating whether nothing is worth remembering.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsEmpty => Keys is null or { Count: 0 } && Attachments is null or { Count: 0 } && WorkingFolder is null;
}
