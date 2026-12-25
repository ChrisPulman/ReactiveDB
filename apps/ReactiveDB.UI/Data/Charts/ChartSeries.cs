// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Marks that belong together and share a color.</summary>
/// <param name="Name">Name in the legend.</param>
/// <param name="Points">Marks in ascending horizontal order.</param>
internal sealed record ChartSeries(string Name, ChartPoint[] Points);
