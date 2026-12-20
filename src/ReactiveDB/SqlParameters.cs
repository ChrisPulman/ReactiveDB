// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Prepares reusable SQL value parameter templates.</summary>
public static class SqlParameters
{
    /// <summary>Creates a template for one SELECT, WITH query, VALUES, INSERT, UPDATE or DELETE statement.</summary>
    /// <param name="sql">SQL containing ?, $1 or $name value parameters.</param>
    /// <returns>A reusable immutable template.</returns>
    public static SqlParameterTemplate Prepare(string sql) => new(sql);
}
