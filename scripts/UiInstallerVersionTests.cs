// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Tests the order of the versions that Windows Installer compares.</summary>
public sealed class UiInstallerVersionTests
{
    /// <summary>Every release upgrades the ones before it.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task KeepsReleaseOrderAsync()
    {
        string[] releases =
        [
            UiInstaller.OlderVersion, "0.0.1-alpha.1", "0.0.1-alpha.5", "0.0.1-alpha.6", "0.0.1-alpha.10", "0.0.1-alpha.99", "0.0.1-beta.1", "0.0.1-beta.99", "0.0.1-rc.1", "0.0.1-rc.99", "0.0.1",
            "0.0.2-alpha.1", "0.0.2", "0.0.203-rc.99", "0.0.203", "0.1.0-alpha.1", "0.1.0-alpha.2", "0.1.0", "0.255.203", "1.0.0-alpha.1", "1.0.0", "255.255.203",
        ];
        var previous = new Version(0, 0, 0);
        foreach (var release in releases)
        {
            var current = Version.Parse(UiInstallerVersion.Map(release));
            await Assert.That(current).IsGreaterThan(previous);

            // The limits of Windows Installer.
            await Assert.That(current.Major <= byte.MaxValue && current.Minor <= byte.MaxValue && current.Build <= ushort.MaxValue).IsTrue();
            previous = current;
        }
    }

    /// <summary>Documents the numbers, which must never change after a release.</summary>
    /// <param name="release">The release version.</param>
    /// <param name="product">The product version.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("0.0.1-alpha.5", "0.0.325")]
    [Arguments("0.0.1-alpha.6", "0.0.326")]
    [Arguments("0.0.1-beta.1", "0.0.421")]
    [Arguments("0.0.1-rc.1", "0.0.521")]
    [Arguments("0.0.1", "0.0.620")]
    [Arguments("0.1.0-alpha.1", "0.1.1")]
    [Arguments("0.1.0-alpha.2", "0.1.2")]
    [Arguments("1.2.3", "1.2.1260")]
    public async Task MapsVersionsAsync(string release, string product) => await Assert.That(UiInstallerVersion.Map(release)).IsEqualTo(product);

    /// <summary>Refuses versions that would lose their order.</summary>
    /// <param name="release">The release version.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("0.0.204")]
    [Arguments("0.256.0")]
    [Arguments("256.0.0")]
    [Arguments("0.0.99999999999")]
    [Arguments("1.2.3-alpha.100")]
    [Arguments("1.2.3-rc.0")]
    [Arguments("1.2.3-preview.1")]
    [Arguments("1.2.3-alpha")]
    [Arguments("1.2.3+build")]
    [Arguments("1.2.3.4")]
    [Arguments("01.2.3")]
    [Arguments("1.2")]
    [Arguments("")]
    public async Task RefusesUnorderedVersionsAsync(string release) => await Assert.That(() => UiInstallerVersion.Map(release)).Throws<ArgumentException>();
}
