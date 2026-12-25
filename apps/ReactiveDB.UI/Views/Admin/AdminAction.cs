// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>Something that can be done with a list or with one of its rows.</summary>
/// <param name="Title">Button text that starts with a verb.</param>
/// <param name="Tip">One sentence about the effect.</param>
/// <param name="Run">Action. It asks before it destroys anything. Failures are published in the status bar.</param>
internal sealed record AdminAction(string Title, string Tip, Func<AdminTarget, Task> Run)
{
    /// <summary>Gets a value indicating whether the action needs a selected row.</summary>
    internal bool NeedsRow { get; init; } = true;

    /// <summary>Gets a value indicating whether Enter and a double-click on a row run the action.</summary>
    internal bool IsDefault { get; init; }

    /// <summary>Gets a function that tells whether the action makes sense for a row.</summary>
    internal Func<AdminRow, bool> Applies { get; init; } = static _ => true;

    /// <summary>Tells whether the action can run.</summary>
    /// <param name="row">Selected row, or null.</param>
    /// <returns>Whether it can.</returns>
    internal bool IsReady(AdminRow? row) => !NeedsRow || (row is not null && Applies(row));

    /// <summary>Runs the action and publishes a failure in the status bar.</summary>
    /// <param name="target">Row and source.</param>
    /// <returns>Completion of the action.</returns>
    internal async Task RunAsync(AdminTarget target)
    {
        try
        {
            await Run(target);
        }
        catch (Exception error)
        {
            target.Shell.Work.Report(error);
        }
    }
}
