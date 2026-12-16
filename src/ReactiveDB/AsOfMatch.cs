// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies which right-hand order values qualify for a nearest match.</summary>
public enum AsOfMatch
{
    /// <summary>Greatest value less than or equal to the probe.</summary>
    AtOrBefore = 0,

    /// <summary>Greatest value strictly less than the probe.</summary>
    Before = 1,

    /// <summary>Least value greater than or equal to the probe.</summary>
    AtOrAfter = 2,

    /// <summary>Least value strictly greater than the probe.</summary>
    After = 3,
}
