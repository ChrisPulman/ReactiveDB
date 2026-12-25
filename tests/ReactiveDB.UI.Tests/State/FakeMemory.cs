// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Memory that records the clean-ups of a test.</summary>
internal sealed class FakeMemory : IObjectMemory
{
    /// <inheritdoc/>
    public long Used { get; set; }

    /// <inheritdoc/>
    public long Finished { get; set; }

    /// <summary>Gets or sets a value indicating whether a collection finishes at once.</summary>
    internal bool IsQuick { get; set; } = true;

    /// <summary>Gets the clean-ups in their order.</summary>
    internal string Log { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public void Collect()
    {
        Log += "collect ";
        Finished += IsQuick ? 1 : 0;
    }

    /// <inheritdoc/>
    public void Compact() => Log += "compact ";
}
