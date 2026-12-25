// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Selects one mark of a chart.</summary>
/// <param name="Series">Position of the series.</param>
/// <param name="Index">Position of the mark in the series.</param>
internal readonly record struct ChartHit(int Series, int Index);
