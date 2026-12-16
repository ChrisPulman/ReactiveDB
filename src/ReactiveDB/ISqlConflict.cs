// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves INSERT conflict actions against secondary unique keys.</summary>
/// <typeparam name="TKey">Primary or hidden identity.</typeparam>
/// <typeparam name="TRow">Stored row type.</typeparam>
internal interface ISqlConflict<out TKey, in TRow>
{
    /// <summary>Checks stored keys and earlier accepted proposals.</summary>
    /// <param name="row">Proposed row.</param>
    /// <returns>Whether the proposal participates in the write.</returns>
    bool Accept(TRow row);

    /// <summary>Finds a row to update, or uses the new row identity.</summary>
    /// <param name="row">Incoming row.</param>
    /// <returns>Index lookup key.</returns>
    TKey Resolve(TRow row);
}
