// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Kinds of differences that a list shows.</summary>
[Flags]
internal enum DifferenceKinds
{
    /// <summary>Shows nothing.</summary>
    None = 0,

    /// <summary>Shows rows that only the left side has.</summary>
    Left = 1 << 0,

    /// <summary>Shows rows that only the right side has.</summary>
    Right = 1 << 1,

    /// <summary>Shows rows with different values.</summary>
    Changed = 1 << 2,

    /// <summary>Shows every difference.</summary>
    All = Left | Right | Changed,
}
