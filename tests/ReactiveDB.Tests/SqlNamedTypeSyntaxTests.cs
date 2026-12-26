// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>DDL-13 creation, naming, removal and syntax error evidence.</summary>
public sealed class SqlNamedTypeSyntaxTests
{
    /// <summary>Type statements honor schema qualification, search paths and optional existence.</summary>
    /// <param name="setup">Successful statements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TYPE n AS INTEGER; DROP TYPE n; CREATE TYPE n AS BIGINT")]
    [Arguments("CREATE TYPE n AS INTEGER; CREATE TYPE IF NOT EXISTS N AS BIGINT; DROP TYPE n RESTRICT")]
    [Arguments("DROP TYPE IF EXISTS absent; DROP TYPE IF EXISTS main.absent CASCADE")]
    [Arguments("CREATE SCHEMA s; CREATE TYPE s.n AS INTEGER; DROP TYPE reactivedb.s.n")]
    [Arguments("CREATE SCHEMA s; USE s; CREATE TYPE n AS INTEGER; DROP TYPE n")]
    [Arguments("CREATE SCHEMA s; CREATE TYPE s.n AS INTEGER; SET search_path = 'main,s'; DROP TYPE n")]
    [Arguments("CREATE TYPE \"main\".\"n\" AS INTEGER; DROP TYPE \"reactivedb\".\"main\".\"n\"")]
    [Arguments("CREATE TYPE n AS ENUM ('a;b', 'it''s'); DROP TYPE n CASCADE")]
    [Arguments("CREATE TABLE n (i INTEGER); CREATE TYPE n AS INTEGER; DROP TYPE n; DROP TABLE n")]
    [Arguments("BEGIN; CREATE TYPE n AS INTEGER; SAVEPOINT p; DROP TYPE n; ROLLBACK TO p; DROP TYPE n; COMMIT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Accepts(string setup) => ReadsAsync(setup, "SELECT 1", "1");

    /// <summary>Invalid definitions and names fail with stable error types.</summary>
    /// <param name="setup">Existing catalog.</param>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="error">Expected error type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TYPE n AS INTEGER", "CREATE TYPE N AS BIGINT", typeof(InvalidOperationException))]
    [Arguments("", "DROP TYPE absent", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE TYPE absent.n AS INTEGER", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE TYPE other.main.n AS INTEGER", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE TYPE temp.n AS INTEGER", typeof(FormatException))]
    [Arguments("", "DROP TYPE temp.n", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n⁀x AS INTEGER", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS", typeof(FormatException))]
    [Arguments("", "CREATE TYPE AS INTEGER", typeof(FormatException))]
    [Arguments("", "CREATE OR REPLACE TYPE n AS INTEGER", typeof(FormatException))]
    [Arguments("", "DROP TYPE n extra", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS ENUM ('unterminated)", typeof(ArgumentException))]
    [Arguments("", "CREATE TYPE n AS ENUM ()", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS ENUM ('a', 'a')", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS ENUM ('a', 1)", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS n", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS missing", typeof(FormatException))]
    [Arguments("", "CREATE TYPE n AS INT NOT NULL", typeof(FormatException))]
    [Arguments("", "CREATE TYPE ENUM AS INTEGER", typeof(FormatException))]
    [Arguments("", "CREATE TYPE INTEGER AS BIGINT", typeof(FormatException))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Rejects(string setup, string sql, Type error) => RejectsAsync(setup, sql, error);
}
