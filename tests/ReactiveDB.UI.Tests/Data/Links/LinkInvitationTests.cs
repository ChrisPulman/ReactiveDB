// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks certificates, their files and invitations.</summary>
public sealed class LinkInvitationTests
{
    /// <summary>Password of the test files.</summary>
    private const string Password = "long enough";

    /// <summary>Address of the test server.</summary>
    private const string Address = "127.0.0.1";

    /// <summary>Validity of the test client in days.</summary>
    private const int ClientDays = 30;

    /// <summary>Digits of a fingerprint without spaces.</summary>
    private const int FingerprintLength = 64;

    /// <summary>An invitation file opens the database for its receiver, and only with its password.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvitationOpensDatabase()
    {
        using var directory = new TemporaryDirectory();
        var operation = new SharedOperation("one", "SELECT 1 AS id", false);
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (client, identity) = fixture.Invite("Ada Ünal, \"first\"");
        fixture.Update(operation);
        var path = directory.File($"ada{LinkInvitationFile.Extension}");
        using (identity)
        {
            var invitation = new LinkInvitation(
                "Shop",
                client.Name,
                [Address],
                fixture.Host.Port,
                LinkAddresses.Localhost,
                "AB",
                identity.Authorities![0].RawData,
                LinkKeyFile.Write(identity.Certificate, string.Empty),
                client.Expires);
            await File.WriteAllBytesAsync(path, LinkInvitationFile.Write(invitation, Password));
        }

        await Assert.That(() => LinkInvitationFile.Read(path, Password[1..])).Throws<CryptographicException>().WithMessageContaining("password does not fit");
        var read = LinkInvitationFile.Read(path, $" {Password} ");
        await Assert.That(read.Client).IsEqualTo(client.Name);
        await Assert.That(read.Expires).IsEqualTo(client.Expires);
        await using var session = await LinkSession.OpenAsync(read.Target, read.Identity(), CancellationToken.None);
        await Assert.That(session.Name).IsEqualTo("Shop");
        await Assert.That(await SessionReader.TextAsync(session, operation.Name)).IsEqualTo("1");

        var bytes = await File.ReadAllBytesAsync(path);
        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(path, bytes);
        await Assert.That(() => LinkInvitationFile.Read(path, Password)).Throws<CryptographicException>();
        await File.WriteAllTextAsync(path, "something else");
        await Assert.That(() => LinkInvitationFile.Read(path, Password)).Throws<InvalidDataException>().WithMessageContaining("not an invitation");
        await Assert.That(() => LinkInvitationFile.Read(directory.File("none"), Password)).Throws<FileNotFoundException>();
    }

    /// <summary>An invitation with the right password and wrong contents is explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteInvitationsAreExplained()
    {
        const int port = 5000;
        const int impossiblePort = 70_000;
        using var directory = new TemporaryDirectory();
        var path = directory.File($"broken{LinkInvitationFile.Extension}");
        var valid = new LinkInvitation("Shop", "Ada", [Address], port, string.Empty, string.Empty, [], [1], DateTimeOffset.MaxValue);
        LinkInvitation[] broken =
        [
            null!,
            valid with { Name = null! },
            valid with { Hosts = null! },
            valid with { Hosts = [] },
            valid with { Hosts = [string.Empty] },
            valid with { Port = 0 },
            valid with { Port = impossiblePort },
            valid with { Authority = null! },
            valid with { Key = [] },
        ];
        await File.WriteAllBytesAsync(path, LinkInvitationFile.Write(valid, Password));
        await Assert.That(LinkInvitationFile.Read(path, Password).Name).IsEqualTo(valid.Name);
        foreach (var invitation in broken)
        {
            await File.WriteAllBytesAsync(path, LinkInvitationFile.Write(invitation, Password));
            await Assert.That(() => LinkInvitationFile.Read(path, Password)).Throws<InvalidDataException>().WithMessageContaining("is not an invitation that this version can read");
        }
    }

