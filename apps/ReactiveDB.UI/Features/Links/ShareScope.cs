// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Features.Links;

/// <summary>What the forms about one shared database need.</summary>
/// <param name="Shell">Application.</param>
/// <param name="Center">Certificates and shared databases of the application.</param>
/// <param name="Database">Shared database.</param>
internal sealed record ShareScope(AppShell Shell, LinkCenter Center, SharedDatabase Database)
{
    /// <summary>Gets the database name.</summary>
    internal string Name => Database.Session.Name;

    /// <summary>Gets what is shared now.</summary>
    internal SharedDefinition Definition => Database.Definition.Value;

    /// <summary>Changes what is shared while the status bar shows the progress.</summary>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="outcome">Message of success.</param>
    /// <param name="change">Creates the changed definition.</param>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task UpdateAsync(string activity, string outcome, Func<SharedDefinition, SharedDefinition> change) => RunAsync(activity, outcome, () => Database.UpdateAsync(change));

    /// <summary>Runs work while the status bar shows the progress.</summary>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="outcome">Message of success.</param>
    /// <param name="work">Work on a worker thread.</param>
    /// <returns>Whether it succeeded.</returns>
    internal async Task<bool> RunAsync(string activity, string outcome, Func<Task> work)
    {
        var (succeeded, _) = await Shell.Work.RunAsync(activity, async _ =>
        {
            await work().ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            Shell.Work.Report(outcome);
        }

        return succeeded;
    }

    /// <summary>Copies a text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="name">What it is.</param>
    /// <returns>Completion of the copy.</returns>
    internal async Task CopyAsync(string text, string name)
    {
        if (TopLevel.GetTopLevel(Shell.Pages)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(text);
        Shell.Work.Report($"Copied: {name}");
    }
}
