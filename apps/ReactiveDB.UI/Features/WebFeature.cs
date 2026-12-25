// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Features.Web;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Opens files from web servers and S3 storage, and publishes files.</summary>
internal static class WebFeature
{
    /// <summary>Command that opens a file from an address.</summary>
    internal const string OpenWeb = "open-web";

    /// <summary>Command that opens files of a bucket.</summary>
    internal const string OpenBucket = "open-bucket";

    /// <summary>Command that uploads a file.</summary>
    internal const string Publish = "publish-file";

    /// <summary>Position after the local files and folders.</summary>
    private const int OpenOrder = 2;

    /// <summary>Position after the commands that write local files.</summary>
    private const int PublishOrder = 8;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var transfers = new WebTransfers(shell);
        shell.Owned.Add(transfers);
        shell.ClosingQuestions.Add(transfers.CanCloseAsync);
        var web = new WebDialog(shell, transfers);
        var bucket = new BucketDialog(shell, transfers);
        shell.Commands.Register(
            new AppCommand(OpenWeb, "Open from the web…", CommandGroup.Sources, _ => web.ShowAsync())
            {
                Order = OpenOrder,
                Tip = "Download a data file or database from an https address, and open it",
                Places = CommandPlaces.OpenMenu,
            },
            new AppCommand(OpenBucket, "Open from S3 storage…", CommandGroup.Sources, _ => bucket.ShowAsync())
            {
                Order = OpenOrder,
                Tip = "Choose files of a bucket, download them, and open them as one source",
                Places = CommandPlaces.OpenMenu,
            },
            new AppCommand(Publish, "Publish a file to the web…", CommandGroup.Transfer, static target => PublishDialog.ShowAsync(target.Shell))
            {
                Order = PublishOrder,
                Tip = "Upload a file, such as a finished export, to a web server or S3 storage",
                Places = CommandPlaces.ToolsMenu,
            });
    }
}
