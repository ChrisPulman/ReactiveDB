// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One decoded physical column, with a nullable value aligned to every level pair.</summary>
/// <param name="Repetition">Complete repetition stream.</param>
/// <param name="Definition">Complete definition stream.</param>
/// <param name="Values">Decoded values including absent placeholders.</param>
[System.Diagnostics.DebuggerDisplay("Entries = {Values.Length}")]
internal sealed record ParquetDecodedLeaf(uint[] Repetition, uint[] Definition, object?[] Values);
