// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

namespace PlatformEngine;

/// <summary>Exercises HOST-01 with application-owned generated serialization metadata.</summary>
public sealed class HostedShapeTests
{
    /// <summary>Inserts, queries, watches and recovers an application row across a checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task GeneratedCustomRow_SurvivesCheckpoint() => Qualification.RunInDirectoryAsync("reactivedb-host01-", static async (deadline, directory) =>
        {
            const string valueColumn = "value";
            const decimal measurement = 23.125M;
            var path = Path.Combine(directory, "custom.dbrx");
            var table = new TableDefinition<int, HostedReading>("host_readings", static row => row.Id)
                .WithKeyColumn("id", static row => row.Id)
                .WithColumn("name", static row => row.Name)
                .WithColumn(valueColumn, static row => row.Value);
            var schema = new DatabaseSchema().Register(table, PlatformJsonContext.Default.HostedReadingArray);
            var expected = new HostedReading(1, "temperature-λ", measurement);
            deadline.Step("opening database");
            await using (var database = await DatabaseFile.OpenAsync(path, schema, deadline.Token))
            {
                await using var watch = database.WatchAsync(deadline.Token).GetAsyncEnumerator();
                deadline.Step("reading initial snapshot");
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                var version = watch.Current.Version;
                deadline.Step("committing transaction");
                _ = await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        deadline.Step("inserting rows");
                        _ = await transaction.Create(table).InsertAsync([expected], token);
                        deadline.Step("publishing transaction");
                    },
                    deadline.Token);
                deadline.Step("reading committed snapshot");
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                await Assert.That(watch.Current.Version).IsEqualTo(version + 1);
                await Assert.That(watch.Current.Open(table).Current.Rows[expected.Id]).IsEqualTo(expected);
                deadline.Step("querying committed row");
                var queried = await database.Current.QuerySql("SELECT name, value FROM host_readings WHERE id = 1", deadline.Token).SingleAsync();
                await Assert.That(queried["name"]).IsEqualTo(expected.Name);
                await Assert.That(queried[valueColumn]).IsEqualTo(expected.Value);
                deadline.Step("checkpointing custom row");
                await database.CheckpointFormat3Async(deadline.Token);
                deadline.Step("disposing watch and database");
            }

            deadline.Step("reopening custom checkpoint");
            await using var reopened = await DatabaseFile.OpenAsync(path, schema, deadline.Token);
            await Assert.That(reopened.Current.Open(table).Current.Rows.Count).IsEqualTo(1);
            await Assert.That(reopened.Current.Open(table).Current.Rows[expected.Id]).IsEqualTo(expected);
            deadline.Step("querying recovered row");
            var recovered = await reopened.Current.QuerySql("SELECT name, value FROM host_readings WHERE id = 1", deadline.Token).SingleAsync();
            await Assert.That(recovered["name"]).IsEqualTo(expected.Name);
            await Assert.That(recovered[valueColumn]).IsEqualTo(expected.Value);
            deadline.Step("disposing reopened database");
        });
}
