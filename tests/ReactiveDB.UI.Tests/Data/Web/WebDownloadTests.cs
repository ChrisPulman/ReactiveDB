// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Downloads files from a server on this computer.</summary>
public sealed class WebDownloadTests
{
    /// <summary>Path on the server.</summary>
    private const string Remote = "/data/sales.csv";

    /// <summary>Local file.</summary>
    private const string Local = "sales.csv";

    /// <summary>Text of a small file.</summary>
    private const string Text = "id\n1\n";

    /// <summary>Accepted size.</summary>
    private const long Limit = 1L << 30;

    /// <summary>Bytes of a file that needs several parts.</summary>
    private const int Large = 9_000_001;

    /// <summary>Requests that find a file and read its first part.</summary>
    private const int FirstRequests = 2;

    /// <summary>Requests that fail in a row without ending the download.</summary>
    private const int Interruptions = 3;

    /// <summary>Bytes of a file that is larger than the smallest limit.</summary>
    private const int Medium = 3_000_000;

    /// <summary>Makes neighboring blocks of a file different.</summary>
    private const int Block = 251;

    /// <summary>A file arrives in parts, with progress, and only under its final name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesArriveInParts()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var content = Content(Large);
        var web = Source(server.Add(Remote, content));
        var log = new WorkLog();
        await SaveAsync(web, directory.File(Local), log);
        await Assert.That((await File.ReadAllBytesAsync(directory.File(Local))).AsSpan().SequenceEqual(content)).IsTrue();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path).Length).IsEqualTo(1);
        await Assert.That(log.Latest!.Text).IsEqualTo("8.6 MiB of 8.6 MiB");
        await Assert.That(log.Latest.Fraction).IsEqualTo(1);
        foreach (var request in server.Requests)
        {
            await Assert.That(request.Part(Large)!.Value.End - request.Part(Large)!.Value.Start).IsLessThanOrEqualTo(WebReader.LargestPart);
        }
    }

    /// <summary>An empty file and a file from a server without parts arrive as well.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SmallFilesNeedNoParts()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer { SendsParts = false };
        await SaveAsync(Source(server.Add(Remote, Text)), directory.File(Local));
        await SaveAsync(Source(server.Add("/empty.csv", string.Empty)), directory.File("empty.csv"));
        await Assert.That(await File.ReadAllTextAsync(directory.File(Local))).IsEqualTo(Text);
        await Assert.That(new FileInfo(directory.File("empty.csv")).Length).IsEqualTo(0);
    }

    /// <summary>A file that changes during the download is refused, and nothing stays.</summary>
    /// <param name="length">Size of the new version.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Large)]
    [Arguments(100)]
    public async Task ChangedFilesLeaveNothing(int length)
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, Content(Large)));
        var log = new WorkLog(progress =>
        {
            if (server.Files[Remote].Version == "\"v1\"")
            {
                _ = server.Add(Remote, Content(length));
            }
        });
        await Assert.That(await FailureAsync(web, directory, log)).StartsWith("sales.csv was not downloaded. The file on the server was changed while it was downloaded. Nothing was stored.");
    }

    /// <summary>A short interruption does not end the download.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InterruptionsAreRepaired()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, Content(Large)));
        var count = 0;
        server.Before = _ => Interlocked.Increment(ref count) is > FirstRequests and <= FirstRequests + Interruptions ? throw new IOException() : Task.CompletedTask;
        await SaveAsync(web, directory.File(Local));
        await Assert.That((await File.ReadAllBytesAsync(directory.File(Local))).AsSpan().SequenceEqual(Content(Large))).IsTrue();
    }

    /// <summary>A server that does not come back ends the download with its reason.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LostServersAreReported()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, Content(Large)));
        var count = 0;
        server.Before = _ => Interlocked.Increment(ref count) > FirstRequests ? throw new IOException() : Task.CompletedTask;
        var message = await FailureAsync(web, directory);
        await Assert.That(message).StartsWith("sales.csv was not downloaded. The download stopped at 1 MiB of 8.6 MiB.");
        await Assert.That(message).Contains("127.0.0.1 cannot be reached");
    }

    /// <summary>A canceled download leaves nothing, also while the server is silent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledDownloadsLeaveNothing()
    {
        using var directory = new TemporaryDirectory();
        using var canceling = new CancellationTokenSource();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, Content(Large)));
        var version = await web.OpenAsync(CancellationToken.None);
        var count = 0;
        server.Before = async _ =>
        {
            if (Interlocked.Increment(ref count) > 1)
            {
                await canceling.CancelAsync();
                await Task.Delay(Timeout.Infinite, canceling.Token);
            }
        };
        await Assert.That(async () => await WebDownload.SaveAsync(web, version, directory.File(Local), false, new WorkLog(), canceling.Token)).Throws<OperationCanceledException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>A file that appears during the download is never replaced without permission.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewLocalFilesAreKept()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, "new"));
        var version = await web.OpenAsync(CancellationToken.None);
        await File.WriteAllTextAsync(directory.File(Local), "old");
        await Assert.That(async () => await WebDownload.SaveAsync(web, version, directory.File(Local), false, new WorkLog(), CancellationToken.None)).Throws<InputException>();
        await Assert.That(await File.ReadAllTextAsync(directory.File(Local))).IsEqualTo("old");
        await WebDownload.SaveAsync(web, version, directory.File(Local), true, new WorkLog(), CancellationToken.None);
        await Assert.That(await File.ReadAllTextAsync(directory.File(Local))).IsEqualTo("new");
        await Assert.That(Directory.GetFileSystemEntries(directory.Path).Length).IsEqualTo(1);
    }

    /// <summary>A folder that does not exist any more gives the message of the system.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingFoldersAreReported()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var web = Source(server.Add(Remote, "a"));
        await Assert.That(async () => await SaveAsync(web, directory.File("gone/a.csv"))).Throws<DirectoryNotFoundException>();
        await Assert.That(() => FreeDisk.Check(directory.File("gone"), 1)).Throws<InputException>();
        await Assert.That(() => FreeDisk.Check(directory.Path, long.MaxValue)).Throws<InputException>();
        if (OperatingSystem.IsLinux())
        {
            // This folder of the system refuses files even for an administrator. It has no space, so the size is below zero.
            var error = await Assert.That(static () => FreeDisk.Check("/proc", long.MinValue)).Throws<InputException>();
            await Assert.That(error!.Message).IsEqualTo("No file can be stored in /proc. Choose another folder.");
        }

        FreeDisk.Check(directory.Path, 1);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>The own messages of the library become plain sentences when they reach the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LibraryMessagesAreTranslated()
    {
        await using var server = new WebServer();
        var missing = await Assert.That(async () => await HttpObject.OpenAsync(new($"{server.Address}/none.csv"), Limit)).Throws<InvalidDataException>();
        await Assert.That(ErrorText.For(missing!)).StartsWith("The file on the server is not available, has changed or is too large.");
        var refused = await Assert.That(static async () => await HttpObject.OpenAsync(new("http://example.com/a.csv"), Limit)).Throws<ArgumentException>();
        await Assert.That(ErrorText.For(refused!)).StartsWith("This address cannot be used.");
    }

    /// <summary>Every refusal has its own explanation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusalsAreExplained()
    {
        await using var server = new WebServer();
        var address = server.Add(Remote, Content(Medium));
        await Assert.That(await RefusalAsync(address, 1 << 20)).IsEqualTo("The file has 2.9 MiB. The largest accepted size is 1 MiB. Raise it under \"More options\".");
        await Assert.That(await RefusalAsync($"{server.Address}/other.csv")).IsEqualTo("There is no file at this address.");
        var secret = $"{server.Add($"{WebServer.PrivatePath}a.csv", "id\n1")}?X-Amz-Signature=expired-value";
        var refused = await RefusalAsync(secret);
        await Assert.That(refused).StartsWith("The server refused access.");
        await Assert.That(refused).DoesNotContain("expired-value");
        server.Files[Remote] = server.Files[Remote] with { Version = "W/\"weak\"" };
        await Assert.That(await RefusalAsync(address)).Contains("does not tell which version of the file it sends");
        server.SendsParts = false;
        await Assert.That(await RefusalAsync(server.Add(Remote, new byte[WebTrouble.WholeLimit + 1]))).Contains("sends this file only as a whole. That works up to 16");
    }

    /// <summary>Servers that cannot be reached are named.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingServersAreNamed()
    {
        string address;
        await using (var server = new WebServer())
        {
            address = server.Add(Remote, "a");
        }

        await Assert.That(await RefusalAsync(address)).IsEqualTo("127.0.0.1 cannot be reached. Check the address and your connection.");
    }

    /// <summary>A presigned address opens a private file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PresignedAddressesWork()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        await SaveAsync(Source($"{server.Add($"{WebServer.PrivatePath}a.csv", "id\n1")}?{WebServer.Signature}"), directory.File(Local));
        await Assert.That(await File.ReadAllTextAsync(directory.File(Local))).IsEqualTo("id\n1");
    }

    /// <summary>A page for people is not stored as data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WebPagesAreRefused()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var message = await FailureAsync(Source(server.Add(Remote, "\uFEFF\n<!DOCTYPE html><html></html>")), directory);
        await Assert.That(message).StartsWith("sales.csv was not downloaded. This is the address of a web page");
    }

    /// <summary>A download that replaces a private file through a link keeps the link and the rights.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacedFilesKeepTheirRights()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        const UnixFileMode rights = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var (file, link) = (directory.File("private.csv"), directory.File(Local));
        await File.WriteAllTextAsync(file, "old");
        File.SetUnixFileMode(file, rights);
        _ = File.CreateSymbolicLink(link, file);
        var web = Source(server.Add(Remote, Text));
        await WebDownload.SaveAsync(web, await web.OpenAsync(CancellationToken.None), link, true, new WorkLog(), CancellationToken.None);
        await Assert.That(new FileInfo(link).LinkTarget).IsEqualTo(file);
        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo(Text);
        await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(rights);
    }

    /// <summary>A published file opens with its manifest, and a wrong manifest is explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishedFilesNeedTheirManifest()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        await File.WriteAllTextAsync(directory.File("source.csv"), "id\n7\n");
        var (data, manifest) = (new Uri($"{server.Address}/p.csv"), new Uri($"{server.Address}/p.csv.manifest"));
        _ = await new Publication(directory.File("source.csv"), data, manifest).RunAsync(new WorkLog(), CancellationToken.None);
        await SaveAsync(new(data, manifest, Limit), directory.File(Local));
        await Assert.That(await File.ReadAllTextAsync(directory.File(Local))).IsEqualTo("id\n7\n");
        await Assert.That(await RefusalAsync(new(data, new($"{server.Address}/none"), Limit))).StartsWith("There is no manifest at its address.");
        _ = server.Add("/p.csv", "id\n8\n");
        await Assert.That(await RefusalAsync(new(data, manifest, Limit))).StartsWith("The manifest does not belong to this file");
    }

    /// <summary>Creates bytes that differ everywhere.</summary>
    /// <param name="length">Number of bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Content(int length)
    {
        var content = new byte[length];
        for (var index = 0; index < length; index++)
        {
            content[index] = (byte)(index ^ (index / Block));
        }

        return content;
    }

    /// <summary>Creates a source for an address.</summary>
    /// <param name="address">Address.</param>
    /// <returns>The source.</returns>
    private static WebSource Source(string address) => new(WebAddress.Parse(address), null, Limit);

    /// <summary>Downloads a file.</summary>
    /// <param name="web">Source.</param>
    /// <param name="path">Local path.</param>
    /// <param name="log">Receives the progress, or null.</param>
    /// <returns>Completion of the download.</returns>
    private static async Task SaveAsync(WebSource web, string path, WorkLog? log = null) =>
        await WebDownload.SaveAsync(web, await web.OpenAsync(CancellationToken.None), path, false, log ?? new(), CancellationToken.None);

    /// <summary>Downloads a file and expects a failure that leaves nothing.</summary>
    /// <param name="web">Source.</param>
    /// <param name="directory">Empty directory.</param>
    /// <param name="log">Receives the progress, or null.</param>
    /// <returns>The message.</returns>
    private static async Task<string> FailureAsync(WebSource web, TemporaryDirectory directory, WorkLog? log = null)
    {
        var error = await Assert.That(async () => await SaveAsync(web, directory.File(Local), log)).Throws<InputException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
        return error!.Message;
    }

    /// <summary>Asks for a file and expects a refusal.</summary>
    /// <param name="address">Address.</param>
    /// <param name="limit">Accepted size.</param>
    /// <returns>The message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> RefusalAsync(string address, long limit = Limit) => RefusalAsync(new(WebAddress.Parse(address), null, limit));

    /// <summary>Asks for a file and expects a refusal.</summary>
    /// <param name="web">Source.</param>
    /// <returns>The message.</returns>
    private static async Task<string> RefusalAsync(WebSource web) => (await Assert.That(async () => await web.OpenAsync(CancellationToken.None)).Throws<InputException>())!.Message;
}
