// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Code that runs when a table changes.</summary>
/// <param name="Name">Trigger name.</param>
/// <param name="Detail">Timing and events.</param>
/// <param name="Definition">Source text, or null.</param>
internal sealed record TriggerModel(string Name, string Detail, string? Definition);
