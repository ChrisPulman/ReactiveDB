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
        const string varchar = "VARCHAR";
        const string boolean = "BOOLEAN";
        const int logCapacity = 256;
        const int bytes = 268_435_456;
        const int iterations = 1_000_000;
        const int rows = 10_000_000;
        await GroupingAssertions.CheckAsync(
            "SELECT name, value, input_type, scope, default_value FROM reactivedb_settings() ORDER BY name",
            [
                ["TimeZone", "UTC", varchar, Scope, "UTC"],
                ["aggregate_workers", 1, integer, Scope, 1],
                ["arithmetic_profile", "legacy", varchar, Scope, "legacy"],
                ["bignum_max_digits", DefaultDigits, integer, Scope, DefaultDigits],
                ["buffer_max_rows", int.MaxValue, integer, Scope, int.MaxValue],
                ["enable_logging", false, boolean, Scope, false],
                ["ieee_floating_point_ops", true, boolean, Scope, true],
                ["integer_division", false, boolean, Scope, false],
                ["logging_capacity", logCapacity, integer, Scope, logCapacity],
                ["logging_component", "all", varchar, Scope, "all"],
                ["logging_flush", false, boolean, Scope, false],
                ["logging_level", "info", varchar, Scope, "info"],
                ["logging_storage", "memory", varchar, Scope, "memory"],
                ["query_memory_bytes", long.MaxValue, "BIGINT", Scope, long.MaxValue],
                ["query_spill_bytes", 1L << 30, "BIGINT", Scope, 1L << 30],
                ["query_spill_directory", Path.GetTempPath(), varchar, Scope, Path.GetTempPath()],
                ["recursive_max_bytes", bytes, integer, Scope, bytes],
                ["recursive_max_iterations", iterations, integer, Scope, iterations],
                ["recursive_max_rows", rows, integer, Scope, rows],
                ["schema", "main", varchar, Scope, "main"],
                ["search_path", "main", varchar, Scope, "main"],
            ]);
        await GroupingAssertions.CheckAsync(
            "SELECT current_setting('schema'), current_setting('SEARCH_PATH'), current_setting('BIGNUM_MAX_DIGITS'), current_setting(NULL)",
            [["main", "main", DefaultDigits, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT current_setting('recursive_max_bytes'), current_setting('recursive_max_iterations')",
            [[bytes, iterations]]);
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
    [Arguments("arithmetic_profilx")]
    [Arguments("ieee_floating_point_opx")]
    [Arguments("integer_divisiox")]
    [Arguments("bignum_max_digitx")]
    [Arguments("buffer_max_rowx")]
    [Arguments("query_memory_bytex")]
    [Arguments("query_spill_bytex")]
    [Arguments("query_spill_directorx")]
    [Arguments("xignum_max_digits")]
    [Arguments("xuery_memory_bytes")]
    [Arguments("recursive_max_bytex")]
    [Arguments("recursive_max_iterationx")]
    [Arguments("recursive_max_rowx")]
    [Arguments("schemx")]
    [Arguments("search_patx")]
    [Arguments("enable_logginx")]
    [Arguments("logging_leveX")]
    [Arguments("logging_storagx")]
    [Arguments("logging_capacitx")]
    [Arguments("logging_componenx")]
    [Arguments("logging_flusx")]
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
