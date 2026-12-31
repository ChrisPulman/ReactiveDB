// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Stages objects that belong to extensions.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Adds or replaces an object of an active extension.</summary>
    /// <param name="extensionName">Owning extension.</param>
    /// <param name="objectName">Case-sensitive name of 1 to 128 ASCII letters, digits, dots, slashes, underscores or hyphens.</param>
    /// <param name="payload">Bytes in the format of the declared storage version. They are copied.</param>
    /// <exception cref="ExtensionException">The extension is missing, not active, stores no objects or is older than the existing object.</exception>
    /// <exception cref="ArgumentException">The name is invalid or the payload is too large.</exception>
    public void WriteExtensionObject(string extensionName, string objectName, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > ExtensionObjectStore.PayloadLimit)
        {
            throw new ArgumentException("The payload exceeds ExtensionObject.MaximumPayloadBytes.", nameof(payload));
        }

        var version = ExtensionObjectStore.Require(Basis.Extensions, extensionName);
        _ = ExtensionObjectStore.Find(_definitions, extensionName, objectName, version);
        StageExtensionObjects(_definitions.ExtensionObjects.SetItem(
            ExtensionObjectStore.Key(extensionName, objectName),
            new(extensionName, objectName, version, payload.ToArray())));
    }

    /// <summary>Reads an object of an active extension, including changes of this transaction.</summary>
    /// <param name="extensionName">Owning extension.</param>
    /// <param name="objectName">Object name.</param>
    /// <returns>The object, or null.</returns>
    /// <exception cref="ExtensionException">The extension is missing, not active, stores no objects or is older than the object.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ExtensionObject? ReadExtensionObject(string extensionName, string objectName) =>
        ExtensionObjectStore.Find(_definitions, extensionName, objectName, ExtensionObjectStore.Require(Basis.Extensions, extensionName));

    /// <summary>Removes an object of an active extension.</summary>
    /// <param name="extensionName">Owning extension.</param>
    /// <param name="objectName">Object name.</param>
    /// <returns>Whether the object existed.</returns>
    /// <exception cref="ExtensionException">The extension is missing, not active, stores no objects or is older than the object.</exception>
    public bool DropExtensionObject(string extensionName, string objectName)
    {
        if (ReadExtensionObject(extensionName, objectName) is null)
        {
            return false;
        }

        StageExtensionObjects(_definitions.ExtensionObjects.Remove(ExtensionObjectStore.Key(extensionName, objectName)));
        return true;
    }

    /// <summary>Replaces the staged objects.</summary>
    /// <param name="objects">Changed objects.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void StageExtensionObjects(ImmutableSortedDictionary<string, ExtensionObject> objects) => _definitions = _definitions with { ExtensionObjects = objects };
}
