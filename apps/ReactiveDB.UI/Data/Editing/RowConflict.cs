// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A change refused because another writer changed the row first.</summary>
/// <param name="Index">Position in the submitted changes.</param>
/// <param name="Current">Stored values now, or null when the row was deleted.</param>
internal sealed record RowConflict(int Index, object?[]? Current);
