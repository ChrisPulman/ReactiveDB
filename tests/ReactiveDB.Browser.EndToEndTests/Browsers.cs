// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Playwright;
using TUnit.Core.Interfaces;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Starts the installed browsers without a window.</summary>
[System.Diagnostics.DebuggerDisplay("Started = {_playwright != null}")]
public sealed class Browsers : IAsyncInitializer, IAsyncDisposable
{
    /// <summary>Name of the Chromium engine.</summary>
    internal const string Chromium = "chromium";

    /// <summary>Name of the Firefox engine.</summary>
    internal const string Firefox = "firefox";

    /// <summary>Name of the WebKit engine.</summary>
    internal const string WebKit = "webkit";

    /// <summary>Limit of a stalled test in milliseconds.</summary>
    internal const int TimeoutMilliseconds = 180_000;

    /// <summary>Total storage of the limited Firefox. One site can use 10 MB of it.</summary>
    private const int FirefoxStorageKilobytes = 20 * 1024;

    /// <summary>Protocol driver.</summary>
    private IPlaywright? _playwright;

    /// <summary>Firefox with a small storage, closed with this fixture.</summary>
    private IBrowser? _limitedFirefox;

    /// <inheritdoc/>
    public async Task InitializeAsync() => _playwright = await Playwright.CreateAsync();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_limitedFirefox is not null)
        {
            await _limitedFirefox.DisposeAsync();
        }

        _playwright?.Dispose();
    }

    /// <summary>Starts a browser with its own profile on disk.</summary>
    /// <param name="engine">Engine name.</param>
    /// <param name="profile">Profile directory. A second start with it continues the profile.</param>
    /// <returns>The browser, which closes with its context.</returns>
    internal async Task<IBrowserContext> StartAsync(string engine, string profile)
    {
        var context = await _playwright![engine].LaunchPersistentContextAsync(profile, new()
        {
            // The proxy has a certificate that only this test knows.
            IgnoreHTTPSErrors = true,

            // This channel is the complete browser. The default without a window is a reduced one.
            Channel = engine == Chromium ? Chromium : null,
        });
        return await PrepareAsync(engine, context);
    }

    /// <summary>Starts Firefox with a small storage. It ignores this setting together with a profile directory.</summary>
    /// <returns>A context of its own.</returns>
    internal async Task<IBrowserContext> StartLimitedFirefoxAsync()
    {
        Dictionary<string, object> settings = [];
        settings["dom.quotaManager.temporaryStorage.fixedLimit"] = FirefoxStorageKilobytes;
        _limitedFirefox = await _playwright!.Firefox.LaunchAsync(new() { FirefoxUserPrefs = settings });
        return await PrepareAsync(Firefox, await _limitedFirefox.NewContextAsync(new() { IgnoreHTTPSErrors = true }));
    }

    /// <summary>Sets the deadline of all actions and records the version.</summary>
    /// <param name="engine">Engine name.</param>
    /// <param name="context">Running browser.</param>
    /// <returns>The same browser.</returns>
    private static async Task<IBrowserContext> PrepareAsync(string engine, IBrowserContext context)
    {
        context.SetDefaultTimeout(TimeoutMilliseconds);
        await Console.Out.WriteLineAsync($"Browser: {engine} {context.Browser?.Version}");
        return context;
    }
}
