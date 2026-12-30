// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Downloads the same NuGet release for every shipping package.</summary>
internal static class ApiBaselines
{
    /// <summary>First release containing every shipping package.</summary>
    internal const string Version = "0.1.0-alpha.1";

    /// <summary>Shared NuGet client.</summary>
    private static readonly HttpClient Client = new();

    /// <summary>Downloads all required baselines into a new empty directory.</summary>
    /// <param name="directory">Directory for this comparison.</param>
    /// <returns>Completion after every download.</returns>
    internal static async Task DownloadAsync(string directory)
    {
        foreach (var id in ReleasePackages.Ids)
        {
            var lower = id.ToLowerInvariant();
            var address = new Uri($"https://api.nuget.org/v3-flatcontainer/{lower}/{Version}/{lower}.{Version}.nupkg");
            await Console.Out.WriteLineAsync($"Downloading {id} {Version} from NuGet.org");
            await using var input = await Client.GetStreamAsync(address);
            await using var output = File.Open(Path.Combine(directory, $"{id}.{Version}.nupkg"), FileMode.CreateNew);
            await input.CopyToAsync(output);
        }
    }
}
