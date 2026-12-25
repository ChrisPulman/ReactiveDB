// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Charts;

/// <summary>What a tile shows at present.</summary>
/// <param name="Id">Identity of the tile.</param>
/// <param name="Result">Last good result, or null before the first one.</param>
/// <param name="Error">Problem of the last run, or null.</param>
/// <param name="Updated">Time of the last good result.</param>
/// <param name="IsMissing">Whether the source is not open.</param>
/// <param name="IsBusy">Whether the query runs now.</param>
internal sealed record TileState(string Id, TileResult? Result = null, string? Error = null, DateTimeOffset? Updated = null, bool IsMissing = false, bool IsBusy = false);
