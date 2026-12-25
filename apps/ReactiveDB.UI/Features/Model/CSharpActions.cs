// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Copies C# for tables and queries.</summary>
internal static class CSharpActions
{
    /// <summary>Copies C# for the table of the target, or for the query on its page.</summary>
    /// <param name="target">Source and entry.</param>
    /// <returns>Completion of the copy.</returns>
    internal static async Task CopyAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var table = target.Relation;
        var name = table?.Name ?? target.Offer!.Name;
        var sql = target.Offer?.Sql;
        var (succeeded, text) = await shell.Work.RunAsync(new($"Writing C# for {name}"), async (_, token) => table is null
            ? await CSharpReader.QueryAsync(session, name, sql!, token).ConfigureAwait(false)
            : await CSharpReader.TableAsync(session, await session.Catalog!.DescribeAsync(table, token).ConfigureAwait(false), token).ConfigureAwait(false));
        if (!succeeded || text is null)
        {
            return;
        }

        await ShellCommands.CopyAsync(shell, text);
        shell.Work.Report(table is null
            ? $"Copied C# for {name} with a record and a query. The first rows of the result set its types."
            : $"Copied C# for {name} with a record, a query and an insert");
    }
}
