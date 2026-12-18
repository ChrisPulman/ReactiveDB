// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.StorageExchange;

/// <summary>Typed row persisted through source-generated JSON metadata.</summary>
/// <param name="Id">Primary key.</param>
/// <param name="Sensor">Sensor label.</param>
/// <param name="Value">Exact measurement.</param>
/// <param name="Ratio">Optional floating-point ratio.</param>
/// <param name="At">Measurement instant with offset.</param>
/// <param name="Tags">Ordered labels.</param>
internal sealed record Reading(int Id, string Sensor, decimal Value, double? Ratio, DateTimeOffset At, string[] Tags);
