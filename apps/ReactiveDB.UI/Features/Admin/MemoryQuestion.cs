// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Asks before work that reads a complete database into memory and could exhaust it.</summary>
internal static class MemoryQuestion
{
    /// <summary>Asks only when the memory could become short.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Database file that the work reads, or null for a database in memory.</param>
    /// <returns>Whether to do the work.</returns>
    internal static async Task<bool> AcceptsAsync(AppShell shell, string? path) =>
        await MeasureAsync(path) is not { } estimate || await AcceptsAsync(shell, Path.GetFileName(path!), estimate);

    /// <summary>Asks only when the estimate is risky.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="name">File name.</param>
    /// <param name="estimate">Needed and free memory.</param>
    /// <returns>Whether to do the work.</returns>
    internal static async Task<bool> AcceptsAsync(AppShell shell, string name, OpenEstimate estimate)
    {
        var text = $"{name} is read into memory completely for this, beside everything that is open now. {Describe(estimate)} Other programs can become slow, or the work can fail.";
        return !estimate.IsRisky || await shell.Dialogs.ConfirmAsync("This needs a lot of memory", text, "Continue anyway");
    }

    /// <summary>Compares the needed memory with the free memory.</summary>
    /// <param name="estimate">Needed and free memory.</param>
    /// <returns>Two sentences.</returns>
    internal static string Describe(OpenEstimate estimate) =>
        $"It needs about {StatusText.Size(estimate.PeakBytes)}. This computer has {StatusText.Size(estimate.AvailableBytes)} of free memory.";

    /// <summary>Estimates the memory for a database. The size of the rows in a compressed backup is unknown.</summary>
    /// <param name="path">Database file, or null for a database in memory.</param>
    /// <returns>The estimate, or null when nothing is known.</returns>
    internal static async Task<OpenEstimate?> MeasureAsync(string? path) =>
        path is null || BackupFiles.IsCompressed(path) ? null : await Task.Run(() => OpenEstimate.For(path)).ConfigureAwait(false);
}
