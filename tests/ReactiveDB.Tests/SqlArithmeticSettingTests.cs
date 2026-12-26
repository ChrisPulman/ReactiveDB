// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic setting validation, metadata and session isolation.</summary>
public sealed class SqlArithmeticSettingTests
{
    /// <summary>Changing or resetting one arithmetic setting preserves the others.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SettingsAreIndependent()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET ieee_floating_point_ops = FALSE", default);
        _ = await database.ExecuteSqlAsync("SET integer_division = TRUE", default);
        _ = await database.ExecuteSqlAsync("SET arithmetic_profile = 'v1'", default);
        _ = await database.ExecuteSqlAsync("RESET arithmetic_profile", default);
        await CheckAsync(database, "ieee_floating_point_ops", false, true);
        await CheckAsync(database, "integer_division", true, false);
        await CheckAsync(database, "arithmetic_profile", "legacy", "legacy");
    }

    /// <summary>Assignments and resets preserve independent settings and expose typed metadata.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="expression">Assigned expression.</param>
    /// <param name="expected">Expected effective value.</param>
    /// <param name="defaultValue">Default value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ieee_floating_point_ops", "FALSE", false, true)]
    [Arguments("ieee_floating_point_ops", "'TrUe'", true, true)]
    [Arguments("integer_division", "TRUE", true, false)]
    [Arguments("integer_division", "'FaLsE'", false, false)]
    [Arguments("arithmetic_profile", "'V1'", "v1", "legacy")]
    [Arguments("arithmetic_profile", "LeGaCy", "legacy", "legacy")]
    public async Task AssignmentAndReset(string name, string expression, object expected, object defaultValue)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"sEt SESSION {name.ToUpperInvariant()} TO {expression}", default);
        await CheckAsync(database, name, expected, defaultValue);
        await CheckAsync(new(), name, defaultValue, defaultValue);
        _ = await database.ExecuteSqlAsync($"rEsEt SESSION {name}", default);
        await CheckAsync(database, name, defaultValue, defaultValue);
    }

    /// <summary>Invalid values and global scope keep the previously published value.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="valid">Valid value.</param>
    /// <param name="invalid">Invalid value.</param>
    /// <param name="expected">Previously published value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ieee_floating_point_ops", "FALSE", "1", false)]
    [Arguments("ieee_floating_point_ops", "FALSE", "NULL", false)]
    [Arguments("integer_division", "TRUE", "'yes'", true)]
    [Arguments("integer_division", "TRUE", "NULL", true)]
    [Arguments("arithmetic_profile", "'v1'", "'v2'", "v1")]
    [Arguments("arithmetic_profile", "'v1'", "NULL", "v1")]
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

    /// <summary>Reads the scalar setting and metadata together.</summary>
    /// <param name="database">Session.</param>
    /// <param name="name">Setting name.</param>
    /// <param name="expected">Effective value.</param>
    /// <param name="defaultValue">Default value.</param>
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
