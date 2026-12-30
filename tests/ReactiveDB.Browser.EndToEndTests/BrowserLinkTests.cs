// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Playwright;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Runs the WebSocket link client in three browser engines behind a reverse proxy with TLS.</summary>
/// <param name="sample">Published sample.</param>
/// <param name="browsers">Installed browsers.</param>
[ParallelLimiter<BrowserLimit>]
[ClassDataSource<PublishedSample, Browsers>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public sealed class BrowserLinkTests(PublishedSample sample, Browsers browsers)
{
    /// <summary>Upgrades that the proxy refuses after an interruption.</summary>
    private const int UnavailableUpgrades = 2;

    /// <summary>Rows of the host after the permitted command.</summary>
    private const int RowCount = 2;

    /// <summary>Method that waits for a live result.</summary>
    private const string WaitFor = "WaitForAsync";

    /// <summary>Method that executes an operation.</summary>
    private const string Execute = "ExecuteAsync";

    /// <summary>Query, command, live query, denied operation and a new connection after a loss work in the browser.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task LinkWorksBehindTheProxy(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using var context = await browsers.StartAsync(engine, profile.Path);
        var tab = await SignInAsync(context, site);
        _ = await tab.LinkAsync("ConnectAsync", site.LinkAddress, SecureSite.Query);
        await Assert.That(await tab.LinkAsync(WaitFor, SecureSite.FirstText)).IsEqualTo(SecureSite.FirstText);
        await Assert.That(await tab.LinkAsync(Execute, SecureSite.Query)).Contains($"\"{SecureSite.FirstText}\"");

        // The command of the browser arrives in its own live query and in the database of the host.
        _ = await tab.LinkAsync(Execute, SecureSite.Command);
        await Assert.That(await tab.LinkAsync(WaitFor, SecureSite.AddedText)).IsEqualTo($"{SecureSite.FirstText}, {SecureSite.AddedText}");
        await Assert.That(await tab.LinkAsync(Execute, SecureSite.DeniedCommand)).StartsWith("denied: ");
        await Assert.That(await site.Database.Current.QuerySql("SELECT id FROM texts", cancellationToken).CountAsync(cancellationToken)).IsEqualTo(RowCount);

        // The link must connect again by itself, also while the proxy answers with 503.
        await Assert.That(site.Proxy.Interrupt(UnavailableUpgrades)).IsEqualTo(1);
        await site.Database.ExecuteSqlAsync("INSERT INTO texts VALUES (3, 'during the loss')", cancellationToken);
        await Assert.That(await tab.LinkAsync(WaitFor, "during the loss")).IsEqualTo($"{SecureSite.FirstText}, {SecureSite.AddedText}, during the loss");
        await Assert.That(site.Proxy.Refused).IsEqualTo(UnavailableUpgrades);
        await Assert.That(await tab.LinkAsync("States")).Contains("Reconnecting");
        await Assert.That(await tab.LinkAsync(Execute, SecureSite.Query)).Contains("during the loss");
        _ = await tab.LinkAsync("DisconnectAsync");
        await Assert.That(site.Refusals).IsEmpty();
    }

    /// <summary>The host refuses a page of another origin and a browser without a session before the upgrade.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task ForeignPagesAndMissingSessionsAreRefused(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using var context = await browsers.StartAsync(engine, profile.Path);
        var (tab, _) = await SampleTab.OpenAsync(context, site.Address);
        await AssertRefusedAsync(tab, site);
        await Assert.That(string.Join(", ", site.Refusals)).IsEqualTo("session");
        cancellationToken.ThrowIfCancellationRequested();
        tab = await SignInAsync(context, site);
        await Assert.That(await tab.LinkAsync("ProbeAsync", site.LinkAddress)).IsEqualTo("connected");
        var (foreign, _) = await SampleTab.OpenAsync(context, site.ForeignAddress);
        await AssertRefusedAsync(foreign, site);
        await Assert.That(string.Join(", ", site.Refusals)).IsEqualTo("session, origin");
    }

    /// <summary>Gets a session cookie and opens the sample.</summary>
    /// <param name="context">Running browser.</param>
    /// <param name="site">Running site.</param>
    /// <returns>Tab with the sample.</returns>
    private static async Task<SampleTab> SignInAsync(IBrowserContext context, SecureSite site)
    {
        var page = await context.NewPageAsync();
        _ = await page.GotoAsync(new Uri(site.Address, "/sign-in").AbsoluteUri);
        var (tab, _) = await SampleTab.OpenAsync(context, site.Address);
        return tab;
    }

    /// <summary>Requires that one connection attempt of the page fails.</summary>
    /// <param name="tab">Tab with the sample.</param>
    /// <param name="site">Running site.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task AssertRefusedAsync(SampleTab tab, SecureSite site)
    {
        var error = await Assert.That(async () => await tab.LinkAsync("ProbeAsync", site.LinkAddress)).Throws<PlaywrightException>();
        await Assert.That(error!.Message).Contains("The database link WebSocket connection failed.");
    }
}
