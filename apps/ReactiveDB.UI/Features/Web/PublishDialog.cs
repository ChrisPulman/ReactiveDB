// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Web;

/// <summary>Asks for a file and its new addresses, and uploads it.</summary>
internal static class PublishDialog
{
    /// <summary>File field.</summary>
    private const string Source = "file";

    /// <summary>Field with the address of the file.</summary>
    private const string Data = "data";

    /// <summary>Field with the address of the manifest.</summary>
    private const string Manifest = "manifest";

    /// <summary>End of the name of the file with the latest changes of a SQLite database.</summary>
    private const string SqliteLog = "-wal";

    /// <summary>End of a suggested address of a manifest.</summary>
    private const string ManifestEnding = ".manifest";

    /// <summary>Uploads a file.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">File that is suggested, or null.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(AppShell shell, string? path = null)
    {
        long size = 0;
        var form = new FormSpec("Publish a file to the web", "Publish", Fields(path ?? string.Empty))
        {
            IsWide = true,
            Loss = WorkRequest.Repeat,
            Start = path is null ? Source : Data,
            Text = "The file is uploaded first. A small second file, the manifest, follows when the upload is complete. Readers who use the manifest never see a part of the file.",
            Submit = async (values, progress, token) =>
            {
                var file = await CheckFileAsync(shell, values.Text(Source), token).ConfigureAwait(false);
                var publication = new Publication(file, WebAddress.Parse(values.Text(Data)), WebAddress.Parse(values.Text(Manifest)));
                size = await publication.RunAsync(progress, token).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        shell.Work.Report($"Published {Path.GetFileName(values.Text(Source))} ({StatusText.Size(size)})");
        _ = await ReportAsync(shell, WebAddress.Parse(values.Text(Data)), WebAddress.Parse(values.Text(Manifest)));
    }

    /// <summary>Creates the fields.</summary>
    /// <param name="path">Suggested file.</param>
    /// <returns>Fields in display order.</returns>
    private static FormField[] Fields(string path) =>
    [
        FormField.OpenFile(Source, "File to publish", ("Databases and data files", [.. FileFormats.Extensions, SourceFactory.DatabaseExtension, .. SourceFactory.SqliteExtensions])) with
        {
            IsRequired = true,
            Default = path,
            Help = "For example a file that you have exported.",
        },
        WebFields.Address(Data, "New address of the file", string.Empty) with
        {
            Placeholder = "https://example.com/data/sales-2026-01.parquet",
            Help = "The server must accept uploads there. Private storage needs a presigned address for uploading.",
        },
        WebFields.Address(Manifest, "New address of the manifest", string.Empty) with
        {
            Suggest = static values => SuggestManifest(values.Text(Data)),
            Validate = static values => CheckManifest(values.Text(Data), values.Text(Manifest)),
            Help = "Give both addresses to the readers. They enter them in \"Open from the web\".",
        },
        FormField.Note("An existing file is never replaced. When there is already a file at one of the addresses, nothing is uploaded. Use a new name for every version."),
        FormField.Note("When the connection is lost at the end, the server may have the file although its answer did not arrive. The application then asks again, and tells you what it found."),
        FormField.Note("The upload must be complete within 30 seconds. For a large file, you need a fast connection."),
    ];

    /// <summary>Suggests the address of the manifest.</summary>
    /// <param name="data">Address of the file.</param>
    /// <returns>An address beside the file, or an empty string for a presigned address, which is only valid for one file.</returns>
    private static string SuggestManifest(string data) =>
        WebAddress.Problem(data) is null && WebAddress.Parse(data) is var address && !WebAddress.HasQuery(address) ? $"{address.AbsoluteUri}{ManifestEnding}" : string.Empty;

    /// <summary>Checks the address of the manifest.</summary>
    /// <param name="data">Address of the file.</param>
    /// <param name="manifest">Address of the manifest.</param>
    /// <returns>What is wrong, or null.</returns>
    private static string? CheckManifest(string data, string manifest) => WebAddress.Problem(manifest)
        ?? (WebAddress.Problem(data) is null && WebAddress.Show(WebAddress.Parse(data)) == WebAddress.Show(WebAddress.Parse(manifest)) ? "The manifest needs an address of its own." : null);

    /// <summary>Checks the file. The latest changes of a database can be in other files, and readers would miss them.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Path.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Full path.</returns>
    /// <exception cref="InputException">The file does not exist, or it is a database that is open or has changes in other files.</exception>
    private static async Task<string> CheckFileAsync(AppShell shell, string path, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var name = Path.GetFileName(full);
        if (!File.Exists(full))
        {
            throw new InputException($"There is no file at {full}.");
        }

        if (!WebFormats.IsDatabase(full))
        {
            return full;
        }

        if (shell.Sources.Find(full) is not null || DatabaseFiles.IsLocked(full))
        {
            throw new InputException($"{name} is open. Close it, or use \"Save a copy as\" and publish the copy.");
        }

        if (new FileInfo(full + SqliteLog) is { Exists: true, Length: > 0 })
        {
            throw new InputException($"The latest changes of {name} are still in a second file. Open and close {name} once, then publish it.");
        }

        long? latest = null;
        foreach (var change in DatabaseFiles.Segments(full).Keys)
        {
            latest = change;
        }

        return latest is not null && !(await DatabaseFiles.BaseVersionAsync(full, cancellationToken).ConfigureAwait(false) >= latest)
            ? throw new InputException($"The latest changes of {name} are still in other files. Open it, use \"Save a copy as\", and publish the copy.")
            : full;
    }

    /// <summary>Shows the addresses for the readers.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="data">Address of the file.</param>
    /// <param name="manifest">Address of the manifest.</param>
    /// <returns>Completion of the dialog.</returns>
    private static Task<bool> ReportAsync(AppShell shell, Uri data, Uri manifest)
    {
        var text = $"{WebAddress.Show(data)}\n{WebAddress.Show(manifest)}";
        var addresses = Build.Paint(
            new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = Build.Monospace },
            TextBlock.ForegroundProperty,
            Palette.Text);
        AutomationProperties.SetName(addresses, "Addresses");
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([
            Build.Text("Readers enter the first address in \"Open from the web\", and the second one there under \"More options\"."),
            addresses,
        ]);
        if (WebAddress.HasQuery(data) || WebAddress.HasQuery(manifest))
        {
            body.Children.Add(Build.Text("The signatures are left out, because they allow uploads. Readers of a private file need presigned addresses for reading."));
        }

        var copy = Build.Action("Copy addresses", "Copy both addresses to the clipboard", () => TopLevel.GetTopLevel(shell.Dialogs)?.Clipboard?.SetTextAsync(text)?.Watch());
        return shell.Dialogs.ShowAsync("The file is published", body, null, null, new DialogOptions { StartsOnClose = true, Extra = [copy] });
    }
}
