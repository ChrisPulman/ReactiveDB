// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>How a part of a shape is drawn.</summary>
internal enum ShapeKind
{
    /// <summary>Separate points.</summary>
    Point = 0,

    /// <summary>One connected line.</summary>
    Line = 1,

    /// <summary>One closed ring that is filled, or that cuts a hole when it runs clockwise.</summary>
    Area = 2,
}
