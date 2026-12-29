// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Tests.Data.Native;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks database links over mutual TLS.</summary>
public sealed class LinkTests
{
    /// <summary>Registered query.</summary>
    private const string Read = "read";

    /// <summary>Registered command.</summary>
    private const string Add = "items.add";

    /// <summary>Host name in the server certificate.</summary>
    private const string Host = "localhost";

    /// <summary>Reserved name of the list of operations.</summary>
    private const string ListOperation = "reactivedb.operations";

    /// <summary>A link lists and runs the operations of its server.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAndRunsOperations()
    {
        using var directory = new TemporaryDirectory();
        var queries = new Dictionary<string, string>
        {
            [Read] = "SELECT 42 AS id, 1.5 AS price, NULL AS empty, true AS flag",
            ["broken"] = "SELECT * FROM missing",
            [ListOperation] = "SELECT * FROM (VALUES ('read', 'query', 'All rows'), ('items.add', 'command', NULL)) AS v(name, kind, description)",
        };
        await using var server = LinkServer.Start(queries, new() { [Add] = "CREATE TABLE added (id INTEGER)" });
        await using var session = await LinkSession.OpenAsync(await DetailsAsync(server, directory), CancellationToken.None);
        await Assert.That(session.ListsOperations).IsTrue();
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(items[Read]).IsEqualTo(new(CatalogKind.Operation, Read, null, "All rows"));
        await Assert.That(items[Add].Detail).IsEqualTo("command");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items[Read]))).IsEqualTo("42|1.5|NULL|true");
        await using var channel = session.OpenChannel();
        await Assert.That(await ScriptReader.RunAsync(channel, "-- both\nread; items.add\nread")).IsEqualTo("42|1.5|NULL|true / affected 0 / 42|1.5|NULL|true");
        await Assert.That(() => ScriptReader.RunAsync(channel, "SELECT 1")).Throws<ArgumentException>().WithMessageContaining("name of an operation");
        await Assert.That(() => ScriptReader.RunAsync(channel, "unknown")).Throws<UnauthorizedAccessException>().WithMessageContaining("'unknown'");

        // The server does not list this name, so it could be a command.
        await Assert.That(() => ScriptReader.RunAsync(channel, "broken")).Throws<UncertainCommandException>().WithMessageContaining("localhost did not confirm 'broken'");
        await Assert.That(await ScriptReader.RunAsync(channel, Read)).IsNotEmpty();
    }

    /// <summary>A command whose answer was lost may have been executed, whatever the server answers afterwards, and it is not sent again.</summary>
    /// <param name="losses">Connections without an answer. The first one runs the command, and the next two ask the server what happened.</param>
    /// <param name="message">Beginning of the explanation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, "localhost did not confirm 'items.add'.")]
    [Arguments(3, "The answer to 'items.add' was lost.")]
    public async Task ReportsUncertainCommands(int losses, string message)
    {
        using var directory = new TemporaryDirectory();
        var queries = new Dictionary<string, string>
        {
            [ListOperation] = "SELECT * FROM (VALUES ('items.add', 'command', NULL)) AS v(name, kind, description)",
            [Read] = "SELECT count(*) AS n FROM items",
        };
        await using var server = LinkServer.Start(queries, new() { [Add] = "INSERT INTO items VALUES (1)" });
        _ = await server.Database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
        await using var session = await LinkSession.OpenAsync(await DetailsAsync(server, directory), CancellationToken.None);
        await using var channel = session.OpenChannel();
        server.LoseAnswers(losses);
        var error = await Assert.That(() => ScriptReader.RunAsync(channel, Add)).ThrowsException();
        await Assert.That(error!.Message).StartsWith($"{message} The command may have been executed, so check the data before you run it again.");
        await Assert.That(error.Message).DoesNotContain("try again");
        await Assert.That(await SessionReader.TextAsync(session, Read)).IsEqualTo("1");
    }

    /// <summary>A server without a list still accepts names that the user knows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsKnownNames()
    {
        using var directory = new TemporaryDirectory();
        await using var server = LinkServer.Start(new() { [Read] = "SELECT 42 AS id, NULL AS empty" });
        await using var session = await LinkSession.OpenAsync(await DetailsAsync(server, directory), CancellationToken.None);
        await Assert.That(session.ListsOperations).IsFalse();
        await Assert.That((await SessionReader.ItemsAsync(session, null)).Count).IsEqualTo(0);
        await Assert.That(await SessionReader.TextAsync(session, Read)).IsEqualTo("42|NULL");

        await using var failing = LinkServer.Start(new() { [Read] = "SELECT 1 AS id", [ListOperation] = "SELECT * FROM missing" });
        await using var other = await LinkSession.OpenAsync(await DetailsAsync(failing, directory), CancellationToken.None);
        await Assert.That(other.ListsOperations).IsFalse();
    }

    /// <summary>A connection fails with an explanation when an identity cannot be verified or nothing answers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsFailures()
    {
        using var directory = new TemporaryDirectory();
        await using var server = LinkServer.Start(new() { [Read] = "SELECT 42 AS id" });
        var details = await DetailsAsync(server, directory);
        await FailsAsync<AuthenticationException>(details with { Authority = string.Empty }, "identity of localhost");
        await FailsAsync<AuthenticationException>(details with { Host = "127.0.0.1" }, "check the address and the certificate authority");
        await FailsAsync<CryptographicException>(details with { Password = "wrong" }, "password");
        await FailsAsync<CryptographicException>(details with { Authority = details.Certificate }, "authority");
        await FailsAsync<FileNotFoundException>(details with { Certificate = directory.File("none.pfx") }, "does not exist");
        using var others = new LinkCertificates();
        var foreign = directory.File("foreign.pfx");
        await File.WriteAllBytesAsync(foreign, others.Client.Export(X509ContentType.Pkcs12, LinkCertificates.Password));
        await FailsAsync<AuthenticationException>(details with { Certificate = foreign }, "refused the client certificate");
        await FailsAsync<IOException>(details with { Port = 1 }, "cannot be reached");
    }

    /// <summary>Requires that opening fails.</summary>
    /// <typeparam name="T">Expected error.</typeparam>
    /// <param name="details">Connection settings.</param>
    /// <param name="message">Expected part of the message.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task FailsAsync<T>(LinkDetails details, string message)
        where T : Exception => await Assert.That(() => LinkSession.OpenAsync(details, CancellationToken.None)).Throws<T>().WithMessageContaining(message);

    /// <summary>Writes the certificates and describes the server.</summary>
    /// <param name="server">Running server.</param>
    /// <param name="directory">Directory for the certificates.</param>
    /// <returns>Connection settings.</returns>
    private static async Task<LinkDetails> DetailsAsync(LinkServer server, TemporaryDirectory directory)
    {
        var client = directory.File("client.pfx");
        var authority = directory.File("root.pem");
        await File.WriteAllBytesAsync(client, server.Certificates.Client.Export(X509ContentType.Pkcs12, LinkCertificates.Password));
        await File.WriteAllTextAsync(authority, server.Certificates.Root.ExportCertificatePem());
        return new(Host, server.Port, client, LinkCertificates.Password, authority, false);
    }
}
