// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Reports that a stored value needs a codec that is missing or older than the value.</summary>
/// <remarks>Only reading the value fails. The database stays usable, and the stored bytes are kept.</remarks>
[System.Diagnostics.DebuggerDisplay("{Message,nq}")]
public sealed class ExtensionCodecUnavailableException : InvalidOperationException
{
    /// <summary>Description without a codec identity.</summary>
    private const string Unknown = "A stored value needs a codec that is not available.";

    /// <summary>Initializes a new instance of the <see cref="ExtensionCodecUnavailableException"/> class.</summary>
    public ExtensionCodecUnavailableException()
        : base(Unknown)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionCodecUnavailableException"/> class.</summary>
    /// <param name="message">Description of the missing codec.</param>
    public ExtensionCodecUnavailableException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionCodecUnavailableException"/> class.</summary>
    /// <param name="message">Description of the missing codec.</param>
    /// <param name="innerException">Underlying failure.</param>
    public ExtensionCodecUnavailableException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionCodecUnavailableException"/> class.</summary>
    /// <param name="codecName">Codec name stored beside the value.</param>
    /// <param name="storedVersion">Payload version, or null when no stored value was read.</param>
    /// <param name="registeredVersion">Version of the registered codec, or null when it is not registered.</param>
    public ExtensionCodecUnavailableException(string codecName, int? storedVersion, int? registeredVersion)
        : base(Describe(codecName, storedVersion, registeredVersion))
    {
        CodecName = codecName;
        StoredVersion = storedVersion;
        RegisteredVersion = registeredVersion;
    }

    /// <summary>Gets the codec name, or null when it was not supplied.</summary>
    public string? CodecName { get; }

    /// <summary>Gets the payload version, or null when no stored value was read.</summary>
    public int? StoredVersion { get; }

    /// <summary>Gets the version of the registered codec, or null when it is not registered.</summary>
    public int? RegisteredVersion { get; }

    /// <summary>Explains how to make the value readable.</summary>
    /// <param name="name">Codec name.</param>
    /// <param name="stored">Payload version.</param>
    /// <param name="registered">Registered version.</param>
    /// <returns>Error text.</returns>
    private static string Describe(string name, int? stored, int? registered)
    {
        var needed = stored is { } version ? string.Create(CultureInfo.InvariantCulture, $" version {version}") : string.Empty;
        return registered is { } available
            ? string.Create(CultureInfo.InvariantCulture, $"The value needs codec '{name}'{needed}, but version {available} is registered.")
            : $"The value needs codec '{name}'{needed}, which is not registered.";
    }
}
