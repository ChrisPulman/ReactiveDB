// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;

namespace ReactiveDB.UI.Views;

/// <summary>Visible columns that move together.</summary>
/// <param name="First">First position.</param>
/// <param name="Last">Last position.</param>
/// <param name="Shift">Distance from the grid to the first column of the result.</param>
/// <param name="Clip">Horizontal part of the grid that shows these columns.</param>
internal readonly record struct GridArea(int First, int Last, double Shift, Rect Clip);
