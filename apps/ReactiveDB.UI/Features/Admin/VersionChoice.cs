// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>An earlier state of a database.</summary>
/// <param name="Version">Commit number.</param>
/// <param name="Snapshot">Snapshot in memory, or null for a version of the change log.</param>
internal sealed record VersionChoice(long Version, SnapshotPin? Snapshot);
