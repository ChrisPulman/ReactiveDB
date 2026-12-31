// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds one versioned object that an extension stores in a database.</summary>
[System.Diagnostics.DebuggerDisplay("{ExtensionName}/{ObjectName}, Version = {Version}")]
public sealed class ExtensionObject
{
    /// <summary>Initializes a new instance of the <see cref="ExtensionObject"/> class.</summary>
    /// <param name="extensionName">Owning extension.</param>
    /// <param name="objectName">Object name.</param>
    /// <param name="version">Storage version of the payload.</param>
    /// <param name="payload">Owned bytes.</param>
    internal ExtensionObject(string extensionName, string objectName, int version, byte[] payload)
    {
        ExtensionName = extensionName;
        ObjectName = objectName;
        Version = version;
        Payload = payload;
    }

    /// <summary>Gets the maximum payload size in bytes.</summary>
    public static int MaximumPayloadBytes => ExtensionObjectStore.PayloadLimit;

    /// <summary>Gets the owning extension.</summary>
    public string ExtensionName { get; }

    /// <summary>Gets the object name.</summary>
    public string ObjectName { get; }

    /// <summary>Gets the <see cref="ApplicationExtension.StorageVersion"/> of the extension that wrote the payload.</summary>
    public int Version { get; }

    /// <summary>Gets the payload in the format of the extension.</summary>
    public ReadOnlyMemory<byte> Payload { get; }
}
