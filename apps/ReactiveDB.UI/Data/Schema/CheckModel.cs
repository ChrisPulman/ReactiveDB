// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A row condition.</summary>
/// <param name="Name">Constraint name, or null.</param>
/// <param name="Expression">Condition as SQL, without the surrounding parentheses.</param>
internal sealed record CheckModel(string? Name, string Expression);
