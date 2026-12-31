// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Downloads the fixed NuGet contract of every shipping package.</summary>
internal static class ApiBaselines
{
    /// <summary>The released contract used by the compatibility gate.</summary>
    internal const string Version = ReleasedPackage.Version;

    /// <summary>Shared client for the NuGet package service.</summary>
    private static readonly HttpClient Client = new();

    /// <summary>Downloads every shipping package from the pinned release.</summary>
    /// <param name="directory">New, empty directory for the downloaded packages.</param>
    /// <param name="client">Optional transport for deterministic download fixtures.</param>
    /// <returns>Completion after checking every package. The directory comparison fails for missing files.</returns>
    /// <exception cref="InvalidDataException">The destination is not empty or the core digest differs.</exception>
    /// <exception cref="HttpRequestException">NuGet refused a required package request.</exception>
    internal static async Task DownloadAsync(string directory, HttpClient? client = null)
    {
        var destination = new DirectoryInfo(Path.GetFullPath(directory));
        if (!destination.Exists || destination.GetFileSystemInfos().Length != 0)
        {
            throw new InvalidDataException("API baseline downloads require an existing empty directory.");
        }

        foreach (var id in ReleasePackages.Ids)
        {
            if (id == "ReactiveDB")
            {
                continue;
            }

            var lower = id.ToLowerInvariant();
            var address = new Uri($"https://api.nuget.org/v3-flatcontainer/{lower}/{Version}/{lower}.{Version}.nupkg");
            using var response = await (client ?? Client).GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Leave the file absent so the comparison reports every missing ID alongside the other results.
                await Console.Error.WriteLineAsync($"NuGet returned 404 for {id} {Version}.");
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Required NuGet baseline {id} {Version} could not be downloaded: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
            }

            await using var output = new FileStream(Path.Combine(destination.FullName, $"{id}.{Version}.nupkg"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await response.Content.CopyToAsync(output);
        }

        await ReleasedPackage.DownloadAsync(destination.FullName, Version, ReleasedPackage.Digest, client);
    }
}
