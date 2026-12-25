// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks database links over mutual TLS.</summary>
public sealed class LinkTests
{
    /// <summary>Registered operation.</summary>
    private const string Operation = "read";

    /// <summary>A link runs registered operations, and an untrusted authority is refused.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RunsRegisteredOperation()
    {
        using var directory = new TemporaryDirectory();
        await using var server = LinkServer.Start(new() { [Operation] = "SELECT 42 AS id, NULL AS empty" });
        var client = directory.File("client.pfx");
        var authority = directory.File("root.pem");
        await File.WriteAllBytesAsync(client, server.Certificates.Client.Export(X509ContentType.Pkcs12, LinkCertificates.Password));
        await File.WriteAllTextAsync(authority, server.Certificates.Root.ExportCertificatePem());
        var details = new LinkDetails("localhost", server.Port, client, LinkCertificates.Password, authority, false);
        await using (var session = await LinkSession.OpenAsync(details, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(session, Operation)).IsEqualTo("42|NULL");
        }

        await Assert.That(() => LinkSession.OpenAsync(details with { Authority = string.Empty }, CancellationToken.None)).Throws<AuthenticationException>();
    }
}
