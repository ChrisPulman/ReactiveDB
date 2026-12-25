// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Web;

namespace ReactiveDB.UI.Features.Web;

/// <summary>Lists the files of an S3 bucket, downloads the chosen ones while the user continues to work, and opens them as one source.</summary>
/// <param name="shell">Application.</param>
/// <param name="transfers">Running downloads.</param>
internal sealed class BucketDialog(AppShell shell, WebTransfers transfers)
{
    /// <summary>Title of both steps.</summary>
    private const string Title = "Open files from S3 storage";

    /// <summary>Field with the address of the bucket.</summary>
    private const string Bucket = "bucket";

    /// <summary>Field with the folder in the bucket.</summary>
    private const string Prefix = "prefix";

    /// <summary>Field with the pattern for names.</summary>
    private const string Pattern = "pattern";

    /// <summary>Noun of the objects.</summary>
    private const string FileNoun = "file";

    /// <summary>Failures that are explained one by one.</summary>
    private const int ShownFailures = 3;

    /// <summary>Asks for a bucket and files, and downloads and opens them.</summary>
    /// <returns>Completion after the files have opened.</returns>
    internal async Task ShowAsync()
    {
        FormValues? latest = null;
        while (true)
        {
            (latest, var listing) = await ListAsync(latest);
            if (latest is null || listing is null)
            {
                return;
            }

            var (isBack, files, folder) = await ChooseAsync(listing);
            if (isBack)
            {
                continue;
            }

            if (folder.Length != 0)
            {
                var paths = await transfers.RunAsync(folder, () => DownloadAsync(listing.Place, files, folder));
                if (paths.Count != 0)
                {
                    await shell.Sources.OpenPathsAsync(paths);
                }
            }

            return;
        }
    }

    /// <summary>Creates the fields of the first step.</summary>
    /// <param name="latest">Values to correct, or null.</param>
    /// <returns>Fields in display order.</returns>
    private static FormField[] Fields(FormValues? latest) =>
    [
        FormField.Text(Bucket, "Address of the bucket", latest?.Text(Bucket) ?? string.Empty) with
        {
            IsRequired = true,
            Placeholder = "https://my-bucket.s3.eu-central-1.amazonaws.com",
            Validate = static values => BucketAddress.Problem(values.Text(Bucket)),
            Help = "Any server that works like S3 storage can be used. An address such as s3://my-bucket/sales works too.",
        },
        FormField.Text(Prefix, "Folder", latest?.Text(Prefix) ?? string.Empty) with
        {
            Placeholder = "sales/2026",
            Help = "Leave it empty to list the whole bucket. Folders inside this folder are included.",
        },
        FormField.Text(Pattern, "Name pattern", latest?.Text(Pattern) ?? "*") with
        {
            IsRequired = true,
            Help = "* stands for any characters and ? for a single one, such as *.parquet. Upper and lower case letters are different.",
        },
        FormField.Note("Private buckets need signed addresses, which this application does not create. For a single private file, ask for a presigned address and use \"Open from the web\"."),
    ];

    /// <summary>Describes failures.</summary>
    /// <param name="failures">Files that could not be downloaded.</param>
    /// <returns>The first ones with their reasons.</returns>
    private static string Describe(IReadOnlyCollection<BucketFailure> failures)
    {
        var lines = new List<string>();
        foreach (var failure in failures)
        {
            if (lines.Count == ShownFailures)
            {
                lines.Add($"and {StatusText.Count(failures.Count - ShownFailures, "more file")}");
                break;
            }

            lines.Add($"{failure.Name}: {failure.Reason}");
        }

        return string.Join('\n', lines);
    }

    /// <summary>Creates the fields of the second step.</summary>
    /// <param name="root">Suggested folder.</param>
    /// <param name="name">Suggested name.</param>
    /// <returns>Fields in display order.</returns>
    private static FormField[] PlaceFields(string root, string name) =>
    [
        WebFields.CreateFolder(root),
        FormField.Text(WebFields.Name, "Name of the new folder", name) with
        {
            IsRequired = true,
            Validate = static values => WebFields.CheckName(values.Text(WebFields.Name)),
            Help = "The files are stored in this folder with the folders that they have in the bucket, and opened as one source.",
        },
    ];

    /// <summary>Asks for a bucket and lists its files.</summary>
    /// <param name="latest">Values to correct, or null.</param>
    /// <returns>The values and the files, or nothing when the user cancels.</returns>
    private async Task<(FormValues? Values, BucketListing? Listing)> ListAsync(FormValues? latest)
    {
        BucketListing? listing = null;
        var form = new FormSpec(Title, "List files", Fields(latest))
        {
            IsWide = true,
            Submit = async (values, progress, token) =>
                listing = await BucketListing.ReadAsync(BucketAddress.Parse(values.Text(Bucket), values.Text(Prefix)), values.Text(Pattern), progress, token).ConfigureAwait(false),
        };
        return (await FormDialog.ShowAsync(shell, form), listing);
    }

