// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Verification;

namespace ReactiveDB.Tests;

/// <summary>Checks release drift detection independently of the test host OS.</summary>
public sealed class HostedPlatformReleaseTests
{
    /// <summary>Accepts the Ubuntu release line regardless of the observed point release.</summary>
    /// <param name="metadata">The operating system release metadata.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ID=ubuntu\nVERSION_ID=\"26.04\"\nVERSION=\"26.04.1 LTS\"")]
    [Arguments("VERSION_ID=26.04\nID='ubuntu'\nVERSION=\"26.04.2 LTS\"")]
    public async Task AcceptsQualifiedUbuntuRelease(string metadata) =>
        await Assert.That(HostedPlatformRelease.VerifyUbuntu(metadata.Split('\n'))).IsEqualTo("ubuntu 26.04");

    /// <summary>Rejects distribution or release drift and missing, malformed, or ambiguous metadata.</summary>
    /// <param name="metadata">The operating system release metadata.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ID=debian\nID_LIKE=ubuntu\nVERSION_ID=26.04")]
    [Arguments("ID=ubuntu\nVERSION_ID=24.04")]
    [Arguments("ID=ubuntu\nVERSION_ID=26.10")]
    [Arguments("ID=ubuntu\nVERSION=\"26.04.1 LTS\"")]
    [Arguments("ID=ubuntu\nVERSION_ID=\"26.04")]
    [Arguments("ID=ubuntu\nVERSION_ID=26.04\nVERSION_ID=26.10")]
    public async Task RejectsUnqualifiedUbuntuRelease(string metadata) =>
        await Assert.That(() => HostedPlatformRelease.VerifyUbuntu(metadata.Split('\n'))).Throws<InvalidOperationException>();

    /// <summary>Accepts any qualified macOS product major's point release.</summary>
    /// <param name="productVersion">The product version reported by sw_vers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("26.0")]
    [Arguments("26.7.3")]
    public async Task AcceptsQualifiedMacOSMajor(string productVersion) =>
        await Assert.That(HostedPlatformRelease.VerifyMacOS(productVersion)).IsEqualTo(productVersion);

    /// <summary>Rejects adjacent product majors and malformed versions.</summary>
    /// <param name="productVersion">The product version reported by sw_vers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("25.9.9")]
    [Arguments("27.0")]
    [Arguments("26.7.invalid")]
    [Arguments("")]
    public async Task RejectsUnqualifiedMacOSMajor(string productVersion) =>
        await Assert.That(() => HostedPlatformRelease.VerifyMacOS(productVersion)).Throws<InvalidOperationException>();

    /// <summary>Accepts the qualified Windows roles and builds observed in hosted qualification.</summary>
    /// <param name="server">Whether Windows Server is expected.</param>
    /// <param name="installationType">The InstallationType registry value.</param>
    /// <param name="build">The OS build number.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, "Server", 26_100)]
    [Arguments(false, "Client", 26_200)]
    public async Task AcceptsQualifiedWindowsRelease(bool server, string installationType, int build) =>
        await Assert.That(HostedPlatformRelease.VerifyWindows(server, installationType, build)).IsEqualTo($"Windows {installationType} build {build}");

    /// <summary>Rejects role swaps, Server Core, missing roles and adjacent build lines.</summary>
    /// <param name="server">Whether Windows Server is expected.</param>
    /// <param name="installationType">The InstallationType registry value.</param>
    /// <param name="build">The OS build number.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, "Client", 26_100)]
    [Arguments(true, "Server Core", 26_100)]
    [Arguments(true, "server", 26_100)]
    [Arguments(true, null, 26_100)]
    [Arguments(true, "Server", 20_348)]
    [Arguments(true, "Server", 26_200)]
    [Arguments(false, "Server", 26_200)]
    [Arguments(false, "Client", 26_100)]
    [Arguments(false, "Client", 26_300)]
    public async Task RejectsUnqualifiedWindowsRelease(bool server, string? installationType, int build) =>
        await Assert.That(() => HostedPlatformRelease.VerifyWindows(server, installationType, build)).Throws<InvalidOperationException>();
}
