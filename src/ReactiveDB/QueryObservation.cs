// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>A materialized SQL result tied to one committed database version.</summary>
/// <param name="Version">The committed version evaluated.</param>
/// <param name="Rows">Immutable projected row maps.</param>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, Count = {Rows.Length}")]
public sealed record QueryObservation(long Version, ImmutableArray<ImmutableDictionary<string, object?>> Rows);
