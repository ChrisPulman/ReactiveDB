// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A named counter.</summary>
/// <param name="Start">First value.</param>
/// <param name="Increment">Difference between values.</param>
/// <param name="Minimum">Smallest value, or null for the default.</param>
/// <param name="Maximum">Largest value, or null for the default.</param>
/// <param name="Cycles">Whether it starts again after the last value.</param>
internal sealed record SequenceModel(long Start = 1, long Increment = 1, long? Minimum = null, long? Maximum = null, bool Cycles = false);
