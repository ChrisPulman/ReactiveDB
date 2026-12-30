// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Microsoft.Playwright;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Calls the exported methods of the sample in one tab.</summary>
/// <param name="page">Tab with the sample.</param>
internal sealed class SampleTab(IPage page)
{
    /// <summary>Gets the tab.</summary>
    internal IPage Page { get; } = page;

    /// <summary>Opens the sample in a new tab and waits for its check.</summary>
    /// <param name="context">Running browser.</param>
    /// <param name="address">Address of the sample.</param>
    /// <returns>The tab and the confirmed result of the check.</returns>
    internal static async Task<(SampleTab Tab, string Status)> OpenAsync(IBrowserContext context, Uri address)
    {
        var page = await context.NewPageAsync();
        _ = await page.GotoAsync(address.AbsoluteUri);
        var tab = new SampleTab(page);
        return (tab, await tab.StatusAsync());
    }

    /// <summary>Reloads the page and waits for its check.</summary>
    /// <returns>The confirmed result of the check.</returns>
    internal async Task<string> ReloadPageAsync()
    {
        _ = await Page.ReloadAsync();
        return await StatusAsync();
    }

    /// <summary>Calls a method of the storage sample.</summary>
    /// <param name="method">Method name.</param>
    /// <param name="arguments">Arguments.</param>
    /// <returns>Result of the method.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<string> StorageAsync(string method, params object[] arguments) => CallAsync("StorageSample", method, arguments);

    /// <summary>Calls a method of the link sample.</summary>
    /// <param name="method">Method name.</param>
    /// <param name="arguments">Arguments.</param>
    /// <returns>Result of the method.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<string> LinkAsync(string method, params object[] arguments) => CallAsync("LinkSample", method, arguments);

    /// <summary>Calls an exported method.</summary>
    /// <param name="type">Exported type.</param>
    /// <param name="method">Method name.</param>
    /// <param name="arguments">Arguments.</param>
    /// <returns>Result of the method.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Task<string> CallAsync(string type, string method, object[] arguments) =>
        Page.EvaluateAsync<string>("async ([type, method, values]) => await reactivedb[type][method](...values) ?? ''", new object[] { type, method, arguments });

    /// <summary>Waits for the end of the check at the start of the page.</summary>
    /// <returns>Text of the page.</returns>
    private async Task<string> StatusAsync()
    {
        var status = Page.Locator("#status").Filter(new() { HasNotText = "Checking the stored data…" });
        await status.WaitForAsync(new() { Timeout = Browsers.TimeoutMilliseconds });
        return await status.InnerTextAsync();
    }
}
