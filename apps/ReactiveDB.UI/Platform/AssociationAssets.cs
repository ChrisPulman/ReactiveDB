// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Reads the association artwork and declarations embedded in this assembly.</summary>
internal static class AssociationAssets
{
    /// <summary>Reads an embedded resource.</summary>
    /// <param name="name">The logical resource name.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidOperationException">The resource is not embedded.</exception>
    internal static byte[] Read(string name)
    {
        using var source = typeof(AssociationAssets).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The embedded resource {name} is missing.");
        var content = new byte[source.Length];
        source.ReadExactly(content);
        return content;
    }
}
