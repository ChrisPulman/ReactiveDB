// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable diagnostic log settings for one session.</summary>
internal sealed record SqlLogSettings
{
    /// <summary>Gets the settings for an unconfigured session.</summary>
    internal static SqlLogSettings Default { get; } = new();

    /// <summary>Gets whether diagnostic logging is enabled.</summary>
    internal bool Enabled { get; init; }

    /// <summary>Gets the maximum number of retained entries.</summary>
    internal int Capacity { get; init; } = 256;

    /// <summary>Gets the minimum severity.</summary>
    internal string Level { get; init; } = "info";

    /// <summary>Gets the diagnostic storage destination.</summary>
    internal string Storage { get; init; } = "memory";

    /// <summary>Gets the component filter.</summary>
    internal string Component { get; init; } = "all";

    /// <summary>Gets whether entries are flushed immediately.</summary>
    internal bool Flush { get; init; }
}