    /// <summary>Lets the user choose files and a place for them.</summary>
    /// <param name="listing">Files of the bucket.</param>
    /// <returns>Whether the user wants to change the first step, the chosen files, and the reserved folder, which is empty after cancellation.</returns>
    private async Task<(bool IsBack, IReadOnlyList<BucketFile> Files, string Folder)> ChooseAsync(BucketListing listing)
    {
        foreach (var file in listing.Files)
        {
            file.IsChecked = listing.Files.Count <= BucketListing.FewFiles;
        }

        var root = await transfers.FolderAsync();
        var suggestion = await Task.Run(() => WebFields.FreeName(root, listing.Place.Name));
        using var place = FormView.Create(new(Title, string.Empty, PlaceFields(root, suggestion)), shell.Files, null);
        place.Corrected = shell.Dialogs.ClearFailure;
        var view = BucketView.Create(listing, place);
        var isBack = false;
        IReadOnlyList<BucketFile> files = [];
        var folder = string.Empty;
        var back = Build.Action("Back", "Change the address, the folder or the pattern", () =>
        {
            isBack = true;
            shell.Dialogs.Dismiss();
        });
        var accepted = await shell.Dialogs.ShowAsync(
            Title,
            view,
            "Download and open",
            async (_, token) =>
            {
                files = view.Checked;
                if (files.Count == 0)
                {
                    throw new InputException("Check at least one file.");
                }

                if (!place.Validate())
                {
                    throw new InputException("Correct the marked field.");
                }

                var values = place.Values;
                folder = await Task.Run(() => Prepare(values, files), token);
                token.ThrowIfCancellationRequested();
            },
            new() { IsWide = true, Start = view.Start, Extra = [back] });
        if (accepted)
        {
            transfers.Remember(place.Values.Text(WebFields.Folder));
            return (false, files, folder);
        }

        if (folder.Length != 0)
        {
            transfers.Release(folder);
        }

        return (isBack, [], string.Empty);
    }

    /// <summary>Checks the place for the files and reserves it.</summary>
    /// <param name="values">Values of the second step.</param>
    /// <param name="files">Chosen files.</param>
    /// <returns>Full path of the new folder.</returns>
    /// <exception cref="InputException">The place cannot be used.</exception>
    private string Prepare(FormValues values, IReadOnlyList<BucketFile> files)
    {
        var (root, name) = (Path.GetFullPath(values.Text(WebFields.Folder)), values.Text(WebFields.Name));
        var folder = Path.Combine(root, name);
        if (Path.Exists(folder))
        {
            throw new InputException($"{name} already exists. Nothing is added to an existing folder. Enter another name, such as {WebFields.FreeName(root, name)}.");
        }

        long size = 0;
        foreach (var file in files)
        {
            size += file.Length;
        }

        FreeDisk.Check(root, size);
        transfers.Reserve(folder);
        return folder;
    }

    /// <summary>Downloads the files.</summary>
    /// <param name="place">Bucket.</param>
    /// <param name="files">Chosen files.</param>
    /// <param name="folder">New folder.</param>
    /// <returns>Paths to open, or nothing when the files were not kept.</returns>
    private async Task<IReadOnlyList<string>> DownloadAsync(BucketAddress place, IReadOnlyList<BucketFile> files, string folder)
    {
        await using var download = new BucketDownload(place, files, folder);
        var inputs = shell.Inputs;
        var (succeeded, _) = await shell.Work.RunAsync(new($"Downloading {StatusText.Count(files.Count, FileNoun)} to {Path.GetFileName(folder)}"), async (progress, token) =>
        {
            await download.RunAsync(progress, token).ConfigureAwait(false);
            return true;
        });
        if (!succeeded || !await shell.StaysOpenAsync() || !await AcceptAsync(download, files.Count, shell.Interrupts(inputs)))
        {
            return [];
        }

        var (_, paths) = await shell.Work.RunAsync("Storing the files", _ => download.FinishAsync());
        return paths ?? [];
    }

    /// <summary>Asks whether an incomplete selection is opened.</summary>
    /// <param name="download">Finished download.</param>
    /// <param name="count">Number of chosen files.</param>
    /// <param name="isLate">Whether the user has continued with something else since the download started.</param>
    /// <returns>Whether the complete files are kept.</returns>
    private async Task<bool> AcceptAsync(BucketDownload download, int count, bool isLate)
    {
        var failures = download.Failures;
        if (failures.Count == 0)
        {
            return true;
        }

        var keeps = await shell.Dialogs.ConfirmAsync(
            $"{failures.Count:N0} of {StatusText.Count(count, FileNoun)} could not be downloaded",
            $"{Describe(failures)}\n\nCancel removes the files that have arrived.",
            download.Count == 1 ? "Open the other file" : $"Open the other {download.Count:N0} files",
            isLate: isLate);
        if (!keeps)
        {
            shell.Work.Report("The download was not kept");
        }

        return keeps;
    }
}
