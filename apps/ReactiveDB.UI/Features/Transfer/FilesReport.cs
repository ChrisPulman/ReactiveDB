// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Tells which files the latest export wrote and leads to them.</summary>
/// <param name="shell">Application.</param>
internal sealed class FilesReport(AppShell shell)
{
    /// <summary>Most paths shown.</summary>
    private const int ShownPaths = 10;

    /// <summary>Exports longer than this time end with a message instead of a dialog, because the user is doing something else by then.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>Gets what the latest export wrote, or null before the first one.</summary>
    internal ExportResult? Latest { get; private set; }

    /// <summary>Keeps the outcome of an export, reports it in the status bar, and shows the files when the user is still waiting for them.</summary>
    /// <param name="result">Written files.</param>
    /// <param name="started">Timestamp of the start.</param>
    /// <param name="inputs">Number of keys and clicks at the start.</param>
    /// <returns>Completion, after the user closed the dialog.</returns>
    internal Task FinishAsync(ExportResult result, long started, long inputs)
    {
        Latest = result;
        shell.Work.Report(Summarize(result));
        return TimeProvider.System.GetElapsedTime(started) < Patience || result.Notes.Count != 0 ? ShowAsync(shell.Interrupts(inputs)) : Task.CompletedTask;
    }

    /// <summary>Shows the files of the latest export.</summary>
    /// <param name="isLate">Whether the user has continued with something else since the export started.</param>
    /// <returns>Completion of the dialog.</returns>
    internal Task ShowAsync(bool isLate = false)
    {
        if (Latest is not { } result)
        {
            return Task.CompletedTask;
        }

        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.Add(Build.Text($"{Summarize(result)}."));
        var paths = Build.Paint(
            new SelectableTextBlock { Text = Paths(result.Files), TextWrapping = TextWrapping.Wrap, FontFamily = Build.Monospace },
            TextBlock.ForegroundProperty,
            Palette.Text);
        AutomationProperties.SetName(paths, "Files");
        body.Children.Add(paths);
        foreach (var note in result.Notes)
        {
            body.Children.Add(Build.Text(note));
        }

        List<Button> actions =
        [
            Build.Action("Open folder", "Show the files in the file manager of the system", () => _ = OpenAsync(result.Files[0])),
            Build.Action(result.Files.Count == 1 ? "Copy path" : "Copy paths", "Copy the full path to the clipboard", () => _ = CopyAsync(result.Files)),
        ];
        if (result.Files.Count == 1 && File.Exists(result.Files[0]))
        {
            actions.Add(Build.Action("Publish to the web…", "Upload the file to a web server or S3 storage", () => _ = PublishDialog.ShowAsync(shell, result.Files[0])));
        }

        return shell.Dialogs.ShowAsync("Export finished", body, null, null, new DialogOptions { StartsOnClose = true, Extra = actions, IsLate = isLate });
    }

    /// <summary>Writes one sentence about an export.</summary>
    /// <param name="result">What was written.</param>
    /// <returns>Sentence without a period.</returns>
    private static string Summarize(ExportResult result)
    {
        var place = result.Files.Count == 1 ? Path.GetFileName(result.Files[0]) : StatusText.Count(result.Files.Count, "file");
        return $"Exported {StatusText.Rows(result.Rows)} to {place} ({StatusText.Size(result.Bytes)})";
    }

    /// <summary>Lists the first paths.</summary>
    /// <param name="files">Paths.</param>
    /// <returns>One path on each line.</returns>
    private static string Paths(IReadOnlyList<string> files)
    {
        var shown = new List<string>();
        for (var index = 0; index < files.Count && index < ShownPaths; index++)
        {
            shown.Add(files[index]);
        }

        if (files.Count > ShownPaths)
        {
            shown.Add($"and {StatusText.Count(files.Count - ShownPaths, "more file")}");
        }

        return string.Join('\n', shown);
    }

    /// <summary>Opens the folder of a file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <returns>Completion of the action.</returns>
    private async Task OpenAsync(string path)
    {
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path)!;
        var opened = TopLevel.GetTopLevel(shell.Dialogs) is { } window && await window.Launcher.LaunchDirectoryInfoAsync(new(folder));
        if (!opened)
        {
            shell.Work.Report($"The system did not open the folder {folder}");
        }
    }

    /// <summary>Copies paths.</summary>
    /// <param name="files">Paths.</param>
    /// <returns>Completion of the action.</returns>
    private async Task CopyAsync(IReadOnlyList<string> files)
    {
        if (TopLevel.GetTopLevel(shell.Dialogs)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(string.Join(Environment.NewLine, files));
        shell.Work.Report(files.Count == 1 ? "Copied the path" : "Copied the paths");
    }
}
