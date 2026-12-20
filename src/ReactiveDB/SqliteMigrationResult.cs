// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an acknowledged successful migration. Failures throw and return no success result.</summary>
/// <param name="Rows">Number of rows read, converted and committed.</param>
/// <param name="Batches">Number of nonempty bulk insert batches.</param>
/// <param name="Version">Destination catalog version after the final commit.</param>
/// <param name="Atomic">Whether publication used one transaction.</param>
[System.Diagnostics.DebuggerDisplay("Rows = {Rows}, Batches = {Batches}, Version = {Version}")]
public sealed record SqliteMigrationResult(long Rows, long Batches, long Version, bool Atomic);
