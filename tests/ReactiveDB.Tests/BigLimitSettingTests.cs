// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the SQL session limit for BIGNUM decimal digits.</summary>
public sealed class BigLimitSettingTests
{
    /// <summary>Configured digits.</summary>
    private const int ConfiguredDigits = 42;

    /// <summary>Default digits.</summary>
    private const int DefaultDigits = 100_000;

    /// <summary>The default is an integer and RESET restores it after a change.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DefaultAndReset()
    {
        var database = new Database();
        await CheckSettingAsync(database, DefaultDigits);
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 42", CancellationToken.None);
        await CheckSettingAsync(database, ConfiguredDigits);
        _ = await database.ExecuteSqlAsync("RESET bignum_max_digits", CancellationToken.None);
        await CheckSettingAsync(database, DefaultDigits);
    }

    /// <summary>Both assignment forms accept the inclusive limits and case-insensitive names.</summary>
    /// <param name="statement">Setting statement.</param>
    /// <param name="expected">Expected integer setting.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SET bignum_max_digits = 1", 1)]
    [Arguments("sEt BIGNum_Max_Digits To 100000", 100_000)]
    public async Task AssignmentBoundaries(string statement, int expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        await CheckSettingAsync(database, expected);
    }

    /// <summary>Invalid values fail without changing the prior effective value.</summary>
    /// <param name="value">Invalid SQL integer literal.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("100001")]
    [Arguments("999999999999999999999999999999999999999999999999999999999999")]
    public async Task InvalidAssignmentIsAtomic(string value)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits TO 42", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync($"SET bignum_max_digits = {value}", CancellationToken.None))
            .Throws<FormatException>();
        await CheckSettingAsync(database, ConfiguredDigits);
    }

    /// <summary>Checks the value and its integer type using mixed-case lookup.</summary>
    /// <param name="database">Session to inspect.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckSettingAsync(Database database, int expected)
    {
        var row = await database.Current.QuerySql("SELECT current_setting('BIGNum_Max_Digits') AS value", CancellationToken.None).SingleAsync();
        var value = await Assert.That(row["value"]).IsTypeOf<int>();
        await Assert.That(value).IsEqualTo(expected);
        var metadata = await database.Current.QuerySql(
            "SELECT value, default_value FROM reactivedb_settings() WHERE name = 'bignum_max_digits'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["value"]).IsEqualTo(expected);
        await Assert.That(metadata["default_value"]).IsEqualTo(DefaultDigits);
    }
}
