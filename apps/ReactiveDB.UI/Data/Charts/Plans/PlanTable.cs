// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>A table in a statement.</summary>
/// <param name="Name">Table name without quotes.</param>
/// <param name="Schema">Schema, or null.</param>
/// <param name="Alias">Name inside the statement.</param>
internal sealed record PlanTable(string Name, string? Schema, string Alias);
