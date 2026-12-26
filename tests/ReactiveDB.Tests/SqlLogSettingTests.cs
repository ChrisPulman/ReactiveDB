// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the diagnostic log settings exposed to SQL sessions.</summary>
public sealed class SqlLogSettingTests
{
    /// <summary>Accepts supported settings, exposes their metadata and restores their defaults.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="expression">SQL value.</param>
    /// <param name="expected">Expected effective value.</param>
    /// <param name="defaultValue">Expected default.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("enable_logging", "TRUE", true, false)]
    [Arguments("enable_logging", "'FaLsE'", false, false)]
    [Arguments("logging_capacity", "1", 1, 256)]
    [Arguments("logging_capacity", "65536", 65_536, 256)]
    [Arguments("logging_capacity", "2 * 3", 6, 256)]
    [Arguments("logging_level", "'DEBUG'", "debug", "info")]
    [Arguments("logging_level", "info", "info", "info")]
    [Arguments("logging_level", "error", "error", "info")]
    [Arguments("logging_storage", "memory", "memory", "memory")]
    [Arguments("logging_storage", "'STDERR'", "stderr", "memory")]
    [Arguments("logging_storage", "file", "file", "memory")]
    [Arguments("logging_component", "all", "all", "all")]
    [Arguments("logging_component", "'QUERY'", "query", "all")]
    [Arguments("logging_component", "transaction", "transaction", "all")]
    [Arguments("logging_component", "storage", "storage", "all")]
    [Arguments("logging_flush", "TRUE", true, false)]
    [Arguments("logging_flush", "'FaLsE'", false, false)]
    public async Task AssignmentAndReset(string name, string expression, object expected, object defaultValue)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"sEt SESSION {name.ToUpperInvariant()} TO {expression}", default);
        await CheckAsync(database, name, expected, defaultValue);
        await CheckAsync(new(), name, defaultValue, defaultValue);
        _ = await database.ExecuteSqlAsync($"rEsEt SESSION {name}", default);
        await CheckAsync(database, name, defaultValue, defaultValue);
    }

    /// <summary>Invalid assignments and unsupported scope preserve the previous value.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="valid">Valid SQL value.</param>
    /// <param name="invalid">Invalid SQL value.</param>
    /// <param name="expected">Previously published value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("enable_logging", "TRUE", "1", true)]
    [Arguments("enable_logging", "TRUE", "NULL", true)]
    [Arguments("logging_capacity", "12", "0", 12)]
    [Arguments("logging_capacity", "12", "65537", 12)]
    [Arguments("logging_capacity", "12", "-1", 12)]
    [Arguments("logging_capacity", "12", "2147483648", 12)]
    [Arguments("logging_capacity", "12", "'12'", 12)]
    [Arguments("logging_capacity", "12", "NULL", 12)]
    [Arguments("logging_level", "debug", "verbose", "debug")]
    [Arguments("logging_level", "debug", "NULL", "debug")]
    [Arguments("logging_storage", "stderr", "unknown", "stderr")]
    [Arguments("logging_storage", "stderr", "NULL", "stderr")]
    [Arguments("logging_component", "query", "unknown", "query")]
    [Arguments("logging_component", "query", "NULL", "query")]
    [Arguments("logging_flush", "TRUE", "'yes'", true)]
    [Arguments("logging_flush", "TRUE", "NULL", true)]
    public async Task InvalidValueIsAtomic(string name, string valid, string invalid, object expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET {name} = {valid}", default);
        await Assert.That(async () => await database.ExecuteSqlAsync($"SET {name} = {invalid}", default)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync($"SET GLOBAL {name} = {valid}", default)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync($"RESET GLOBAL {name}", default)).Throws<FormatException>();
        var row = await database.Current.QuerySql($"SELECT current_setting('{name}') AS v", default).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected);
    }

    /// <summary>Changing one setting preserves the other log settings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SettingsAreIndependent()
    {
        const int capacity = 32;
        const int defaultCapacity = 256;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET logging_capacity = 32", default);
        _ = await database.ExecuteSqlAsync("SET logging_level = debug", default);
        _ = await database.ExecuteSqlAsync("SET logging_component = query", default);
        _ = await database.ExecuteSqlAsync("RESET logging_level", default);
        await CheckAsync(database, "logging_capacity", capacity, defaultCapacity);
        await CheckAsync(database, "logging_level", "info", "info");
        await CheckAsync(database, "logging_component", "query", "all");
    }

    /// <summary>Reads the scalar setting and its catalog row together.</summary>
    /// <param name="database">Session.</param>
    /// <param name="name">Setting name.</param>
    /// <param name="expected">Expected effective value.</param>
    /// <param name="defaultValue">Expected default.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(Database database, string name, object expected, object defaultValue)
    {
        var row = await database.Current.QuerySql(
            $"SELECT current_setting('{name.ToUpperInvariant()}') AS actual, value, default_value FROM reactivedb_settings() WHERE name = '{name}'",
            default).SingleAsync();
        await Assert.That(row["actual"]).IsEqualTo(expected);
        await Assert.That(row["value"]).IsEqualTo(expected);
        await Assert.That(row["default_value"]).IsEqualTo(defaultValue);
    }
}
