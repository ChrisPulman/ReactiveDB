// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Keeps the latest progress and can act on it.</summary>
/// <param name="act">Receives every report, or null.</param>
internal sealed class WorkLog(Action<WorkProgress>? act = null) : IProgress<WorkProgress>
{
    /// <summary>Gets the latest progress.</summary>
    internal WorkProgress? Latest { get; private set; }

    /// <inheritdoc/>
    public void Report(WorkProgress value)
    {
        Latest = value;
        act?.Invoke(value);
    }
}
