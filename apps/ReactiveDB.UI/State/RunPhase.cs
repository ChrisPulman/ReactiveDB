// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Progress of a query.</summary>
internal enum RunPhase
{
    /// <summary>The statement or its rows are being processed.</summary>
    Running = 0,

    /// <summary>Every requested row was received.</summary>
    Completed = 1,

    /// <summary>The user stopped the query.</summary>
    Canceled = 2,

    /// <summary>The source reported an error.</summary>
    Failed = 3,
}
