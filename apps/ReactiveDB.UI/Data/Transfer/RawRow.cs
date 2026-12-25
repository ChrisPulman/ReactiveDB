// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A row before its values are converted for the destination.</summary>
/// <param name="Number">Position in the source, starting at one. Header lines are not counted.</param>
/// <param name="Values">Values in the order of the source columns.</param>
/// <param name="Problem">Reason why the whole row cannot be used, or null.</param>
internal readonly record struct RawRow(long Number, object?[] Values, string? Problem = null);
