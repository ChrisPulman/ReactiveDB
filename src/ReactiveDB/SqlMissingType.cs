// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stands in for the converter of an extension type whose codec is not registered.</summary>
/// <param name="name">Type name from a stored declaration.</param>
internal sealed class SqlMissingType(string name)
{
    /// <summary>Keeps a stored value and rejects every other input.</summary>
    /// <param name="value">Stored or new value.</param>
    /// <returns>The unchanged stored value.</returns>
    /// <exception cref="ExtensionCodecUnavailableException">A new value needs the codec.</exception>
    internal object? Convert(object value) =>
        value is SqlUnavailableValue stored && stored.CodecName == name ? stored : throw new ExtensionCodecUnavailableException(name, null, null);
}
