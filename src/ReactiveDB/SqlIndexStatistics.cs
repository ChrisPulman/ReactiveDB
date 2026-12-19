// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact key counts for one analyzed index.</summary>
/// <param name="Distinct">Distinct non-null keys.</param>
/// <param name="Keyed">Rows owning a non-null key.</param>
internal readonly record struct SqlIndexStatistics(long Distinct, long Keyed);
