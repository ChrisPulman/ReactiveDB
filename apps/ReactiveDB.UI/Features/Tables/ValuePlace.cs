// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>The cell of a value that is shown in a larger window.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Format">Column rules.</param>
/// <param name="Refusal">Why the value cannot be changed, or null when it can.</param>
internal sealed record ValuePlace(string Name, ColumnFormat Format, string? Refusal);
