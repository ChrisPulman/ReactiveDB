// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Tests.State.Links;

/// <summary>Checks that nothing is lost or confused when files are damaged, names are equal or certificates are old.</summary>
public sealed class LinkGuardTests
{
    /// <summary>Name of two people.</summary>
    private const string Person = "Ada";

    /// <summary>Name of the shared operation.</summary>
    private const string List = "items.list";

    /// <summary>Validity of the invitations in days.</summary>
    private const int Days = 30;

    /// <summary>First port to try, away from those of other tests.</summary>
    private const int FirstPort = 26_480;

    /// <summary>Longest wait for both clients.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Time between two looks at the clients.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(20);

    /// <summary>Settings that cannot be read are kept, because the next change writes the file again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsDamagedSettings()
    {
        const string damaged = "{ \"Operations\": [ { \"Name\": \"orders.list\"";
        using var directory = new TemporaryDirectory();
        var folder = directory.File(LinkCenter.FolderName);
        await using var session = await SourceFactory.OpenDatabaseAsync(directory.File("shop.dbrx"), true, CancellationToken.None);
        using (var center = new LinkCenter(folder))
        {
            await using var database = center.For(session);
            await database.UpdateAsync(static current => current with { Port = FirstPort });
        }

        await File.WriteAllTextAsync(Directory.GetFiles(folder, "shared-*")[0], damaged);
        using (var center = new LinkCenter(folder))
        {
            await using var database = center.For(session);
            await Assert.That(database.Definition.Value.IsSetUp).IsFalse();
            await database.UpdateAsync(static current => current with { Port = FirstPort + 1 });
        }

        var contents = Array.ConvertAll(Directory.GetFiles(folder, "shared-*"), File.ReadAllText);
        await Assert.That(contents).Contains(damaged);
    }

    /// <summary>Two clients with the same name are two clients.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsClientsWithSameNameApart()
    {
        await using var session = SourceFactory.CreateMemory(1);
        using var center = new LinkCenter(null);
        await using var database = center.For(session);
        const string endless = "SELECT count(*) AS n FROM range(100000000) a, range(100000) b";
        await database.UpdateAsync(static current => current with { Port = LinkAddresses.FreePort(FirstPort), Operations = [new(List, endless, false)] });
        var first = await database.InviteAsync(new(Person, string.Empty, default, default), Days, [LinkAddresses.Localhost]);
        var second = await database.InviteAsync(new(Person, string.Empty, default, default), Days, [LinkAddresses.Localhost]);
        await database.StartAsync();
        await using var one = await LinkSession.OpenAsync(first.Target, first.Identity(), CancellationToken.None);
        await using var two = await LinkSession.OpenAsync(second.Target, second.Identity(), CancellationToken.None);
        using var leaving = new CancellationTokenSource();
        Task[] running = [one.RunAsync(List, leaving.Token), two.RunAsync(List, leaving.Token)];
        using var limit = new CancellationTokenSource(Limit);
        using var timer = new PeriodicTimer(Interval);
        while (database.Connected.Count < running.Length)
        {
            _ = await timer.WaitForNextTickAsync(limit.Token);
        }

        await leaving.CancelAsync();
        await Assert.That(async () => await Task.WhenAll(running)).Throws<OperationCanceledException>();
    }

    /// <summary>A change that arrives after the database was closed says so instead of naming an internal object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesChangesAfterClosing()
    {
        await using var session = SourceFactory.CreateMemory(1);
        using var center = new LinkCenter(null);
        var database = center.For(session);
        await database.DisposeAsync();
        await Assert.That(async () => await database.UpdateAsync(static current => current)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>After a new authority the list says which clients need a new invitation, because their certificates are refused now.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsWhoNeedsNewInvitation()
    {
        await using var session = SourceFactory.CreateMemory(1);
        using var center = new LinkCenter(null);
        await using var database = center.For(session);
        _ = await database.InviteAsync(new(Person, string.Empty, default, default), Days + Days, [LinkAddresses.Localhost]);
        await Assert.That(State()).IsEqualTo("Valid");
        center.Certificates.Renew();
        await Assert.That(State()).IsEqualTo("Valid");
        center.Certificates.Replace();
        await Assert.That(State()).IsEqualTo("Invite again");

        string State()
        {
            var facts = ShareFacts.Read(database, center.Certificates);
            return facts.State(facts.Definition.Clients[0], TimeProvider.System.GetLocalNow());
        }
    }

    /// <summary>An expired authority cannot sign, so it is refused with its date.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesExpiredAuthority()
    {
        using var expired = LinkIssuer.CreateAuthority("Company", TimeProvider.System.GetUtcNow().AddDays(-LinkIssuer.AuthorityDays - 1));
        using var certificates = new LinkCertificates(new(null));
        await Assert.That(() => certificates.Import(expired, null)).ThrowsExactly<InvalidOperationException>().WithMessageContaining("expired on");
    }

    /// <summary>Every usual form of an address replaces the one in the invitation.</summary>
    /// <param name="address">Entered address.</param>
    /// <param name="host">Expected host.</param>
    /// <param name="port">Expected port.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("server.example.com", "server.example.com", LinkAddresses.DefaultPort)]
    [Arguments("server.example.com:7000", "server.example.com", 7000)]
    [Arguments("my_pc:7000", "my_pc", 7000)]
    [Arguments("10.0.0.7:7000", "10.0.0.7", 7000)]
    [Arguments("fe80::1", "fe80::1", LinkAddresses.DefaultPort)]
    [Arguments("[::1]", "::1", LinkAddresses.DefaultPort)]
    [Arguments("[::1]:7000", "::1", 7000)]
    public async Task ReadsAddresses(string address, string host, int port)
    {
        const string password = "abcd-efgh";
        using var directory = new TemporaryDirectory();
        var path = directory.File("ada.rdblink");
        var invitation = new LinkInvitation("Shop", Person, [LinkAddresses.Localhost], LinkAddresses.DefaultPort, string.Empty, string.Empty, [1], [1], default);
        await File.WriteAllBytesAsync(path, LinkInvitationFile.Write(invitation, password));
        var moved = LinkForm.Open(new(new Dictionary<string, object?> { ["kind"] = false, ["invitation"] = path, ["password"] = password, ["address"] = address }));
        await Assert.That(moved.Hosts[0]).IsEqualTo(host);
        await Assert.That(moved.Port).IsEqualTo(port);
    }
}
