// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB.Verification;

/// <summary>Finds and downloads the newest released version of each shipping package.</summary>
internal static class ApiBaselines
{
    /// <summary>Largest page that the release service returns.</summary>
    private const int PageSize = 100;

    /// <summary>Release list of the public repository.</summary>
    private const string Releases = "https://api.github.com/repos/ChrisPulman/ReactiveDB/releases";

    /// <summary>Certificate that signs the release assets.</summary>
    private const string Signer = "B306DD8211C841AE0E98FFF3AFEDDDD4B0930FAF6259CF1BD513F04496694590";

    /// <summary>Shared client for the release and package services.</summary>
    private static readonly HttpClient Client = CreateClient();

    /// <summary>Downloads one baseline for each package that a published release contains.</summary>
    /// <param name="directory">New, empty directory for the downloaded packages.</param>
    /// <returns>Completion after every download. A package without a file in the directory was never released.</returns>
    /// <exception cref="InvalidDataException">The latest release lacks the core package, or a download is not the released file.</exception>
    /// <exception cref="HttpRequestException">A service refused a request.</exception>
    internal static async Task DownloadAsync(string directory)
    {
        var releases = await ReadReleasesAsync();
        if (releases is not [var latest, ..] || !latest.Assets.ContainsKey(FileName(ReleasePackages.Ids[0], latest.Version)))
        {
            throw new InvalidDataException("The latest published release has no core package.");
        }

        foreach (var id in ReleasePackages.Ids)
        {
            // A package can be absent from the latest release. Its contract is then the newest release that has it.
            if (releases.Find(release => release.Assets.ContainsKey(FileName(id, release.Version))) is not { } release)
            {
                continue;
            }

            var name = FileName(id, release.Version);
            await DownloadPackageAsync(id.ToLowerInvariant(), release.Version, release.Assets[name], Path.Combine(directory, name));
        }
    }

    /// <summary>Creates the client. The release service requires a client name.</summary>
    /// <returns>The shared client.</returns>
    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new("api-compatibility-check", "1.0"));
        return client;
    }

    /// <summary>Forms the archive name of a package.</summary>
    /// <param name="id">Package ID.</param>
    /// <param name="version">Package version.</param>
    /// <returns>File name.</returns>
    private static string FileName(string id, string version) => $"{id}.{version}.nupkg";

    /// <summary>Reads all published releases, newest first, including prereleases.</summary>
    /// <returns>Versions with their assets.</returns>
    private static async Task<List<Release>> ReadReleasesAsync()
    {
        var releases = new List<Release>();
        var count = PageSize;
        for (var page = 1; count == PageSize; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Releases}?per_page={PageSize}&page={page}");
            if (Environment.GetEnvironmentVariable("GH_TOKEN") is { Length: > 0 } token)
            {
                request.Headers.Authorization = new("Bearer", token);
            }

            using var response = await Client.SendAsync(request);
            using var document = JsonDocument.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync());
            count = document.RootElement.GetArrayLength();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (!entry.GetProperty("draft").GetBoolean() && entry.GetProperty("published_at").ValueKind == JsonValueKind.String)
                {
                    releases.Add(ReadRelease(entry));
                }
            }
        }

        releases.Sort(static (left, right) => right.Published.CompareTo(left.Published));
        return releases;
    }

    /// <summary>Reads one release.</summary>
    /// <param name="entry">Release object.</param>
    /// <returns>Its version, date and assets.</returns>
    private static Release ReadRelease(JsonElement entry)
    {
        var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        foreach (var asset in entry.GetProperty(nameof(assets)).EnumerateArray())
        {
            assets.Add(asset.GetProperty("name").GetString()!, new(asset.GetProperty("browser_download_url").GetString()!, asset.GetProperty("digest").GetString()));
        }

        return new(entry.GetProperty("tag_name").GetString()!.TrimStart('v'), entry.GetProperty("published_at").GetDateTimeOffset(), assets);
    }

    /// <summary>Downloads a package from the package service, or its signed release asset while the service has not indexed it.</summary>
    /// <param name="id">Lowercase package ID.</param>
    /// <param name="version">Released version.</param>
    /// <param name="asset">Signed release asset.</param>
    /// <param name="path">New file.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidDataException">The asset has another digest or signer.</exception>
    /// <exception cref="InvalidOperationException">The signature check cannot start.</exception>
    private static async Task DownloadPackageAsync(string id, string version, Asset asset, string path)
    {
        var lower = version.ToLowerInvariant();
        using var indexed = await Client.GetAsync(new Uri($"https://api.nuget.org/v3-flatcontainer/{id}/{lower}/{id}.{lower}.nupkg"));
        if (indexed.StatusCode != HttpStatusCode.NotFound)
        {
            await File.WriteAllBytesAsync(path, await indexed.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync());
            return;
        }

        await Console.Out.WriteLineAsync($"NuGet has not indexed {id} {version}. Checking the signed release asset.");
        var bytes = await Client.GetByteArrayAsync(new Uri(asset.Address));
        if (asset.Digest is not ['s', 'h', 'a', '2', '5', '6', ':', .. var digest] || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(digest)))
        {
            throw new InvalidDataException($"The release asset of {id} {version} does not match its digest.");
        }

        await File.WriteAllBytesAsync(path, bytes);
        using var process = Process.Start(new ProcessStartInfo("dotnet", ["nuget", "verify", path, "--all", "--certificate-fingerprint", Signer]) { UseShellExecute = false })
            ?? throw new InvalidOperationException("Unable to start dotnet.");
        var status = await process.WaitForExitStatusAsync();
        if (status.Signal is not null || status.Canceled || status.ExitCode != 0)
        {
            throw new InvalidDataException($"The release asset of {id} {version} has no valid signature.");
        }
    }

    /// <summary>A published release.</summary>
    /// <param name="Version">Package version.</param>
    /// <param name="Published">Publication time.</param>
    /// <param name="Assets">Assets by file name.</param>
    private sealed record Release(string Version, DateTimeOffset Published, Dictionary<string, Asset> Assets);

    /// <summary>A release asset.</summary>
    /// <param name="Address">Download address.</param>
    /// <param name="Digest">Published digest, if known.</param>
    private sealed record Asset(string Address, string? Digest);
}
