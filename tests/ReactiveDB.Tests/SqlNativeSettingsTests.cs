// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks effective session settings and their scalar accessor.</summary>
public sealed class SqlNativeSettingsTests
{
    /// <summary>Default digits.</summary>
    private const int DefaultDigits = 100_000;

    /// <summary>Session scope.</summary>
    private const string Scope = "SESSION";

    /// <summary>Reports the default effective settings and setting metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Defaults()
    {
        const string integer = "INTEGER";
        const int bytes = 268_435_456;
        const int iterations = 1_000_000;
        const int rows = 10_000_000;
        await GroupingAssertions.CheckAsync(
            "SELECT name, value, input_type, scope, default_value FROM reactivedb_settings() ORDER BY name",
            [
                ["bignum_max_digits", DefaultDigits, integer, Scope, DefaultDigits],
                ["buffer_max_rows", int.MaxValue, integer, Scope, int.MaxValue],
                ["recursive_max_bytes", bytes, integer, Scope, bytes],
                ["recursive_max_iterations", iterations, integer, Scope, iterations],
                ["recursive_max_rows", rows, integer, Scope, rows],
                ["schema", "main", "VARCHAR", Scope, "main"],
                ["search_path", "main", "VARCHAR", Scope, "main"],
            ]);
        await GroupingAssertions.CheckAsync(
            "SELECT current_setting('schema'), current_setting('SEARCH_PATH'), current_setting('BIGNUM_MAX_DIGITS'), current_setting(NULL)",
            [["main", "main", DefaultDigits, null]]);
    }

    /// <summary>Rejects missing and extra setting names.</summary>
    /// <param name="sql">Malformed call.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT current_setting()")]
    [Arguments("SELECT current_setting('schema', 'schema')")]
    public async Task Arity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Similar names must never resolve to a supported setting by prefix or length.</summary>
    /// <param name="name">Misspelled setting.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("bignum_max_digitx")]
    [Arguments("buffer_max_rowx")]
    [Arguments("recursive_max_bytex")]
    [Arguments("recursive_max_iterationx")]
    [Arguments("recursive_max_rowx")]
    [Arguments("schemx")]
    [Arguments("search_patx")]
    public async Task RejectsNearMatches(string name)
    {
        var sql = $"SELECT current_setting('{name}')";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, default).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Rejects nontext and unsupported setting names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidNames()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_setting(1)", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_setting('missing')", CancellationToken.None).ToArrayAsync())
            .Throws<KeyNotFoundException>();
    }
}
