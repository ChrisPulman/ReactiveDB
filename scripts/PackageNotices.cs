// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Verification;

/// <summary>Checks the license texts of data that the engine package embeds.</summary>
internal static class PackageNotices
{
    /// <summary>Package entry with the license texts.</summary>
    private const string Entry = "THIRD-PARTY-NOTICES.txt";

    /// <summary>Requires the license of the embedded collation data.</summary>
    /// <param name="package">Engine package path.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidDataException">The notice is missing or incomplete.</exception>
    internal static async Task VerifyAsync(string package)
    {
        await using var archive = await ZipFile.OpenReadAsync(package).ConfigureAwait(false);
        var entry = archive.GetEntry(Entry) ?? throw new InvalidDataException($"The package does not contain {Entry}.");
        await using var stream = await entry.OpenAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream);
        var text = await reader.ReadToEndAsync().ConfigureAwait(false);
        if (!text.Contains("UNICODE LICENSE V3", StringComparison.Ordinal) || !text.Contains("Copyright © 2004-2024 Unicode, Inc.", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The package does not contain the license of the embedded collation data.");
        }
    }
}
