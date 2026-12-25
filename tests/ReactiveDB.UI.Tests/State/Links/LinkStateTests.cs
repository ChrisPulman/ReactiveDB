// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Tests.State.Links;

/// <summary>Checks what is stored about shared databases, and how it is protected.</summary>
public sealed class LinkStateTests
{
    /// <summary>Name of an operation.</summary>
    private const string List = "items.list";

    /// <summary>Changed name of the operation.</summary>
    private const string Renamed = "items.all";

    /// <summary>Name of a client.</summary>
    private const string Person = "Ada";

    /// <summary>Validity of the invitations in days.</summary>
    private const int Days = 30;

    /// <summary>First port to try, away from the usual one that other tests use at the same time.</summary>
    private const int FirstPort = 25_480;

    /// <summary>File mode that lets only the owner read and write.</summary>
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Operations, clients and certificates are found again after the application was closed, and other users of the computer cannot read them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsSharedDatabase()
    {
        using var directory = new TemporaryDirectory();
        var (folder, path) = (directory.File(LinkCenter.FolderName), directory.File("shop.dbrx"));
        string? fingerprint;
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None))
        {
            using var center = new LinkCenter(folder);
            await using var database = center.For(session);
            await Assert.That(database.IsStored).IsTrue();
            await database.UpdateAsync(static current => current with { Port = LinkAddresses.FreePort(FirstPort), Operations = [new(List, "SELECT 1", false)] });
            _ = await database.InviteAsync(new(Person, string.Empty, default, default) { Allowed = [List] }, Days, [LinkAddresses.Localhost]);
            await database.StartAsync();
            fingerprint = ShareFacts.Read(database, center.Certificates).Server?.Fingerprint;
        }

        await using (var session = await SourceFactory.OpenDatabaseAsync(path, false, CancellationToken.None))
        {
            using var center = new LinkCenter(folder);
            await using var database = center.For(session);
            await Assert.That(database.IsRunning).IsFalse();
            await Assert.That(database.Definition.Value.Operations[0].Name).IsEqualTo(List);
            await Assert.That(database.Definition.Value.Clients[0].Name).IsEqualTo(Person);
            await Assert.That(ShareFacts.Read(database, center.Certificates).Server?.Fingerprint).IsEqualTo(fingerprint);
            await database.ForgetAsync();
            await Assert.That(center.For(session).Definition.Value.IsSetUp).IsFalse();
        }

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await Assert.That(File.GetUnixFileMode(folder)).IsEqualTo(OwnerOnly | UnixFileMode.UserExecute);
        foreach (var file in Directory.GetFiles(folder))
        {
            await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(OwnerOnly).Because(file);
        }
    }

    /// <summary>A renamed operation stays allowed for its clients, and a removed one leaves their lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsAccessOfRenamedOperation()
    {
        var operation = new SharedOperation(List, "SELECT 1", false);
        var client = new SharedClient(Person, "AB", default, default) { Allowed = [List] };
        var definition = new SharedDefinition("shop.dbrx").With(null, operation).With(client).With(List, operation with { Name = Renamed });
        await Assert.That(definition.Operations.Count).IsEqualTo(1);
        await Assert.That(definition.Clients[0].CanRun(Renamed)).IsTrue();
        await Assert.That(definition.Clients[0].CanRun(List)).IsFalse();
        definition = definition.Without(Renamed);
        await Assert.That(definition.Clients[0].Allowed!.Count).IsEqualTo(0);
        await Assert.That(definition.With(client with { IsRevoked = true }).Clients[0].CanRun(List)).IsFalse();
        await Assert.That(definition.Without(client).Clients.Count).IsEqualTo(0);
    }

    /// <summary>Renewed certificates keep the invitations, and a new authority ends them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenewsCertificates()
    {
        using var certificates = new LinkCertificates(new(null));
        certificates.Ensure();
        var (authority, server) = Read(certificates);
        certificates.Renew();
        var renewed = Read(certificates);
        await Assert.That(renewed.Authority).IsEqualTo(authority);
        await Assert.That(renewed.Server).IsNotEqualTo(server);
        certificates.Replace();
        await Assert.That(Read(certificates).Authority).IsNotEqualTo(authority);
    }

    /// <summary>An authority without its private key can verify clients but not invite them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportsAuthorityWithoutKey()
    {
        using var directory = new TemporaryDirectory();
        var now = TimeProvider.System.GetUtcNow();
        using var authority = LinkIssuer.CreateAuthority("Company", now);
        using var server = LinkIssuer.IssueServer(authority, "server", [LinkAddresses.Localhost], now);
        var path = directory.File("company.crt");
        await File.WriteAllTextAsync(path, authority.ExportCertificatePem());
        using var opened = LinkKeyFile.OpenPublic(path, "the authority");
        using var certificates = new LinkCertificates(new(null));
        await Assert.That(() => certificates.Import(opened, null)).Throws<InvalidOperationException>();
        certificates.Import(opened, server);
        await Assert.That(Read(certificates).Server).IsEqualTo(LinkFingerprint.Of(server));
        await Assert.That(() => certificates.Invite(Person, Days)).Throws<InvalidOperationException>();
    }

    /// <summary>The end of a validity is announced in days before it happens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WarnsBeforeExpiry()
    {
        var now = TimeProvider.System.GetUtcNow();
        await Assert.That(CertificateFacts.Validity(now.AddDays(Days + Days), now)).IsEqualTo("Valid");
        await Assert.That(CertificateFacts.Validity(now.AddDays(1), now)).IsEqualTo("Expires in 1 day");
        await Assert.That(CertificateFacts.Validity(now, now)).IsEqualTo("Expired");
    }

    /// <summary>A remembered connection is found by its address, and forgotten with its private key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemembersConnections()
    {
        using var directory = new TemporaryDirectory();
        using var center = new LinkCenter(directory.File(LinkCenter.FolderName));
        var invitation = new LinkInvitation("Shop", Person, [LinkAddresses.Localhost], LinkAddresses.DefaultPort, string.Empty, string.Empty, [1], [1], default);
        center.Save(invitation);
        await Assert.That(center.Saved().Count).IsEqualTo(1);
        await Assert.That(center.Saved(invitation.Target.Location, invitation.Name)!.Client).IsEqualTo(Person);
        center.Forget(invitation.Target.Location, invitation.Name);
        await Assert.That(center.Saved().Count).IsEqualTo(0);
    }

    /// <summary>Reads the identities of the certificates.</summary>
    /// <param name="certificates">Certificates.</param>
    /// <returns>Fingerprints of the authority and of this computer.</returns>
    private static (string? Authority, string? Server) Read(LinkCertificates certificates) =>
        (CertificateFacts.Of(certificates.Authority())?.Fingerprint, CertificateFacts.Of(certificates.Server())?.Fingerprint);
}
