// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Types that rows of another source can have when the engine reads them.</summary>
internal enum HubSlot
{
    /// <summary>Whole numbers.</summary>
    Whole = 0,

    /// <summary>Approximate numbers.</summary>
    Real = 1,

    /// <summary>Exact numbers with decimal places.</summary>
    Exact = 2,

    /// <summary>True or false.</summary>
    Flag = 3,

    /// <summary>Text, also of values that the engine converts, such as dates.</summary>
    Text = 4,
}
