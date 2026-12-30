// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Checks specification type examples across parameter bindings and reactive replay.</summary>
public sealed class TypeCarrierAcceptanceTests
{
    /// <summary>The UUID whose final byte distinguishes network byte order.</summary>
    private const string Identifier = "00000000-0000-0000-0000-000000000001";

    /// <summary>Checks UUID parameters as both native values and text across repeated bindings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UuidParameters()
    {
        var snapshot = new Database().Current;
        var template = SqlParameters.Prepare("SELECT CAST(? AS UUID) AS id, CAST(CAST(? AS UUID) AS VARCHAR) AS text");
        foreach (var value in new object[] { Identifier, Guid.Parse(Identifier) })
        {
            var row = await template.Bind(value, value).Query(snapshot, CancellationToken.None).SingleAsync();
            await Assert.That(row["id"]).IsEqualTo(Guid.Parse(Identifier));
            await Assert.That(row["text"]).IsEqualTo(Identifier);
        }
    }

    /// <summary>Equal timestamp parameters retain equal hashes regardless of the session zone.</summary>
    /// <param name="zone">Session time zone.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UTC")]
    [Arguments("America/New_York")]
    [Arguments("Asia/Kolkata")]
    [Arguments("Pacific/Apia")]
    public async Task InstantParameters(string zone)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET TimeZone = '{zone}'", CancellationToken.None);
        const string sql = "SELECT a = b AS equal, hash(a) = hash(b) AS same_hash FROM (SELECT CAST(? AS TIMESTAMPTZ) AS a, CAST(? AS TIMESTAMPTZ) AS b) q";
        var row = await SqlParameters.Prepare(sql).Bind("2024-01-01 00:00:00+00", "2024-01-01 01:00:00+01").Query(database.Current, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["equal"]!).IsTrue();
        await Assert.That((bool)row["same_hash"]!).IsTrue();
    }

    /// <summary>Typed null parameters retain distinct logical declarations through reactive replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullDeclarations()
    {
        var database = new Database();
        const string projection = "SELECT CAST($1 AS INTEGER) AS number, CAST($2 AS VARCHAR) AS text, typeof(CAST($1 AS INTEGER)) AS number_type, typeof(CAST($2 AS VARCHAR)) AS text_type";
        var row = await SqlParameters.Prepare(projection).Bind(null, null).Query(database.Current, CancellationToken.None).SingleAsync();
        await Assert.That(row["number"]).IsNull();
        await Assert.That(row["text"]).IsNull();
        await Assert.That(row["number_type"]).IsEqualTo("INTEGER");
        await Assert.That(row["text_type"]).IsEqualTo("VARCHAR");

        _ = await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1)", CancellationToken.None);
        const string sql = "SELECT CAST(NULL AS INTEGER) AS number, CAST(NULL AS VARCHAR) AS text, "
            + "typeof(CAST(NULL AS INTEGER)) AS number_type, typeof(CAST(NULL AS VARCHAR)) AS text_type FROM source";
        using var cancellation = new CancellationTokenSource(TestHangGuard.Duration);
        var sink = new Sink();
        using var subscription = database.ObserveQuery(sql, cancellation.Token).Subscribe(sink);
        var initial = await sink.Values.Reader.ReadAsync(cancellation.Token);
        _ = await database.ExecuteSqlAsync("UPDATE source SET id = 2", cancellation.Token);
        QueryObservation replay;
        do
        {
            replay = await sink.Values.Reader.ReadAsync(cancellation.Token);
        }
        while (replay.Version != database.Current.Version);

        foreach (var observation in new[] { initial, replay })
        {
            await Assert.That(observation.Rows.Length).IsEqualTo(1);
            foreach (var name in new[] { "number", "text", "number_type", "text_type" })
            {
                await Assert.That(observation.Rows[0][name]).IsEqualTo(row[name]);
            }
        }
    }

    /// <summary>Checks a changing input against the same prepared text and numeric expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FunctionReplay()
    {
        const string projection = "SELECT translate(v,'ab','X') AS translated, length(v) AS size_value, round(n,0) AS rounded FROM ";
        var template = SqlParameters.Prepare($"{projection}(SELECT CAST(? AS VARCHAR) AS v, CAST(? AS DECIMAL(3,1)) AS n) q");
        using var cancellation = new CancellationTokenSource(TestHangGuard.Duration);
        var token = cancellation.Token;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE inputs(v VARCHAR, n DECIMAL(3,1))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO inputs VALUES ('abcaba', 2.5)", token);
        var sink = new Sink();
        using var subscription = db.ObserveQuery($"{projection}inputs", token).Subscribe(sink);
        const long originalLength = 6;
        const long updatedLength = 2;
        const decimal rounded = 3M;
        await CheckAsync("abcaba", "2.5", "XcXX", originalLength, rounded);
        _ = await db.ExecuteSqlAsync("UPDATE inputs SET v = 'ba', n = -2.5", token);
        await CheckAsync("ba", "-2.5", "X", updatedLength, -rounded);

        async Task CheckAsync(string text, string number, string translated, long length, decimal result)
        {
            var bound = await template.Bind(text, number).Query(db.Current, token).SingleAsync();
            var observation = await sink.Values.Reader.ReadAsync(token);
            await Assert.That(observation.Version).IsEqualTo(db.Current.Version);
            await Assert.That(observation.Rows.Length).IsEqualTo(1);
            foreach (var row in new IReadOnlyDictionary<string, object?>[] { bound, observation.Rows[0] })
            {
                await Assert.That(row["translated"]).IsEqualTo(translated);
                await Assert.That(row["size_value"]).IsEqualTo(length);
                await Assert.That(row["rounded"]).IsEqualTo(result);
            }
        }
    }

    /// <summary>Collects subscription results without timing assumptions.</summary>
    internal sealed class Sink : IObserver<QueryObservation>
    {
        /// <summary>Gets observations in delivery order.</summary>
        internal Channel<QueryObservation> Values { get; } = Channel.CreateUnbounded<QueryObservation>();

        /// <inheritdoc/>
        public void OnCompleted() => _ = Values.Writer.TryComplete();

        /// <inheritdoc/>
        public void OnError(Exception error) => _ = Values.Writer.TryComplete(error);

        /// <inheritdoc/>
        public void OnNext(QueryObservation value) => _ = Values.Writer.TryWrite(value);
    }
}
