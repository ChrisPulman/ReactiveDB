// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks host-controlled encryption profiles for Parquet SQL input and output.</summary>
public sealed class ParquetEncryptionExtensionsTests
{
    /// <summary>Number of records in the encrypted round trip.</summary>
    private const int ExpectedRows = 2;

    /// <summary>Registered capabilities support COPY in both directions and lazy file queries.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RegisteredProfileRoundTripsCopyAndFileQuery()
    {
        using var root = new TransferRoot();
        var key = new byte[16];
        var read = new ParquetEncryptionReadOptions { KeyResolver = _ => key };
        var write = new ParquetEncryptionWriteOptions { KeyResolver = _ => key };
        root.Database.RegisterParquetEncryption("host", read, write);
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, name VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, 'secret'), (2, NULL)");
        await Assert.That(await root.ExecuteAsync("COPY src TO 'encrypted.parquet' (ENCRYPTION_CONFIG 'host')")).IsEqualTo((long)ExpectedRows);
        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, name VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY dst FROM 'encrypted.parquet' (ENCRYPTION_CONFIG 'host')")).IsEqualTo((long)ExpectedRows);
        var rows = await root.Database.QueryFilesSqlAsync("SELECT * FROM read_parquet('encrypted.parquet', encryption_config := 'host') ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["name"]).IsEqualTo("secret");
        await Assert.That(rows[1]["name"]).IsNull();

        await Assert.That(async () => await root.ExecuteAsync("COPY dst FROM 'encrypted.parquet' (ENCRYPTION_CONFIG 'missing')")).Throws<UnauthorizedAccessException>();
        root.Database.RegisterParquetEncryption("wrong", new() { KeyResolver = static _ => new byte[32] }, null);
        var error = await Assert.That(async () => await root.ExecuteAsync("COPY dst FROM 'encrypted.parquet' (ENCRYPTION_CONFIG 'wrong')"))
            .Throws<System.Security.Cryptography.CryptographicException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Category).IsEqualTo(SqlDiagnosticCategory.Execution);
        await Assert.That(diagnostic.Code).IsEqualTo("SQL_EXECUTION");
        await Assert.That(diagnostic.Message).IsEqualTo("Statement execution failed.");
        await Assert.That(diagnostic.Hint).IsNull();
        await Assert.That((await root.Database.Current.QuerySql("SELECT * FROM dst", CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(ExpectedRows);
    }

    /// <summary>Capabilities are directional and scoped to the registering handle.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ProfilesRequireHostRegistrationAndCorrectDirection()
    {
        using var root = new TransferRoot();
        root.Database.RegisterParquetEncryption("read", new() { KeyResolver = static _ => new byte[16] }, null);
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER)");
        await Assert.That(async () => await root.ExecuteAsync("COPY src TO 'out.parquet' (ENCRYPTION_CONFIG 'read')")).Throws<UnauthorizedAccessException>();
        await Assert.That(File.Exists(root.Combine("out.parquet"))).IsFalse();
        await Assert.That(async () => await root.ExecuteAsync("COPY src TO 'out.csv' (ENCRYPTION_CONFIG 'read')")).Throws<FormatException>();
        await Assert.That(() => root.Database.RegisterParquetEncryption("empty", null, null)).Throws<ArgumentException>();
        await Assert.That(() => root.Database.RegisterParquetEncryption(" ", new() { KeyResolver = static _ => new byte[16] }, null)).Throws<ArgumentException>();
        var other = root.Create();
        const string missing = "SELECT * FROM read_parquet('absent.parquet', encryption_config := 'read')";
        await Assert.That(async () => await other.QueryFilesSqlAsync(missing, CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>SQL accepts only a profile name and rejects key structures and unrelated reader options.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInlineKeysAndNonParquetReaderProfiles()
    {
        using var root = new TransferRoot();
        root.Database.RegisterParquetEncryption("host", new() { KeyResolver = static _ => new byte[16] }, null);
        const string inlineKey = "SELECT * FROM read_parquet('absent.parquet', encryption_config := {'key': 'secret'})";
        const string csv = "SELECT * FROM read_csv('absent.csv', encryption_config := 'host')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(inlineKey, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(csv, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
