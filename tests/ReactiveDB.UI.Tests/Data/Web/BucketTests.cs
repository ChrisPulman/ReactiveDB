// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Lists and downloads files of a bucket on this computer.</summary>
public sealed class BucketTests
{
    /// <summary>Pattern for every file.</summary>
    private const string All = "*";

    /// <summary>Folder whose name has characters with a meaning in patterns.</summary>
    private const string Special = "a[1]/";

    /// <summary>Size of a small page, and of a selection.</summary>
    private const int Two = 2;

    /// <summary>More files than are tried when all of them fail.</summary>
    private const int Many = 40;

    /// <summary>Pages are followed, the folder is searched exactly, and only files that can be opened are listed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PagesAreFollowed()
    {
        await using var server = new WebServer { PageSize = Two };
        foreach (var key in (string[])["a[1]/x.csv", Special, "a[1]/deep/y.parquet", "a[1]/z.csv.gz", "a[1]/readme.md", "a[1]/image.png", "a1/no.csv", "b.csv"])
        {
            _ = server.Add($"{WebServer.BucketPath}/{key}", "id\n1");
        }

        var listing = await ListAsync(server, Special, All);
        await Assert.That(Names(listing.Files)).IsEqualTo("deep/y.parquet|x.csv|z.csv.gz");
        await Assert.That(listing.Others).IsEqualTo(Two);
        await Assert.That(listing.IsCut).IsFalse();
        await Assert.That(Names((await ListAsync(server, Special, "*.csv")).Files)).IsEqualTo("x.csv");
        await Assert.That(Names((await ListAsync(server, Special, "deep/y*")).Files)).IsEqualTo("deep/y.parquet");
        await Assert.That(new List<WebRequest>(server.Requests)[^1].Value("prefix")).IsEqualTo("a[1]/deep/y");
        await Assert.That(Names((await ListAsync(server, string.Empty, "?.csv")).Files)).IsEqualTo("b.csv");
    }

    /// <summary>A long list ends at the limit and says so.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongListsAreCut()
    {
        await using var server = new WebServer();
        for (var index = 0; index <= BucketListing.MaximumFiles; index++)
        {
            server.Files[$"{WebServer.BucketPath}/f{index:D6}.csv"] = new([], "\"t\"");
        }

        var listing = await ListAsync(server, string.Empty, All);
        await Assert.That(listing.IsCut).IsTrue();
        await Assert.That(listing.Files.Count).IsEqualTo(BucketListing.MaximumFiles);
        _ = server.Files.TryRemove($"{WebServer.BucketPath}/f000000.csv", out _);
        await Assert.That((await ListAsync(server, string.Empty, All)).IsCut).IsFalse();
    }

    /// <summary>Every reason for an empty list is explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyListsAreExplained()
    {
        await using var server = new WebServer();
        _ = server.Add($"{WebServer.BucketPath}/a/x.txt", "x");
        await Assert.That(await RefusalAsync(server, "a/", "*.CSV")).IsEqualTo("There is no file in the folder a/ that matches *.CSV. Upper and lower case letters are different here.");
        await Assert.That(await RefusalAsync(server, string.Empty, "*.png")).StartsWith("There is no file in this bucket that matches *.png.");
        await Assert.That(await RefusalAsync($"{server.Address}/file")).IsEqualTo("There is no bucket at this address.");
        _ = server.Add("/file", "<html></html>");
        await Assert.That(await RefusalAsync($"{server.Address}/file")).StartsWith("The server answered, but not with a list of files");
        server.CanRead = false;
        await Assert.That(await RefusalAsync(server, string.Empty, All)).StartsWith("The server does not list this bucket for everyone. A private bucket needs signed addresses");
    }

    /// <summary>Keys with any characters are downloaded to safe, different names inside the new folder.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnyKeyIsDownloaded()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        string[] keys = ["month=01/a b+c.csv", "month=01/A B+C.csv", "../../escape.csv", "./dot.csv", "ünï/データ #1?.csv", "100%/x%20y.csv", "a//b.csv", "c:\\d.csv"];
        foreach (var key in keys)
        {
            _ = server.Add($"{WebServer.BucketPath}/{key}", key);
        }

        var listing = await ListAsync(server, string.Empty, All);
        await Assert.That(listing.Files.Count).IsEqualTo(keys.Length);
        await using var download = new BucketDownload(listing.Place, listing.Files, directory.File("new"));
        await download.RunAsync(new WorkLog(), CancellationToken.None);
        await Assert.That(download.Failures).IsEmpty();
        await Assert.That(string.Join('|', await download.FinishAsync())).IsEqualTo(directory.File("new"));
        await Assert.That(Directory.GetFileSystemEntries(directory.Path).Length).IsEqualTo(1);
        var contents = new List<string>();
        foreach (var file in Directory.EnumerateFiles(directory.File("new"), "*", SearchOption.AllDirectories))
        {
            contents.Add(await File.ReadAllTextAsync(file));
        }

