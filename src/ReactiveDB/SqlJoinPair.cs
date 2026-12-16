// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Two source rows with null representing the absent side of an outer join.</summary>
/// <param name="Left">Left row.</param>
/// <param name="Right">Right row.</param>
internal readonly record struct SqlJoinPair(object? Left, Row? Right);
