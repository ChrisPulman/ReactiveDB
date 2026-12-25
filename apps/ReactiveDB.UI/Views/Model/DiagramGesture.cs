// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Model;

/// <summary>What a pressed pointer does in a diagram.</summary>
internal enum DiagramGesture
{
    /// <summary>Nothing is pressed.</summary>
    None = 0,

    /// <summary>The whole diagram moves.</summary>
    Pan = 1,

    /// <summary>A table moves.</summary>
    Move = 2,

    /// <summary>A line to another table is drawn.</summary>
    Relate = 3,
}
