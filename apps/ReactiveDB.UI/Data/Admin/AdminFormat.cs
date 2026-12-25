// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>How a value of an administration list is shown. Lists keep and sort the original values.</summary>
internal enum AdminFormat
{
    /// <summary>Text or a number that says how many.</summary>
    Text = 0,

    /// <summary>A number of bytes.</summary>
    Size = 1,

    /// <summary>A duration in seconds.</summary>
    Seconds = 2,

    /// <summary>A share from 0 to 100.</summary>
    Percent = 3,

    /// <summary>A point in time.</summary>
    Time = 4,

    /// <summary>A yes or no answer.</summary>
    YesNo = 5,

    /// <summary>Text or a number that names something, such as a session, which has no separators.</summary>
    Id = 6,
}
