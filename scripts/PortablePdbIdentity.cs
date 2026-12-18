// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ReactiveDB.Verification;

/// <summary>Matches a portable symbol file to the build recorded in a PE debug directory.</summary>
internal static class PortablePdbIdentity
{
    /// <summary>Checks the supplied symbol file without resolving paths from debug metadata.</summary>
    /// <param name="assembly">The packaged assembly.</param>
    /// <param name="symbols">The readable, seekable portable PDB stream, which remains open.</param>
    /// <returns>Whether the symbol file belongs to this assembly build.</returns>
    /// <exception cref="BadImageFormatException">The symbol stream is not a valid portable PDB.</exception>
    internal static bool Matches(PEReader assembly, Stream symbols)
    {
        using var provider = MetadataReaderProvider.FromPortablePdbStream(symbols, MetadataStreamOptions.LeaveOpen);
        var header = provider.GetMetadataReader().DebugMetadataHeader
            ?? throw new BadImageFormatException("Missing portable PDB debug metadata.");
        var id = new BlobContentId(header.Id);

        foreach (var entry in assembly.ReadDebugDirectory())
        {
            if (entry.Type == DebugDirectoryEntryType.CodeView && entry.IsPortableCodeView
                && new BlobContentId(assembly.ReadCodeViewDebugDirectoryData(entry).Guid, entry.Stamp) == id)
            {
                return true;
            }
        }

        return false;
    }
}
