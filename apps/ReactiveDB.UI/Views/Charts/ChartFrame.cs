// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Space and visible part of a chart.</summary>
/// <param name="Size">Available size.</param>
/// <param name="Title">Title above the chart, or null.</param>
/// <param name="Range">Visible part of the horizontal axis, or null for all of it.</param>
internal sealed record ChartFrame(Size Size, string? Title = null, ChartRange? Range = null);
