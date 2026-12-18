// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Represents the SQL clock boundary after the last instant of a day.</summary>
internal readonly record struct SqlEndOfDay
{
    /// <summary>Returns the invariant SQL clock boundary.</summary>
    /// <returns>The clock text.</returns>
    public override string ToString() => "24:00:00";
}
