// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Publishes files to a server on this computer.</summary>
public sealed class PublicationTests
{
    /// <summary>Path of the file.</summary>
    private const string Data = "/public/sales.csv";

    /// <summary>Path of the manifest.</summary>
    private const string Manifest = "/public/sales.csv.manifest";

    /// <summary>Content of the file.</summary>
    private const string Content = "id\n1\n";

    /// <summary>The file and its manifest arrive, and readers can use them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesArePublished()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var log = new WorkLog();
        await Assert.That(await (await CreateAsync(server, directory)).RunAsync(log, CancellationToken.None)).IsEqualTo(Content.Length);
        await Assert.That(Encoding.UTF8.GetString(server.Files[Data].Content)).IsEqualTo(Content);
        await Assert.That(server.Files.ContainsKey(Manifest)).IsTrue();
        await Assert.That(log.Latest!.Text).IsEqualTo("5 bytes of 5 bytes");
    }

    /// <summary>A file at one of the addresses is never replaced, and nothing is uploaded.</summary>
    /// <param name="taken">Path of the existing file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Data)]
    [Arguments(Manifest)]
    public async Task ExistingFilesAreKept(string taken)
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        _ = server.Add(taken, "old");
        var message = await FailureAsync(await CreateAsync(server, directory));
        await Assert.That(message).IsEqualTo($"There is already a file at {server.Address}{taken}. Published files are never replaced. Choose a new name.");
        await Assert.That(server.Files.Count).IsEqualTo(1);
        await Assert.That(Encoding.UTF8.GetString(server.Files[taken].Content)).IsEqualTo("old");
    }

    /// <summary>A lost confirmation of the manifest is no failure, because the file can be read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LostConfirmationsAreChecked()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer { Stored = static request => request.Path == Manifest ? throw new IOException() : Task.CompletedTask };
        await Assert.That(await (await CreateAsync(server, directory)).RunAsync(new WorkLog(), CancellationToken.None)).IsEqualTo(Content.Length);
    }

    /// <summary>A file without a manifest is explained with the next step.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HalfPublicationsAreExplained()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer { Stored = static _ => throw new IOException() };
        var message = await FailureAsync(await CreateAsync(server, directory));
        await Assert.That(message).StartsWith("The file was stored, but its manifest was not");
        await Assert.That(message).Contains("Use new addresses for the next attempt.");
    }

    /// <summary>A server that only accepts uploads cannot tell what it has stored, so the message does not claim anything.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownResultsAreAdmitted()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer { CanRead = false, Stored = static _ => throw new IOException() };
        var publication = await CreateAsync(server, directory, "?X-Amz-Signature=secret");
        var message = await FailureAsync(publication);
        await Assert.That(message).StartsWith("The server did not confirm the upload, and nobody can tell from here");
        await Assert.That(message).DoesNotContain("secret");
        server.Stored = null;
        server.Files.Clear();
        await Assert.That(await publication.RunAsync(new WorkLog(), CancellationToken.None)).IsEqualTo(Content.Length);
    }

    /// <summary>A refused upload stores nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusedUploadsStoreNothing()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer { Before = static request => request.Method == "PUT" ? throw new IOException() : Task.CompletedTask };
        await Assert.That(await FailureAsync(await CreateAsync(server, directory))).StartsWith("The server did not accept the file, and nothing was published.");
        await Assert.That(server.Files).IsEmpty();
    }

    /// <summary>A canceled upload tells that the server may have the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledUploadsAreExplained()
    {
        using var directory = new TemporaryDirectory();
        using var canceling = new CancellationTokenSource();
        Func<WebRequest, Task> hold = async _ =>
        {
            await canceling.CancelAsync();
            await Task.Delay(Timeout.Infinite, canceling.Token);
        };
        await using var server = new WebServer { Stored = hold };
        var publication = await CreateAsync(server, directory);
        var error = await Assert.That(async () => await publication.RunAsync(new WorkLog(), canceling.Token)).Throws<InputException>();
        await Assert.That(error!.Message).StartsWith("Canceled. The server may have stored the file already.");
    }

    /// <summary>Creates a file and its new addresses.</summary>
    /// <param name="server">Server.</param>
    /// <param name="directory">Directory for the file.</param>
    /// <param name="query">End of the addresses.</param>
    /// <returns>The publication.</returns>
    private static async Task<Publication> CreateAsync(WebServer server, TemporaryDirectory directory, string query = "")
    {
        await File.WriteAllTextAsync(directory.File("sales.csv"), Content);
        return new(directory.File("sales.csv"), new($"{server.Address}{Data}{query}"), new($"{server.Address}{Manifest}{query}"));
    }

    /// <summary>Publishes a file and expects a failure.</summary>
    /// <param name="publication">Publication.</param>
    /// <returns>The message.</returns>
    private static async Task<string> FailureAsync(Publication publication) =>
        (await Assert.That(async () => await publication.RunAsync(new WorkLog(), CancellationToken.None)).Throws<InputException>())!.Message;
}
