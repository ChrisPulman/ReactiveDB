// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>A name for a snapshot of an Iceberg table.</summary>
/// <param name="Name">Name.</param>
/// <param name="IsBranch">Whether new snapshots move the name. A tag stays where it is.</param>
/// <param name="Snapshot">Snapshot.</param>
internal sealed record IcebergReference(string Name, bool IsBranch, long Snapshot);
