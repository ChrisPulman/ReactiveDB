// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveUI.Primitives.Async;

namespace Smoke;

/// <summary>Runs the packaged sample smoke checks.</summary>
public static class Program
{
    /// <summary>Executes each smoke check stage.</summary>
    /// <returns>Zero when every check succeeds.</returns>
    public static async Task<int> Main()
    {
        var table = new Table<int, int>(static value => value);
        var input = new Table<int, int>(static value => value);
        _ = await input.InsertAsync([0, 1]).ConfigureAwait(false);
        _ = await input.ReadAsync().InsertInto(table).AsSignal().CollectArrayAsync().ConfigureAwait(false);

        var database = new Database();
        if (!await PortableChecks.VerifyTextAsync(database.Current).ConfigureAwait(false))
        {
            return 1;
        }

        var numbers = new TableDefinition<int, int>("numbers", static id => id)
            .WithKeyColumn("id", static id => id)
            .WithRowFactory(static values => (int)values["id"]!);

        if (!await SmokeQueryChecks.VerifyAsync(database, table, input, numbers).ConfigureAwait(false))
        {
            return 1;
        }

        return await SmokeDatabaseChecks.VerifyAsync(database, numbers, table).ConfigureAwait(false) ? 0 : 1;
    }
}
