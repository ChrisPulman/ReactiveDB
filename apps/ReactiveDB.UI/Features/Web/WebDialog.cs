// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Web;

/// <summary>Asks for the address of a file, downloads it while the user continues to work, and opens it.</summary>
/// <param name="shell">Application.</param>
/// <param name="transfers">Running downloads.</param>
internal sealed class WebDialog(AppShell shell, WebTransfers transfers)
{
    /// <summary>Address field.</summary>
    private const string Address = "address";

    /// <summary>Field that allows an existing file to be replaced.</summary>
    private const string Replace = "replace";

    /// <summary>Field that shows the rare options.</summary>
    private const string More = "more";

    /// <summary>Field with the largest accepted size.</summary>
    private const string Limit = "limit";

    /// <summary>Field with the address of the manifest.</summary>
    private const string Manifest = "manifest";

    /// <summary>Accepted size before the user changes it, in MiB.</summary>
    private const int DefaultLimit = 10_240;

    /// <summary>Largest limit in MiB.</summary>
    private const int LargestLimit = 1_073_741_824;

    /// <summary>Bytes in a MiB.</summary>
    private const long Mebibyte = 1024 * 1024;

    /// <summary>Values of a download that failed, so that the user can try again. They are kept in memory only, because the address can be a signature.</summary>
    private FormValues? _latest;

    /// <summary>Asks for an address, and downloads and opens the file.</summary>
    /// <returns>Completion after the file has opened.</returns>
    internal async Task ShowAsync()
    {
        if (await AskAsync() is not ({ } values, { } download))
        {
            return;
        }

        transfers.Remember(values.Text(WebFields.Folder));
        var (web, version, path) = download;
        var isComplete = await transfers.RunAsync(path, async () =>
        {
            var (succeeded, _) = await shell.Work.RunAsync(new($"Downloading {Path.GetFileName(path)}"), async (progress, token) =>
            {
                await WebDownload.SaveAsync(web, version, path, values.Flag(Replace), progress, token).ConfigureAwait(false);
                return true;
            });
            return succeeded;
        });
        _latest = isComplete ? null : values;
        if (isComplete && await transfers.StaysOpenAsync())
        {
            _ = await shell.Sources.OpenPathAsync(path);
        }
    }

    /// <summary>Creates the fields.</summary>
    /// <param name="folder">Suggested folder.</param>
    /// <param name="latest">Values of a download that failed, or null.</param>
    /// <returns>Fields in display order.</returns>
    private static FormField[] Fields(string folder, FormValues? latest)
    {
        var (address, name) = (latest?.Text(Address) ?? string.Empty, latest?.Text(WebFields.Name) ?? string.Empty);
        return
        [
            WebFields.Address(Address, "Address of the file", address) with
            {
                Placeholder = "https://example.com/data/sales.parquet",
                Help = "A presigned address of a private file works too. It is not stored.",
            },
            WebFields.CreateFolder(folder),
            FormField.Text(WebFields.Name, "File name") with
            {
                IsRequired = true,
                Suggest = values => values.Text(Address) == address ? name : WebAddress.FileName(values.Text(Address)),
                Validate = static values => CheckName(values.Text(WebFields.Name)),
            },
            FormField.Check(Replace, "Replace an existing file with this name"),
            FormField.Check(More, "More options", latest?.Flag(More) is true),
            FormField.Number(Limit, "Largest accepted size in MiB", latest?.Number(Limit) ?? DefaultLimit) with
            {
                IsRequired = true,
                IsWhole = true,
                Minimum = 1,
                Maximum = LargestLimit,
                IsVisible = HasMore,
                Help = "A larger file is refused before anything is downloaded.",
            },
            FormField.Text(Manifest, "Address of the manifest", latest?.Text(Manifest) ?? string.Empty) with
            {
                IsVisible = HasMore,
                Validate = static values => values.Text(Manifest).Length == 0 ? null : WebAddress.Problem(values.Text(Manifest)),
                Help = "Only for a file that was published with a manifest. The file is then opened only when it is complete and unchanged since then.",
            },
        ];
    }

    /// <summary>Reports whether the rare options are visible.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Whether they are.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasMore(FormValues values) => values.Flag(More);

    /// <summary>Checks the file name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>What is wrong, or null.</returns>
    private static string? CheckName(string name) => WebFields.CheckName(name)
        ?? (WebFormats.CanOpen(name) ? null : "End the name with the format of the file, such as .csv, .json, .parquet, .xlsx or .dbrx.");

    /// <summary>Asks for the address and the place of the file.</summary>
    /// <returns>The values and the file on the server, or nothing when the user cancels.</returns>
    private async Task<(FormValues? Values, (WebSource Web, HttpObject Version, string Path)? File)> AskAsync()
    {
        (WebSource Web, HttpObject Version, string Path)? file = null;
        var form = new FormSpec("Open a file from the web", "Download and open", Fields(await transfers.FolderAsync(), _latest))
        {
            IsWide = true,
            Text = "The file is stored on this computer and then opened like any other file. Data files, ReactiveDB databases and SQLite databases can be opened.",
            Submit = async (values, progress, token) => file = await StartAsync(values, progress, token).ConfigureAwait(false),
        };
        return (await FormDialog.ShowAsync(shell, form), file);
    }

    /// <summary>Asks the server for the file and checks the place for it, while the form is still open.</summary>
    /// <param name="values">Values of the form.</param>
    /// <param name="progress">Receives what is done.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The file on the server, its version and the reserved path.</returns>
    /// <exception cref="InputException">The file cannot be used, or the place for it.</exception>
    private async Task<(WebSource Web, HttpObject Version, string Path)> StartAsync(FormValues values, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var manifest = HasMore(values) && values.Text(Manifest).Length != 0 ? WebAddress.Parse(values.Text(Manifest)) : null;
        var web = new WebSource(WebAddress.Parse(values.Text(Address)), manifest, values.Whole(Limit, DefaultLimit) * Mebibyte);
        if (manifest is not null && WebAddress.Show(manifest) == WebAddress.Show(web.Address))
        {
            throw new InputException("The file and its manifest need different addresses.");
        }

        var path = Path.GetFullPath(values.Text(WebFields.Name), values.Text(WebFields.Folder));
        CheckPath(path, values.Flag(Replace));
        progress.Report(new($"Asking {web.Address.Host}"));
        var version = await web.OpenAsync(cancellationToken).ConfigureAwait(false);
        FreeDisk.Check(Path.GetDirectoryName(path)!, version.Length);
        cancellationToken.ThrowIfCancellationRequested();
        transfers.Reserve(path);
        return (web, version, path);
    }

    /// <summary>Makes sure that nothing is lost at the chosen place.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="replaces">Whether an existing data file can be replaced.</param>
    /// <exception cref="InputException">The place is taken.</exception>
    private void CheckPath(string path, bool replaces)
    {
        var name = Path.GetFileName(path);
        if (Directory.Exists(path))
        {
            throw new InputException($"There is a folder named {name}. Enter another name.");
        }

        if (!BackupFiles.IsUsed(path))
        {
            return;
        }

        var other = $"Enter another name, such as {WebFields.FreeName(Path.GetDirectoryName(path)!, name)}.";
        if (WebFormats.IsDatabase(name))
        {
            throw new InputException($"{name} already exists, and a database is never replaced. {other}");
        }

        if (!replaces)
        {
            throw new InputException($"{name} already exists. Select \"Replace an existing file with this name\" to overwrite it. {other}");
        }

        if (shell.Sources.Find(path) is not null)
        {
            throw new InputException($"{name} is open. Close it first. {other}");
        }
    }
}