        contents.Sort(StringComparer.Ordinal);
        Array.Sort(keys, StringComparer.Ordinal);
        await Assert.That(string.Join('|', contents)).IsEqualTo(string.Join('|', keys));
        await Assert.That(File.Exists(directory.File("new/month=01/A B+C.csv"))).IsTrue();
    }

    /// <summary>A file that changed after it was listed does not stop the others. Databases are opened on their own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangedFilesAreNamed()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        _ = server.Add($"{WebServer.BucketPath}/a.csv", "one");
        _ = server.Add($"{WebServer.BucketPath}/b.csv", "two");
        _ = server.Add($"{WebServer.BucketPath}/c.dbrx", "three");
        var listing = await ListAsync(server, string.Empty, All);
        _ = server.Add($"{WebServer.BucketPath}/a.csv", "four");
        await using var download = new BucketDownload(listing.Place, listing.Files, directory.File("new"));
        await download.RunAsync(new WorkLog(), CancellationToken.None);
        await Assert.That(download.Count).IsEqualTo(Two);
        await Assert.That(new List<BucketFailure>(download.Failures)[0]).IsEqualTo(new("a.csv", "The file was changed after it was listed. List the files again to get the new version."));
        await Assert.That(string.Join('|', await download.FinishAsync())).IsEqualTo($"{directory.File("new")}|{directory.File(Path.Combine("new", "c.dbrx"))}");
        await Assert.That(File.Exists(directory.File("new/a.csv"))).IsFalse();
    }

    /// <summary>Nothing stays when every file fails or the user cancels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnfinishedDownloadsLeaveNothing()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        for (var index = 0; index < Many; index++)
        {
            _ = server.Add($"{WebServer.BucketPath}/{index:D2}.csv", new byte[1000]);
        }

        var listing = await ListAsync(server, string.Empty, All);
        server.CanRead = false;
        await using (var download = new BucketDownload(listing.Place, listing.Files, directory.File("new")))
        {
            var error = await Assert.That(async () => await download.RunAsync(new WorkLog(), CancellationToken.None)).Throws<InputException>();
            await Assert.That(error!.Message).StartsWith("None of the 40 files could be downloaded. The server refused access.");
        }

        server.CanRead = true;
        using var canceling = new CancellationTokenSource();
        await using (var download = new BucketDownload(listing.Place, listing.Files, directory.File("new")))
        {
            var log = new WorkLog(_ => canceling.Cancel());
            await Assert.That(async () => await download.RunAsync(log, canceling.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Writes the names of files.</summary>
    /// <param name="files">Files.</param>
    /// <returns>Names with bars between them.</returns>
    private static string Names(IReadOnlyList<BucketFile> files)
    {
        var names = new List<string>();
        foreach (var file in files)
        {
            names.Add(file.Name);
        }

        return string.Join('|', names);
    }

    /// <summary>Lists the bucket.</summary>
    /// <param name="server">Server.</param>
    /// <param name="prefix">Folder.</param>
    /// <param name="pattern">Pattern.</param>
    /// <returns>The files.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<BucketListing> ListAsync(WebServer server, string prefix, string pattern) =>
        BucketListing.ReadAsync(new(new(server.Address + WebServer.BucketPath), prefix), pattern, new WorkLog(), CancellationToken.None);

    /// <summary>Lists the bucket and expects a refusal.</summary>
    /// <param name="server">Server.</param>
    /// <param name="prefix">Folder.</param>
    /// <param name="pattern">Pattern.</param>
    /// <returns>The message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> RefusalAsync(WebServer server, string prefix, string pattern) => RefusalAsync(server.Address + WebServer.BucketPath, prefix, pattern);

    /// <summary>Lists a bucket and expects a refusal.</summary>
    /// <param name="bucket">Address.</param>
    /// <param name="prefix">Folder.</param>
    /// <param name="pattern">Pattern.</param>
    /// <returns>The message.</returns>
    private static async Task<string> RefusalAsync(string bucket, string prefix = "", string pattern = All) =>
        (await Assert.That(async () => await BucketListing.ReadAsync(new(new(bucket), prefix), pattern, new WorkLog(), CancellationToken.None)).Throws<InputException>())!.Message;
}
