// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

await using var database = await DatabaseFile.OpenAsync(args[0], new(), CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER PRIMARY KEY)", CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("INSERT INTO entries VALUES (1)", CancellationToken.None).ConfigureAwait(false);

_ = await database.WriteAsync(
    static async (transaction, token) =>
    {
        _ = await transaction.ExecuteSqlAsync("INSERT INTO entries VALUES (2)", token).ConfigureAwait(false);
        await Console.Out.WriteLineAsync("staged".AsMemory(), token).ConfigureAwait(false);
        _ = await Console.In.ReadLineAsync(token).ConfigureAwait(false);
    },
    CancellationToken.None).ConfigureAwait(false);
