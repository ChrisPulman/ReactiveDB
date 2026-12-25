// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Names of the metrics that health queries return.</summary>
internal static class HealthMetric
{
    /// <summary>Open connections and the most that are allowed.</summary>
    internal const string Connections = "connections";

    /// <summary>Pages found in memory and all pages that were requested.</summary>
    internal const string Cache = "cache";

    /// <summary>Age of the oldest transaction number and the number at which the server stops.</summary>
    internal const string Wraparound = "wraparound";

    /// <summary>Tables with many rows that were deleted or replaced but still need space.</summary>
    internal const string Dead = "dead";

    /// <summary>Tables that were never analyzed.</summary>
    internal const string Unanalyzed = "unanalyzed";

    /// <summary>Indexes that an interrupted build left unusable.</summary>
    internal const string Invalid = "invalid";

    /// <summary>Sessions that wait for another session.</summary>
    internal const string Blocked = "blocked";

    /// <summary>Sessions that keep a transaction open without working.</summary>
    internal const string Idle = "idle";

    /// <summary>Tables without a primary key.</summary>
    internal const string Keys = "keys";

    /// <summary>Tables that are stored without transactions and foreign keys.</summary>
    internal const string Engine = "engine";

    /// <summary>Free space inside a file or table and its complete size.</summary>
    internal const string Free = "free";

    /// <summary>Statements that took longer than the server considers normal, and all statements.</summary>
    internal const string Slow = "slow";
}
