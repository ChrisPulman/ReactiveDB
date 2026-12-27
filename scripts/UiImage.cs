// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection.PortableExecutable;

namespace ReactiveDB.Verification;

/// <summary>Recognizes Windows programs and libraries and their signatures.</summary>
internal static class UiImage
{
    /// <summary>Determines whether Windows can load a file as code.</summary>
    /// <param name="file">The file.</param>
    /// <returns>Whether it must be signed.</returns>
    /// <exception cref="InvalidDataException">The name and the content do not agree.</exception>
    internal static bool IsImage(UiFile file)
    {
        var named = file.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        return named == file.Content.AsSpan().StartsWith("MZ"u8)
            ? named
            : throw new InvalidDataException($"The name of '{file.Name}' does not match its content.");
    }

    /// <summary>Determines whether an image already has an Authenticode signature.</summary>
    /// <param name="image">The image.</param>
    /// <returns>Whether it has a certificate table.</returns>
    /// <exception cref="BadImageFormatException">The image has no PE header.</exception>
    internal static bool HasSignature(byte[] image)
    {
        using var reader = new PEReader(new MemoryStream(image, writable: false));
        return (reader.PEHeaders.PEHeader ?? throw new BadImageFormatException("Missing PE header.")).CertificateTableDirectory.Size > 0;
    }
}
