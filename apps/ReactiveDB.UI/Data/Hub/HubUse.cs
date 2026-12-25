// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Hub;

/// <summary>A place in a statement that reads a combined table.</summary>
/// <param name="Table">Table.</param>
/// <param name="Scope">SELECT that reads it.</param>
/// <param name="Start">First character of the name.</param>
/// <param name="End">Character after the name.</param>
/// <param name="Alias">Name of the table inside the SELECT.</param>
/// <param name="HasAlias">Whether the statement itself writes that name.</param>
/// <param name="FirstToken">First token of the name.</param>
/// <param name="LastToken">Last token of the name or its alias.</param>
internal sealed record HubUse(HubTable Table, HubScope Scope, int Start, int End, string Alias, bool HasAlias, int FirstToken, int LastToken);
