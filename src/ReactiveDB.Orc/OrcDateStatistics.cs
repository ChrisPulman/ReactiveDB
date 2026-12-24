// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Raw date bounds stored in an ORC footer.</summary>
/// <param name="Minimum">Minimum encoded signed day count.</param>
/// <param name="Maximum">Maximum encoded signed day count.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcDateStatistics(int? Minimum, int? Maximum);
