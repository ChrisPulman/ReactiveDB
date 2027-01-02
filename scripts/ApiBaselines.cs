// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Downloads the fixed NuGet contract of every shipping package.</summary>
internal static class ApiBaselines
{
    /// <summary>The released contract used by the compatibility gate.</summary>
    internal const string Version = ReleasedPackage.Version;

    /// <summary>SHA-256 digests of the official NuGet archives, including repository signatures.</summary>
    private static readonly Dictionary<string, string> Digests = new(StringComparer.Ordinal)
    {
        ["ReactiveDB"] = ReleasedPackage.Digest,
        ["ReactiveDB.Avro"] = "B177EAD18F0ED8CDB4A02F1308FBBD1AC4ED15CE5192B94BC16E4CC40401CE76",
        ["ReactiveDB.Browser"] = "D1CC3C46B4A3C9C79980C848AAB122CB4C17FB2A012E4B242E5DEC0C2F78845E",
        ["ReactiveDB.DeltaLake"] = "3C5BFFE7071F945A1B60D8F162389C4264FFFBE2D97E0E62D565866428E9F1AD",
        ["ReactiveDB.Excel"] = "D9CD69DEE13781C42FC6D7D144EE1ED24A771624170790CDBD7D195AF1C779C1",
        ["ReactiveDB.Http"] = "B0F2521490B38CC9873D393931A23D4DEEB821E747AF669CBC9E377272B485E7",
        ["ReactiveDB.Iceberg"] = "132AA920430F1B9BA745524583056D32FDB0474FA8D06E7741690849B7FF8F7E",
        ["ReactiveDB.MySql"] = "75F680C307F6687A606979BE9AE45A7B77A7169F9CB170412F7B91E3334BD9C8",
        ["ReactiveDB.Orc"] = "A91FDF5758AD4FC0AAF7EC8FD636BB294B4CCB8CFCD8FACF0429C5696C3A7F92",
        ["ReactiveDB.Paged"] = "F55E30E39FD95B093DDFB4118F8DA97FFF0E400AF5891C9F7EEADCF06B6F9A42",
        ["ReactiveDB.PostgreSql"] = "65CF015EE048B1083DB38FFC9C5F8CC40DF15F41074C4C2C725FA44B35C02159",
        ["ReactiveDB.Relational"] = "66EA6D03678AB54FE1E2C3DEFFF139E3FD8A8F3795C53CD44E558E24336C65A7",
        ["ReactiveDB.Sqlite"] = "0BCEA3E9F8C40713701EA160CAEF807C47E1975859A2CE6F64F8BB602FC5D6D8",
        ["ReactiveDB.SqlServer"] = "4A3749E347EAF6A28A8891BB72DBD06E5752C691B4038DBA4640D4E0856B64D0",
        ["ReactiveDB.Sync"] = "5D6A494F35DE635C65AB5009C39C66F68D73088B8C220CB2DC902C6005F251CB",
    };

    /// <summary>Downloads every shipping package from the pinned release.</summary>
    /// <param name="directory">New, empty directory for the downloaded packages.</param>
    /// <param name="client">Optional transport for deterministic download fixtures.</param>
    /// <returns>Completion after checking every package. The directory comparison fails for missing files.</returns>
    /// <exception cref="InvalidDataException">The destination is not empty or a package digest differs.</exception>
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
            var lower = id.ToLowerInvariant();
            var address = new Uri($"https://api.nuget.org/v3-flatcontainer/{lower}/{Version}/{lower}.{Version}.nupkg");
            using var response = await (client ?? ReleasedPackage.Client).GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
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

            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(Digests[id])))
            {
                throw new InvalidDataException($"{address} does not match its pinned SHA-256.");
            }

            await using var output = new FileStream(Path.Combine(destination.FullName, $"{id}.{Version}.nupkg"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await output.WriteAsync(bytes);
        }
    }
}
