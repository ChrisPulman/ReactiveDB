// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies one optimistic write attempt on a database handle.</summary>
/// <param name="DatabaseId">Identity scoped to the database handle.</param>
/// <param name="AttemptId">Fresh identity for this individual attempt.</param>
/// <param name="Number">Attempt number within the write operation.</param>
/// <param name="BaseVersion">Database version observed when the attempt began.</param>
[System.Diagnostics.DebuggerDisplay("Attempt {Number}, BaseVersion = {BaseVersion}, AttemptId = {AttemptId}")]
public readonly record struct DatabaseWriteAttempt(Guid DatabaseId, Guid AttemptId, int Number, long BaseVersion);
