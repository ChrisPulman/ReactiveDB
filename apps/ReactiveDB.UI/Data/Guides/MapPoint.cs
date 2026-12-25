// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Position in the units of the data or in pixels.</summary>
/// <param name="X">Horizontal value, such as degrees east.</param>
/// <param name="Y">Vertical value, such as degrees north.</param>
internal readonly record struct MapPoint(double X, double Y);
