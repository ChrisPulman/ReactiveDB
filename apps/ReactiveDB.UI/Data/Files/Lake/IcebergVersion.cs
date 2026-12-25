// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>One snapshot of an Iceberg table.</summary>
/// <param name="Id">Identity.</param>
/// <param name="Parent">Snapshot before it, or null.</param>
/// <param name="Time">Time of the change, or null.</param>
/// <param name="Operation">Kind of change, such as <c>append</c>, or an empty string.</param>
/// <param name="Rows">Number of rows, or null when the writer did not store it, or when files with deletions reduce it by a number that only a read finds.</param>
/// <param name="Added">Rows added, or null.</param>
/// <param name="Deleted">Rows deleted, or null.</param>
/// <param name="Files">Number of data files, or null.</param>
/// <param name="ManifestList">Location of the list of its files.</param>
internal sealed record IcebergVersion(
    long Id,
    long? Parent,
    DateTimeOffset? Time,
    string Operation,
    long? Rows,
    long? Added,
    long? Deleted,
    long? Files,
    string ManifestList);
