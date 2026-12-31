// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Browser;

/// <summary>A stored image with the revision that identifies it.</summary>
/// <param name="image">Complete .dbrx image, or null when the key is absent.</param>
/// <param name="revision">Identifier of this publication. It is empty when the key is absent.</param>
[System.Diagnostics.DebuggerDisplay("Revision = {Revision}")]
public sealed class BrowserCheckpoint(byte[]? image, string revision)
{
    /// <summary>Gets the complete .dbrx image, or null when the key is absent.</summary>
    public byte[]? Image { get; } = image;

    /// <summary>Gets the identifier of this publication. Compare it only for equality.</summary>
    public string Revision { get; } = revision;
}
