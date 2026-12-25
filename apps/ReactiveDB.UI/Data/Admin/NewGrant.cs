// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Rights to give to an account.</summary>
/// <param name="User">Account as the server lists it.</param>
/// <param name="Target">Schema or table, or a database, whose name is empty for the complete server.</param>
/// <param name="Level">Extent of the rights.</param>
/// <param name="MayPassOn">Whether the account can give them to others.</param>
/// <param name="IsLasting">Whether they also cover tables that are created later, for a PostgreSQL schema.</param>
internal sealed record NewGrant(string User, CatalogItem Target, GrantLevel Level, bool MayPassOn, bool IsLasting);
