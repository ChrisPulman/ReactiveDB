// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Verifies strict semantic release ordering.</summary>
public sealed class ReleaseClientTests
{
    /// <summary>Compares release versions without numeric overflow or malformed tags.</summary>
    /// <param name="candidate">Available version.</param>
    /// <param name="current">Installed version.</param>
    /// <param name="expected">Whether the candidate is newer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1.2.4", "1.2.3", true)]
    [Arguments("1.2.2", "1.2.3", false)]
    [Arguments("1.2.3", "1.2.3", false)]
    [Arguments("1.2.3+new", "1.2.3+old", false)]
    [Arguments("1.2.3", "1.2.3-rc.9", true)]
    [Arguments("1.2.3-rc.10", "1.2.3-rc.9", true)]
    [Arguments("1.2.3-alpha", "1.2.3-1", true)]
    [Arguments("1.2.3-alpha.1", "1.2.3-alpha", true)]
    [Arguments("99999999999999999999.0.0", "2.0.0", true)]
    [Arguments("01.2.4", "1.2.3", false)]
    [Arguments("1.2.4-01", "1.2.3", false)]
    [Arguments("1.2.4+", "1.2.3", false)]
    [Arguments("v1.2.4", "1.2.3", false)]
    [Arguments("1.2", "1.1.0", false)]
    [Arguments("1.2.4/../../file", "1.2.3", false)]
    public async Task OrdersStrictVersions(string candidate, string current, bool expected) =>
        await Assert.That(ReleaseClient.IsNewer(candidate, current)).IsEqualTo(expected);

    /// <summary>Every supported platform selects only its own signed asset.</summary>
    /// <param name="rid">Target runtime.</param>
    /// <param name="extension">Expected archive format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("win-x64", "zip")]
    [Arguments("win-arm64", "zip")]
    [Arguments("linux-x64", "tar.gz")]
    [Arguments("linux-arm64", "tar.gz")]
    [Arguments("osx-x64", "tar.gz")]
    [Arguments("osx-arm64", "tar.gz")]
    public async Task SignedManifestSelection(string rid, string extension)
    {
        const string version = "1.2.3";
        var name = $"ReactiveDB.UI-{version}-{rid}.{extension}";
        var hash = Convert.ToHexStringLower(SHA256.HashData("file"u8));
        var manifest = Encoding.UTF8.GetBytes($$"""
            {"schema":1,"version":"{{version}}","files":[{"rid":"{{rid}}","name":"{{name}}","size":4,"sha256":"{{hash}}"}]}
            """);
        ReleaseManifest.ValidateRuntime(rid);
        await Assert.That(ReleaseManifest.ArchiveName(version, rid)).IsEqualTo(name);
        await Assert.That(ReleaseManifest.Read(manifest, version, rid, name).Hash).IsEqualTo(hash);
        await Assert.That(() => ReleaseManifest.Read(manifest, "2.0.0", rid, name)).Throws<IOException>();
        await Assert.That(() => ReleaseManifest.Read(manifest, version, rid, "other.zip")).Throws<IOException>();
        await Assert.That(() => ReleaseManifest.Read(manifest, version, "missing", name)).Throws<FileNotFoundException>();
    }

    /// <summary>Checks for a changed file even when the length is unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangedFileIsRejected()
    {
        var expected = Convert.ToHexStringLower(SHA256.HashData("original"u8));
        var changed = SHA256.HashData("modified"u8);
        var length = "original"u8.Length;
        await Assert.That(() => ReleaseClient.VerifyDigest(length, length, changed, expected)).Throws<IOException>();
        await Assert.That(() => ReleaseClient.VerifyDigest(length + 1, length, changed, Convert.ToHexStringLower(changed))).Throws<IOException>();
    }

    /// <summary>Untrusted redirects cannot receive a second request.</summary>
    /// <param name="location">Redirect destination.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("http://github.com/")]
    [Arguments("https://github.com.invalid/")]
    [Arguments("https://github.com:8443/")]
    public async Task RedirectsAreConstrained(string location)
    {
        using var handler = new Redirect(new(location));
        using var transport = handler.CreateTransport();
        var client = new ReleaseClient(transport);
        await Assert.That(() => client.FetchAsync("1.0.0", "win-x64", string.Empty, static (_, _) => { }, CancellationToken.None)).Throws<IOException>();
        await Assert.That(handler.Requests).IsEqualTo(1);
        await Assert.That(handler.Anonymous).IsTrue();
    }

    /// <summary>Network failure leaves no cached package.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OfflineRequestReportsFailure()
    {
        using var directory = new TemporaryDirectory();
        using var handler = new Redirect(null);
        using var transport = handler.CreateTransport();
        var client = new ReleaseClient(transport);
        await Assert.That(() => client.FetchAsync("1.0.0", "osx-arm64", directory.Path, static (_, _) => { }, CancellationToken.None)).Throws<IOException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Supplies redirects or a transport error without accessing a network.</summary>
    /// <param name="location">Untrusted destination.</param>
    private sealed class Redirect(Uri? location) : HttpMessageHandler
    {
        /// <summary>Gets the number of requests.</summary>
        internal int Requests { get; private set; }

        /// <summary>Gets a value indicating whether the request carries only a generic agent.</summary>
        internal bool Anonymous { get; private set; }

        /// <summary>Creates a transport scoped to this simulated redirect.</summary>
        /// <returns>A client that sends no network requests.</returns>
        internal HttpClient CreateTransport() => new(this, disposeHandler: false);

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Anonymous = request.Headers.Authorization is null && request.Headers.UserAgent.ToString() == "ReactiveDB-Updater";
            return location is null
                ? Task.FromException<HttpResponseMessage>(new HttpRequestException("Offline"))
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = location } });
        }
    }
}
