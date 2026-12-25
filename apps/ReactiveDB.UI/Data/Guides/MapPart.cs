// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Consecutive coordinates of a shape that are drawn together.</summary>
/// <param name="Kind">How they are drawn.</param>
/// <param name="Start">Index of the first point.</param>
/// <param name="Count">Number of points.</param>
internal readonly record struct MapPart(ShapeKind Kind, int Start, int Count);