    /// <summary>An invitation with damaged certificates says so, and names the database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedCertificatesAreExplained()
    {
        const int port = 5000;
        const string problem = "A certificate in the invitation to Shop is damaged";
        using var authority = LinkIssuer.CreateAuthority("Ada's computer", TimeProvider.System.GetUtcNow());
        var key = LinkKeyFile.Write(authority, string.Empty);
        var broken = new LinkInvitation("Shop", "Ada", [Address], port, string.Empty, string.Empty, [], [1], DateTimeOffset.MaxValue);
        await Assert.That(broken.Identity).Throws<InvalidDataException>().WithMessageContaining(problem);
        broken = broken with { Authority = [1], Key = key };
        await Assert.That(broken.Identity).Throws<InvalidDataException>().WithMessageContaining(problem);
    }

    /// <summary>Certificates never outlive their authority, keep their names and survive an export.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IssuesCertificates()
    {
        using var directory = new TemporaryDirectory();
        var now = TimeProvider.System.GetUtcNow();
        using var authority = LinkIssuer.CreateAuthority("Ada's computer", now);
        using var client = LinkIssuer.IssueClient(authority, "Ada", LinkIssuer.AuthorityDays + 1, now);
        await Assert.That(client.NotAfter).IsEqualTo(authority.NotAfter);
        using var normal = LinkIssuer.IssueClient(authority, "Ada", ClientDays, now);
        await Assert.That((normal.NotAfter.ToUniversalTime() - now.UtcDateTime).TotalDays).IsBetween(ClientDays - 1, ClientDays);
        using var server = LinkIssuer.IssueServer(authority, "pc", ["pc", "192.168.0.5"], now);
        await Assert.That(server.MatchesHostname("pc")).IsTrue();
        await Assert.That(server.MatchesHostname("192.168.0.5")).IsTrue();
        await Assert.That(server.MatchesHostname("other")).IsFalse();
        var path = directory.File("client.pfx");
        await File.WriteAllBytesAsync(path, LinkKeyFile.Write(client, Password));
        await Assert.That(() => LinkKeyFile.Open(path, Password[1..])).Throws<CryptographicException>().WithMessageContaining("Check its password");
        using var opened = LinkKeyFile.Open(path, Password);
        await Assert.That(LinkFingerprint.Of(opened)).IsEqualTo(LinkFingerprint.Of(client));
        await Assert.That(LinkFingerprint.Of(client).Length).IsEqualTo(FingerprintLength);
        await Assert.That(LinkFingerprint.Grouped("ABCDEF")).IsEqualTo("ABCD EF");
        await File.WriteAllTextAsync(path, client.ExportCertificatePem());
        using var certificate = LinkKeyFile.OpenPublic(path, "a certificate");
        await Assert.That(certificate.HasPrivateKey).IsFalse();
    }

    /// <summary>Passwords differ and are long enough, and a used port is not suggested.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuggestsPasswordsAndPorts()
    {
        await Assert.That(LinkInvitationFile.CreatePassword()).IsNotEqualTo(LinkInvitationFile.CreatePassword());
        await Assert.That(LinkInvitationFile.CreatePassword().Length).IsGreaterThan(LinkInvitationFile.MinimumPassword);
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        await Assert.That(LinkAddresses.FreePort(fixture.Host.Port)).IsNotEqualTo(fixture.Host.Port);
        await Assert.That(LinkAddresses.Hosts(true)[0]).IsEqualTo(LinkAddresses.Localhost);
        await Assert.That(LinkAddresses.Hosts(false).Count).IsGreaterThan(0);
    }

    /// <summary>The list of activities keeps its length and forgets the oldest entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActivityIsBounded()
    {
        using var activity = new LinkActivity();
        for (var index = 0; index < LinkActivity.Capacity + 1; index++)
        {
            activity.Add(new(default, "Ada", string.Empty, "one", index, default, "OK", false));
        }

        var latest = activity.Latest();
        await Assert.That(latest.Length).IsEqualTo(LinkActivity.Capacity);
        await Assert.That(latest[0].Rows).IsEqualTo(LinkActivity.Capacity);
        await Assert.That(latest[^1].Rows).IsEqualTo(1);
        await Assert.That(activity.Total).IsEqualTo(LinkActivity.Capacity + 1);
        activity.Clear();
        await Assert.That(activity.Latest().Length).IsEqualTo(0);
    }
}
