// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Types of values that the user can enter for a parameter.</summary>
internal enum ParameterType
{
    /// <summary>A number, date or logical value when the text looks like one, otherwise text.</summary>
    Automatic = 0,

    /// <summary>Text as it is typed.</summary>
    Text = 1,

    /// <summary>A number with a dot before the decimals.</summary>
    Number = 2,

    /// <summary>A date with an optional time.</summary>
    Date = 3,

    /// <summary>True or false.</summary>
    Logical = 4,

    /// <summary>No value.</summary>
    Null = 5,
}
