// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises stream capabilities and pre-delivery revocation without SQL roles.</summary>
public sealed class RestrictedSqlSessionTests
{
    /// <summary>Declared input type.</summary>
    private const string BigInt = "BIGINT";

    /// <summary>Input used by delivery checks.</summary>
    private const string Input = "input";

    /// <summary>Catalog grant query.</summary>
    private const string CatalogQuery = "SELECT * FROM t";

    /// <summary>Empty registered relation.</summary>
    private const string Empty = "empty";

    /// <summary>Second producer value.</summary>
    private const long SecondValue = 2;

    /// <summary>Maximum remote object size.</summary>
    private const long RemoteLimit = 1024;

    /// <summary>One supplied stream succeeds while aliases, indirect views and external locators remain denied.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SuppliedCsvIsTheOnlyGrantedInput()
    {
        const string remote = "https://example.invalid/source.csv";
        var sends = 0;
        using var access = RedirectAccess(() => sends++);
        var database = new Database { RemoteFiles = access, FileTransferRoot = Directory.GetCurrentDirectory() };
        _ = await database.ExecuteSqlAsync("CREATE TABLE hidden AS SELECT 9 AS id", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW indirect AS SELECT * FROM hidden", CancellationToken.None);
        var allowedOpens = 0;
        var forbiddenOpens = 0;
        var pathOpens = 0;
        var fileOptions = PathOptions(() => pathOpens++);
        var session = new RestrictedSqlSession(database.Current);
        session.RegisterSource("supplied", Csv(() => allowedOpens++));
        session.RegisterSource("ungranted", Csv(() => forbiddenOpens++));
        session.RegisterSource("redirected", new(["id"], [BigInt], RemoteRows()));
        session.RegisterSource("path", new(["id"], [BigInt], PathRows()));
        session.Grant("supplied");
        session.Grant("indirect");
        var row = await session.QuerySql("SELECT id FROM supplied AS allowed_alias", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1L);
        await Assert.That(allowedOpens).IsEqualTo(1);
        await Assert.That(() => session.QuerySql("SELECT * FROM ungranted AS supplied", CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => session.QuerySql("SELECT * FROM indirect", CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => session.QuerySql("SELECT * FROM redirected", CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => session.QuerySql("SELECT * FROM path", CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await session.QuerySql("SELECT * FROM read_csv('private.csv')", CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(async () => await session.QuerySql($"SELECT * FROM read_csv('{remote}')", CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(forbiddenOpens).IsEqualTo(0);
        await Assert.That(pathOpens).IsEqualTo(0);
        await Assert.That(sends).IsEqualTo(0);
        await Assert.That(allowedOpens).IsEqualTo(1);

        async IAsyncEnumerable<object?[]> RemoteRows()
        {
            await foreach (var remoteRow in database.QueryFilesSqlAsync($"SELECT id FROM read_csv('{remote}')", CancellationToken.None))
            {
                yield return [remoteRow["id"]];
            }
        }

        async IAsyncEnumerable<object?[]> PathRows()
        {
            await foreach (var pathRow in database.QueryFilesSqlAsync("SELECT id FROM read_avro('private.avro')", fileOptions, CancellationToken.None))
            {
                yield return [pathRow["id"]];
            }
        }
    }

    /// <summary>Revoking the last union input prevents binding before any earlier input opens.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RevokedLastQueryTableInputAndDisplayTokenization()
    {
        const string query = "SELECT * FROM query_table(['first','last'])";
        var opens = 0;
        var session = new RestrictedSqlSession(new Database().Current);
        session.RegisterSource("first", Csv(() => opens++));
        session.RegisterSource("last", Csv(() => opens++));
        session.Grant("first");
        session.Grant("last");
        var previouslyBound = session.QuerySql(query, CancellationToken.None);
        session.Revoke("last");
        await Assert.That(() => session.QuerySql(query, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await previouslyBound.ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(opens).IsEqualTo(0);
        var tokens = await session.QuerySql($"SELECT word FROM sql_tokenize('{query.Replace("'", "''", StringComparison.Ordinal)}') ORDER BY start", CancellationToken.None).ToArrayAsync();
        await Assert.That(tokens[0]["word"]).IsEqualTo("SELECT");
        await Assert.That(Array.Exists(tokens, static token => Equals(token["word"], "'last'"))).IsTrue();
        await Assert.That(opens).IsEqualTo(0);
        session.Grant("last");
        var rows = await session.QuerySql(query, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(opens).IsEqualTo(count);
    }

    /// <summary>Checks delivery both between rows and across an awaited producer.</summary>
    /// <param name="duringRead">Whether revocation occurs while the producer is suspended.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RevocationWithholdsRows(bool duringRead)
    {
        var session = new RestrictedSqlSession(new Database().Current);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.RegisterSource(Input, new(["id"], [BigInt], Rows()));
        session.Grant(Input);
        await using var cursor = session.QuerySql("SELECT * FROM input", CancellationToken.None).GetAsyncEnumerator();
        if (duringRead)
        {
            var read = cursor.MoveNextAsync().AsTask();
            await started.Task;
            session.Revoke(Input);
            resume.SetResult();
            await Assert.That(async () => await read).Throws<UnauthorizedAccessException>();
        }
        else
        {
            resume.SetResult();
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            session.Revoke(Input);
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<UnauthorizedAccessException>();
        }

        async IAsyncEnumerable<object?[]> Rows()
        {
            started.SetResult();
            await resume.Task;
            yield return [1L];
            yield return [SecondValue];
        }
    }

    /// <summary>Independent caller and consumer lifetimes release a partially consumed stream.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposalWithIndependentCancellation()
    {
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var session = new RestrictedSqlSession(new Database().Current);
        var opens = 0;
        session.RegisterSource(Input, Csv(() => opens++));
        session.Grant(Input);
        var query = session.QuerySql("SELECT * FROM input", producer.Token);
        await using (var cursor = query.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["id"]).IsEqualTo(1L);
        }

        await Assert.That(opens).IsEqualTo(1);
        await Assert.That(await query.CountAsync(consumer.Token)).IsEqualTo(1);
    }

    /// <summary>Validates host arguments and keeps absent revocation and repeated grants harmless.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task HostValidationAndCatalogGrants()
    {
        await Assert.That(static () => new RestrictedSqlSession(null!)).Throws<ArgumentNullException>();
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t AS SELECT 7 AS id", CancellationToken.None);
        var session = new RestrictedSqlSession(database.Current);
        await Assert.That(() => session.QuerySql(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => session.RegisterSource(" ", null!)).Throws<ArgumentException>();
        await Assert.That(() => session.RegisterSource("t", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => session.Grant(" ")).Throws<ArgumentException>();
        await Assert.That(() => session.Revoke(" ")).Throws<ArgumentException>();
        await Assert.That(() => session.Grant("missing")).Throws<KeyNotFoundException>();
        foreach (var source in new SqlFileTable[]
        {
            new(null!, [], AsyncEnumerable.Empty<object?[]>()),
            new([], null!, AsyncEnumerable.Empty<object?[]>()),
            new([], [], null!),
            new([], [], AsyncEnumerable.Empty<object?[]>()),
            new(["id"], [], AsyncEnumerable.Empty<object?[]>()),
            new([" "], [null], AsyncEnumerable.Empty<object?[]>()),
            new(["id", "ID"], [null, null], AsyncEnumerable.Empty<object?[]>()),
        })
        {
            await Assert.That(() => session.RegisterSource("bad", source)).Throws<ArgumentException>();
        }

        session.Grant("t");
        session.Grant("t");
        session.Revoke("absent");
        var row = await session.QuerySql(CatalogQuery, CancellationToken.None).SingleAsync();
        const int expected = 7;
        await Assert.That(row["id"]).IsEqualTo(expected);
        var beforeReplacement = session.QuerySql(CatalogQuery, CancellationToken.None);
        session.RegisterSource("t", Csv(static () => { }));
        await Assert.That(() => session.QuerySql(CatalogQuery, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await beforeReplacement.ToArrayAsync()).Throws<UnauthorizedAccessException>();
        session.Grant("t");
        await Assert.That((await session.QuerySql(CatalogQuery, CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1L);
        session.RegisterSource(Empty, new(["id"], [null], AsyncEnumerable.Empty<object?[]>()));
        await Assert.That(() => session.RegisterSource(Empty, Csv(static () => { }))).Throws<ArgumentException>();
        session.Grant(Empty);
        await Assert.That(await session.QuerySql("SELECT * FROM empty", CancellationToken.None).CountAsync()).IsEqualTo(0);
        using var cancellation = new CancellationTokenSource();
        var canceled = session.QuerySql(CatalogQuery, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await canceled.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Declares a CSV relation without opening its reader.</summary>
    /// <param name="opened">Open observer.</param>
    /// <returns>Lazy CSV source.</returns>
    private static SqlFileTable Csv(Action opened) => new(["id"], [BigInt], ReadCsv(opened));

    /// <summary>Creates a transport that would return a forbidden redirect if contacted.</summary>
    /// <param name="sent">Request observer.</param>
    /// <returns>Instrumented remote file grant.</returns>
    private static HttpSqlFileAccess RedirectAccess(Action sent) => new(
        static (_, _) => true,
        RemoteLimit,
        null,
        (_, _) =>
        {
            sent();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new("https://denied.invalid/private.csv") } });
        });

    /// <summary>Creates an actual managed file reader with an open observer.</summary>
    /// <param name="opened">Reader opening observer.</param>
    /// <returns>File-query options.</returns>
    private static FileQueryOptions PathOptions(Action opened)
    {
        SqlFileReader reader = (_, _) =>
        {
            opened();
            return ValueTask.FromResult(Csv(static () => { }));
        };
        return new(0) { Readers = new Dictionary<string, SqlFileReader> { ["read_avro"] = reader } };
    }

    /// <summary>Opens and decodes an actual caller-supplied CSV reader.</summary>
    /// <param name="opened">Open observer.</param>
    /// <param name="token">Consumer cancellation.</param>
    /// <returns>Decoded rows.</returns>
    private static async IAsyncEnumerable<object?[]> ReadCsv(Action opened, [EnumeratorCancellation] CancellationToken token = default)
    {
        opened();
        using var reader = new StringReader("id\n1\n");
        await foreach (var row in CsvDictionaries.ReadAsync(reader, CsvOptions.Default, token))
        {
            yield return [long.Parse(row["id"]!, System.Globalization.CultureInfo.InvariantCulture)];
        }
    }
}
