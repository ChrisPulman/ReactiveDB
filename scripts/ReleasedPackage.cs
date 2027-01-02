// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Shared official release pins for storage and API verification.</summary>
internal static class ReleasedPackage
{
    /// <summary>Core package release.</summary>
    internal const string Version = "0.1.0-alpha.2";

    /// <summary>Digest of the NuGet.org package, including its repository signature.</summary>
    internal const string Digest = "82084F043BF27BE80FAA3F5A099CF56A261D7488B19C169B08177749E85CF989";

    /// <summary>Shared release transport.</summary>
    internal static readonly HttpClient Client = new(new DownloadRetryHandler(new SocketsHttpHandler(), TimeSpan.FromSeconds(FirstDelaySeconds))) { Timeout = TimeSpan.FromMinutes(DownloadMinutes) };

    /// <summary>Pause after the first failed download. All pauses together last about one minute.</summary>
    private const int FirstDelaySeconds = 2;

    /// <summary>Limit of one download with all its attempts.</summary>
    private const int DownloadMinutes = 5;

    /// <summary>Verifies the archive before making it available to any consumer.</summary>
    /// <param name="directory">Isolated download directory.</param>
    /// <param name="version">Release version.</param>
    /// <param name="digest">Expected SHA-256.</param>
    /// <param name="client">Optional test transport.</param>
    /// <returns>Download completion.</returns>
    /// <exception cref="InvalidDataException">The release digest differs.</exception>
    internal static async Task DownloadAsync(string directory, string version, string digest, HttpClient? client = null)
    {
        var name = $"ReactiveDB.{version}.nupkg";
        var address = new Uri($"https://api.nuget.org/v3-flatcontainer/reactivedb/{version}/reactivedb.{version}.nupkg");
        var bytes = await (client ?? Client).GetByteArrayAsync(address);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(digest)))
        {
            throw new InvalidDataException($"{address} does not match its pinned SHA-256.");
        }

        await using var file = File.Open(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await file.WriteAsync(bytes);
    }
}
