// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies deterministic capability diagnostics for interchange, connector and lakehouse syntax outside this build.</summary>
public sealed class InterchangeRejectionTests
{
    /// <summary>Transfer and attachment statements fail with a capability diagnostic and publish nothing.</summary>
    /// <param name="sql">The statement.</param>
    /// <param name="kind">The reported statement kind.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY t TO 'secret/x.csv'", "COPY")]
    [Arguments("copy (SELECT 1 AS id) TO 'x.parquet' (FORMAT PARQUET)", "COPY")]
    [Arguments("COPY t FROM 'x.csv' (HEADER)", "COPY")]
    [Arguments("EXPORT DATABASE 'secret/dir'", "EXPORT DATABASE")]
    [Arguments("  import\n  database 'dir';", "IMPORT DATABASE")]
    [Arguments("ATTACH 'postgres:dbname=secret' AS pg (TYPE postgres)", "ATTACH")]
    [Arguments("DETACH pg", "DETACH")]
    public async Task RejectsTransferStatements(string sql, string kind)
    {
        var database = new Database();
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None));
        await Assert.That(error!.Message).StartsWith($"InterchangeUnsupported: {kind} is not available");
        await Assert.That(error.Message).DoesNotContain("secret");
        await Assert.ThrowsAsync<NotSupportedException>(async () => await database.ExecuteReturningAsync(sql, CancellationToken.None));
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        await Assert.That(async () => await database.ExecuteSqlAsync("COPYRIGHT t", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>File readers are reachable only through caller-supplied stream adapters, never through SQL paths or URLs.</summary>
    /// <param name="function">The table function name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    [Arguments("read_json")]
    [Arguments("read_json_auto")]
    [Arguments("read_ndjson")]
    [Arguments("read_json_objects")]
    [Arguments("read_ndjson_objects")]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    [Arguments("read_parquet")]
    [Arguments("parquet_metadata")]
    [Arguments("parquet_schema")]
    [Arguments("parquet_file_metadata")]
    [Arguments("parquet_kv_metadata")]
    public async Task RejectsPathTableFunctions(string function)
    {
        var sql = $"SELECT * FROM {function.ToUpperInvariant()}('https://host/secret/file')";
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
        await Assert.That(error!.Message).StartsWith($"InterchangeUnsupported: {function} does not open paths or URLs");
        await Assert.That(error.Message).DoesNotContain("secret");
    }

    /// <summary>Format, lakehouse and connector sources report the missing build capability.</summary>
    /// <param name="function">The table function name.</param>
    /// <param name="capability">The required capability.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_avro", "avro")]
    [Arguments("read_orc", "orc")]
    [Arguments("read_xlsx", "excel")]
    [Arguments("iceberg_scan", "iceberg")]
    [Arguments("delta_scan", "delta")]
    [Arguments("postgres_scan", "postgres")]
    [Arguments("mysql_scan", "mysql")]
    [Arguments("sqlite_scan", "sqlite")]
    public async Task RejectsUnbundledSources(string function, string capability)
    {
        var sql = $"SELECT * FROM {function}('table.data')";
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
        await Assert.That(error!.Message).IsEqualTo($"ExtensionNotBundled: {function} requires the '{capability}' capability, which is not part of this build.");
    }

    /// <summary>Unbundled and dynamic extension requests fail before any catalog mutation.</summary>
    /// <param name="name">The extension identifier.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("httpfs")]
    [Arguments("iceberg")]
    [Arguments("delta")]
    [Arguments("postgres")]
    [Arguments("missing_extension")]
    public async Task RejectsUnbundledExtensions(string name)
    {
        var database = new Database();
        foreach (var verb in new[] { "INSTALL", "LOAD", "INSTALL AND LOAD" })
        {
            var error = await Assert.ThrowsAsync<ArgumentException>(async () => await database.ExecuteSqlAsync($"{verb} {name}", CancellationToken.None));
            await Assert.That(error!.Message).StartsWith($"ExtensionNotBundled: the build does not contain a registered extension named '{name}'");
        }

        await Assert.That(database.Current.Extensions!.Dispatcher.Installed).IsEmpty();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Executable extension paths and URLs are rejected as dynamic code.</summary>
    /// <param name="sql">The extension command.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("LOAD 'remote/plugin.dll'")]
    [Arguments("INSTALL 'https://host/plugin.dll'")]
    [Arguments("LOAD plugin.dll")]
    public async Task RejectsDynamicExtensions(string sql)
    {
        var database = new Database();
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None));
        await Assert.That(error!.Message).StartsWith("DynamicExtensionUnsupported:");
        await Assert.That(database.Current.Extensions!.Dispatcher.Installed).IsEmpty();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }
}
