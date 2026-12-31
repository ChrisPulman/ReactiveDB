// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Exercises HTTP policy, version pinning and staged publication through SQL.</summary>
public sealed class SqlHttpIntegrationTests
{
    /// <summary>Protected data object.</summary>
    private const string Data = "https://example.invalid/data.csv?token=data-secret";

    /// <summary>Protected publication marker.</summary>
    private const string Marker = "https://example.invalid/commit?token=marker-secret";

    /// <summary>Publishes one plain CSV row to the protected object.</summary>
    private const string Publish = $"COPY (SELECT 7 AS id) TO '{Data}'";

    /// <summary>Marker that would indicate an exposed credential.</summary>
    private const string Secret = "secret";

    /// <summary>Object budget large enough for the fixture.</summary>
    private const long Limit = 1024;

    /// <summary>Test CSV row value.</summary>
    private const long ItemId = 7;

    /// <summary>Probe and range request count.</summary>
    private const int Two = 2;

    /// <summary>File-return results do not expose signed remote locations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReturnsRedactedRemoteFile()
    {
        using var root = new TransferRoot();
        using var access = new HttpSqlFileAccess(
            static (_, _) => true,
            Limit,
            static _ => new Uri(Marker),
            static async (request, token) =>
            {
                await request.Content!.CopyToAsync(Stream.Null, token);
                return new(HttpStatusCode.Created) { Headers = { ETag = new("\"v1\"") } };
            });
        root.Database.RemoteFiles = access;
        var rows = await root.Database.ExecuteReturningAsync($"COPY (SELECT 7 AS id) TO '{Data}' (RETURN_FILES true)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["filename"]).IsEqualTo("remote");
        await Assert.That(rows[0]["count"]).IsEqualTo(1L);
    }

    /// <summary>Reads a protected object without exposing its location as file metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsRegisteredRemoteFile()
    {
        using var access = new HttpSqlFileAccess(
            static (method, uri) => method == HttpMethod.Get && uri.AbsoluteUri == Data,
            Limit,
            null,
            static (_, _) => Task.FromResult(HttpFixture.Full("id\n7\n"u8.ToArray())));
        var database = new Database { RemoteFiles = access };
        var rows = await database.QueryFilesSqlAsync($"SELECT id, filename FROM read_csv('{Data}', filename=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(rows[0]["id"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(ItemId);
        await Assert.That(rows[0]["filename"] as string).IsEqualTo("remote");
        await Assert.That(async () => await database.QueryFilesSqlAsync(
            $"SELECT * FROM read_csv('{Data}', hive_partitioning=true)",
            CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Denies an actual range request even after allowing the discovery probe.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RechecksHostPolicyBeforeRangeRead()
    {
        var authorizations = 0;
        var sends = 0;
        using var access = new HttpSqlFileAccess(
            (_, _) =>
            {
                authorizations++;
                return authorizations == 1;
            },
            Limit,
            null,
            (_, _) =>
            {
                sends++;
                return Task.FromResult(HttpFixture.Partial(0, Two, "a"u8.ToArray()));
            });
        var database = new Database { RemoteFiles = access };
        await Assert.That(async () => await database.QueryFilesSqlAsync(
            $"SELECT content FROM read_text('{Data}')",
            CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(authorizations).IsEqualTo(Two);
        await Assert.That(sends).IsEqualTo(1);
    }

    /// <summary>Rejects redirect destinations and protects credentials in error diagnostics.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsRedirectWithoutDisclosingEitherUrl()
    {
        var sends = 0;
        using var access = new HttpSqlFileAccess(
            static (_, _) => true,
            Limit,
            null,
            (_, _) =>
            {
                sends++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new(Marker) } });
            });
        var database = new Database { RemoteFiles = access };
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None);
        var assertion = await Assert.That(async () => await database.ExecuteSqlAsync(
            $"COPY t FROM '{Data}'",
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(assertion!.ToString().Contains(Secret, StringComparison.Ordinal)).IsFalse();
        await Assert.That(assertion.InnerException).IsNull();
        await Assert.That(sends).IsEqualTo(1);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT * FROM t")).IsEmpty();
    }

    /// <summary>Publishes CSV and reads its committed version into a durable SQL table.</summary>
    /// <param name="quoted">Whether the table and column use quoted SQL identifiers.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CopiesThroughManifestAndRecoversRows(bool quoted)
    {
        using var root = new TransferRoot();
        var requests = new List<string>();
        byte[] data = [];
        byte[] marker = [];
        using var access = new HttpSqlFileAccess(
            static (_, uri) => uri.AbsoluteUri is Data or Marker,
            Limit,
            static _ => new Uri(Marker),
            async (request, token) =>
            {
                var isData = request.RequestUri!.AbsoluteUri == Data;
                requests.Add($"{request.Method} {(isData ? "data" : "marker")}");
                if (request.Method != HttpMethod.Put)
                {
                    var response = HttpFixture.Full(isData ? data : marker);
                    response.Headers.ETag = new("\"v1\"");
                    return response;
                }

                await using var body = new MemoryStream();
                await request.Content!.CopyToAsync(body, token);
                if (isData)
                {
                    data = body.ToArray();
                }
                else
                {
                    marker = body.ToArray();
                }

                return new(HttpStatusCode.Created) { Headers = { ETag = new("\"v1\"") } };
            });
        root.Database.RemoteFiles = access;
        var table = quoted ? "\"Order.Items\"" : "t";
        var column = quoted ? "\"Item ID\"" : "id";
        var label = quoted ? "Item ID" : "id";
        var projection = $"(SELECT 7 AS {column})";
        if (quoted)
        {
            await RejectsQuotedPartitionsAsync(root, projection, column);
            await Assert.That(requests).IsEmpty();
        }

        await Assert.That(await root.ExecuteAsync($"COPY {projection} TO '{Data}' (HEADER true, NULL 'missing')")).IsEqualTo(1L);
        await Assert.That(System.Text.Encoding.UTF8.GetString(data).Split('\n')[0].TrimEnd('\r')).IsEqualTo(label);
        await Assert.That(Directory.GetFiles(root.Path)).IsEmpty();
        await VerifyRecoveryAsync(root, access, table, column, label);
        await Assert.That(string.Join(", ", requests)).IsEqualTo("PUT data, PUT marker, GET marker, GET data");
    }

    /// <summary>Rejects unapproved markers and preserves caller cancellation before the commit request.</summary>
    /// <param name="cancel">Whether to cancel after accepting data.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DoesNotSendManifestAfterRejectionOrCancellation(bool cancel)
    {
        using var root = new TransferRoot();
        using var cancellation = new CancellationTokenSource();
        var sends = 0;
        using var access = new HttpSqlFileAccess(
            (_, uri) => cancel || uri.AbsoluteUri == Data,
            Limit,
            static _ => new Uri(Marker),
            async (request, token) =>
            {
                sends++;
                await using var body = new MemoryStream();
                await request.Content!.CopyToAsync(body, token);
                await cancellation.CancelAsync();
                return new(HttpStatusCode.Created) { Headers = { ETag = new("\"v1\"") } };
            });
        root.Database.RemoteFiles = access;
        if (cancel)
        {
            await Assert.That(async () => await root.Database.ExecuteSqlAsync(Publish, cancellation.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(async () => await root.Database.ExecuteSqlAsync(Publish, cancellation.Token)).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(sends).IsEqualTo(cancel ? 1 : 0);
        await Assert.That(Directory.GetFiles(root.Path)).IsEmpty();
    }

    /// <summary>Enforces the scope of a remote-only grant before attempting any request.</summary>
    /// <param name="sql">Transfer statement outside the grant.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY t FROM 'local.csv'")]
    [Arguments($"COPY t FROM ['{Data}', 'local.csv']")]
    public async Task RejectsLocalAndMixedInputsFromRemoteOnlyGrant(string sql)
    {
        var sends = 0;
        using var access = new HttpSqlFileAccess(static (_, _) => true, Limit, null, (_, _) =>
        {
            sends++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var database = new Database { RemoteFiles = access };
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(async () => await database.ExecuteSqlAsync(Publish, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(sends).IsEqualTo(0);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT * FROM t")).IsEmpty();
    }

    /// <summary>Rejects oversized output before publishing the data or its manifest.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsOversizedOutputBeforePublication()
    {
        using var root = new TransferRoot();
        var sends = 0;
        using var access = new HttpSqlFileAccess(static (_, _) => true, 1, static _ => new Uri(Marker), (_, _) =>
        {
            sends++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        });
        root.Database.RemoteFiles = access;
        const string sql = $"COPY (SELECT 7 AS \"Item ID\") TO '{Data}'";
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<InvalidDataException>();
        await using var source = new MemoryStream("id\n7\n"u8.ToArray());
        await Assert.That(async () => await access.PublishAsync(Data, source, source.Length, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(sends).IsEqualTo(0);
        await Assert.That(Directory.GetFiles(root.Path)).IsEmpty();
    }

    /// <summary>A host grant without a manifest resolver can read but cannot publish.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DirectReadGrantCannotPublish()
    {
        using var root = new TransferRoot();
        using var access = new HttpSqlFileAccess(static (_, _) => throw new InvalidOperationException("Unexpected request."), Limit);
        root.Database.RemoteFiles = access;
        var denied = await Assert.That(async () => await root.ExecuteAsync(Publish)).Throws<UnauthorizedAccessException>();
        await Assert.That(denied!.Message).Contains("requires a host-configured manifest");
        await Assert.That(Directory.GetFiles(root.Path)).IsEmpty();
    }

    /// <summary>Confirms that callbacks and invalid addresses cannot leak their input.</summary>
    /// <param name="failure">Operation that fails before a request is sent.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("address")]
    [Arguments("policy")]
    [Arguments("manifest")]
    public async Task RedactsRemoteConfigurationFailures(string failure)
    {
        using var access = new HttpSqlFileAccess(
            (_, _) => failure == "policy" ? throw new InvalidOperationException(Data) : true,
            Limit,
            _ => failure == "manifest" ? throw new InvalidOperationException(Marker) : new Uri(Marker));
        if (failure == "address")
        {
            var invalid = await Assert.That(async () => await access.OpenAsync("not an address with a secret", CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(invalid!.ToString()).DoesNotContain(Secret);
            return;
        }

        var denied = await Assert.That(async () => await access.OpenAsync(Data, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(denied!.ToString()).DoesNotContain(Secret);
        await Assert.That(denied.InnerException).IsNull();
    }

    /// <summary>Checks that remotely imported rows survive journal replay and checkpoint reopen.</summary>
    /// <param name="root">Directory for the durable database.</param>
    /// <param name="access">Remote access grant.</param>
    /// <param name="table">SQL table name.</param>
    /// <param name="column">SQL column name.</param>
    /// <param name="label">Written column name.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyRecoveryAsync(TransferRoot root, HttpSqlFileAccess access, string table, string column, string label)
    {
        var path = root.Combine("copy.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            database.RemoteFiles = access;
            _ = await database.ExecuteSqlAsync($"CREATE TABLE {table} ({column} INTEGER)", CancellationToken.None);
            await Assert.That(await database.ExecuteSqlAsync($"COPY {table} ({column}) FROM '{Data}' (HEADER true, NULL 'missing')", CancellationToken.None)).IsEqualTo(1L);
        }

        var query = $"SELECT {column} FROM {table}";
        string[] expected = [$"{label}=Int32:7;"];
        await using (var journal = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(await TransferRoot.RowsAsync(journal.Current, query)).IsEquivalentTo(expected);
            await journal.CheckpointAsync(CancellationToken.None);
        }

        await using var checkpoint = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await TransferRoot.RowsAsync(checkpoint.Current, query)).IsEquivalentTo(expected);
    }

    /// <summary>Checks quoted identifiers are validated before remote partitioning is rejected.</summary>
    /// <param name="root">Database with a local staging grant.</param>
    /// <param name="projection">Source query.</param>
    /// <param name="column">Quoted column name.</param>
    /// <returns>Verification completion.</returns>
    private static async Task RejectsQuotedPartitionsAsync(TransferRoot root, string projection, string column)
    {
        var duplicate = await Assert.That(async () => await root.ExecuteAsync(
            $"COPY {projection} TO '{Data}' (PARTITION_BY ({column}, \"item id\"))")).Throws<FormatException>();
        await Assert.That(duplicate!.Message).Contains("Partition column 'item id' is repeated.");
        var partitioned = await Assert.That(async () => await root.ExecuteAsync(
            $"COPY {projection} TO '{Data}' (PARTITION_BY ({column}))")).Throws<NotSupportedException>();
        await Assert.That(partitioned!.Message).Contains("PARTITION_BY require local output.");
    }
}
