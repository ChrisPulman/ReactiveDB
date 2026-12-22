// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL session settings for recursive query limits.</summary>
public sealed class RecursiveLimitSettingsTests
{
    /// <summary>Next limit.</summary>
    private const int NextLimit = 123;

    /// <summary>First limit.</summary>
    private const int FirstLimit = 42;

    /// <summary>Both assignment forms change the setting and RESET restores its default.</summary>
    /// <param name="name">Canonical setting name.</param>
    /// <param name="mixedCaseName">Mixed-case setting name.</param>
    /// <param name="defaultValue">Expected default value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("recursive_max_iterations", "ReCuRsIvE_MaX_ItErAtIoNs", 1_000_000)]
    [Arguments("recursive_max_rows", "ReCuRsIvE_MaX_RoWs", 10_000_000)]
    [Arguments("recursive_max_bytes", "ReCuRsIvE_MaX_ByTeS", 268_435_456)]
    public async Task AssignmentAndReset(string name, string mixedCaseName, int defaultValue)
    {
        var database = new Database();
        await CheckSettingAsync(database, name, mixedCaseName, defaultValue, defaultValue);

        _ = await database.ExecuteSqlAsync($"SET {name} = 42", CancellationToken.None);
        await CheckSettingAsync(database, name, mixedCaseName, FirstLimit, defaultValue);

        _ = await database.ExecuteSqlAsync($"sEt {mixedCaseName} To 123", CancellationToken.None);
        await CheckSettingAsync(database, name, mixedCaseName, NextLimit, defaultValue);

        _ = await database.ExecuteSqlAsync($"rEsEt {mixedCaseName}", CancellationToken.None);
        await CheckSettingAsync(database, name, mixedCaseName, defaultValue, defaultValue);
    }

    /// <summary>Checks the effective setting and its metadata.</summary>
    /// <param name="database">Session to inspect.</param>
    /// <param name="name">Canonical setting name.</param>
    /// <param name="mixedCaseName">Mixed-case lookup name.</param>
    /// <param name="expected">Expected effective value.</param>
    /// <param name="defaultValue">Expected default value.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckSettingAsync(Database database, string name, string mixedCaseName, int expected, int defaultValue)
    {
        var row = await database.Current.QuerySql($"SELECT current_setting('{mixedCaseName}') AS value", CancellationToken.None).SingleAsync();
        var value = await Assert.That(row["value"]).IsTypeOf<int>();
        await Assert.That(value).IsEqualTo(expected);

        var metadata = await database.Current.QuerySql(
            $"SELECT value, default_value FROM reactivedb_settings() WHERE name = '{name}'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["value"]).IsEqualTo(expected);
        await Assert.That(metadata["default_value"]).IsEqualTo(defaultValue);
    }
}
