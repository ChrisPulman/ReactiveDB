// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Opens comparisons of tables, views, queries, files, backups and versions.</summary>
internal static class DataCompare
{
    /// <summary>Kind of the page in its key.</summary>
    private const string Kind = "compare";

    /// <summary>Compares two sides. The usual key is used when there is one, otherwise the user chooses the columns.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="left">First side.</param>
    /// <param name="right">Second side.</param>
    /// <returns>Completion of the opening. The comparison continues.</returns>
    internal static async Task Open(AppShell shell, CompareInput left, CompareInput right)
    {
        var (succeeded, plan) = await shell.Work.RunAsync(new($"Reading {left.Label}"), (_, token) => Task.Run(() => SuggestAsync(left, right, token), token));
        if (!succeeded || plan is null)
        {
            return;
        }

        var hasKey = plan.Left.Side.Table.RowKey.Count != 0 || plan.Right.Side.Table.RowKey.Count != 0;
        if (hasKey && plan.Key.Count != 0)
        {
            Show(shell, plan);
            return;
        }

        await AskAsync(shell, left, right);
    }

    /// <summary>Starts a comparison with the selected table or the rows of the active page as the first side.</summary>
    /// <param name="target">Where the command was started.</param>
    /// <returns>Completion of the command.</returns>
    internal static Task RunAsync(CommandTarget target)
    {
        // The rows of another comparison have no query and cannot be read in the order of a key.
        var left = ExportDialog.OfferOf(target) is { Sql.Length: > 0 } offer ? CompareInput.From(offer) : null;
        return AskAsync(target.Shell, left ?? (target.Session is { } session ? new(session, null) : null), null);
    }

    /// <summary>Asks for the sides and compares them.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="left">Suggested first side, or null.</param>
    /// <param name="right">Suggested second side, or null.</param>
    /// <param name="current">Comparison whose settings change, or null.</param>
    /// <returns>Completion of the form.</returns>
    internal static async Task AskAsync(AppShell shell, CompareInput? left, CompareInput? right, ComparePlan? current = null)
    {
        if (await CompareSetup.AskAsync(shell, left, right, current) is { } plan)
        {
            Show(shell, plan);
        }
    }

    /// <summary>Shows a comparison in a page. A page for the same sides is used again.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">What is compared.</param>
    private static void Show(AppShell shell, ComparePlan plan)
    {
        var (left, right) = (plan.Left.Input, plan.Right.Input);
        var key = $"{PageKey.Of(Kind, left.Session, left.Item)}|{left.Label}|{PageKey.Of(Kind, right.Session, right.Item)}|{right.Label}";
        var page = shell.Pages.Open(key, () => ComparePage.Create(shell, plan, key), left.Session);
        _ = page.CompareAsync(plan);
    }

    /// <summary>Describes both sides.</summary>
    /// <param name="left">First side.</param>
    /// <param name="right">Second side.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Plan with the usual key.</returns>
    private static async Task<ComparePlan> SuggestAsync(CompareInput left, CompareInput right, CancellationToken cancellationToken) => ComparePlan.Suggest(
        await CompareTable.OpenAsync(left, cancellationToken).ConfigureAwait(false),
        await CompareTable.OpenAsync(right, cancellationToken).ConfigureAwait(false));
}
