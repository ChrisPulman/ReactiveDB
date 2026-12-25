// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>An account to create.</summary>
/// <param name="Name">Name.</param>
/// <param name="Host">Computer it can sign in from, for MySQL and MariaDB.</param>
/// <param name="Password">Password, or an empty string for a PostgreSQL group that cannot sign in.</param>
/// <param name="CreatesDatabases">Whether it can create databases, for PostgreSQL.</param>
/// <param name="CreatesUsers">Whether it can create other accounts, for PostgreSQL.</param>
internal sealed record NewAccount(string Name, string Host, string Password, bool CreatesDatabases, bool CreatesUsers);
