// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Validates the supported Delta reader protocol and its table features.</summary>
internal static class DeltaReaderProtocol
{
    /// <summary>Reader without table features.</summary>
    private const int LegacyReaderVersion = 1;

    /// <summary>Version supporting reader features.</summary>
    private const int FeatureReaderVersion = 3;

    /// <summary>Version supporting writer features.</summary>
    private const int FeatureWriterVersion = 7;

    /// <summary>Timestamp without a time zone feature name.</summary>
    private const string TimestampNtzFeature = "timestampNtz";

    /// <summary>Validates a protocol action and determines timestamp without timezone support.</summary>
    /// <param name="value">The protocol action object.</param>
    /// <returns>Whether the protocol enables timestampNtz.</returns>
    /// <exception cref="FormatException">Protocol values or feature lists are malformed.</exception>
    /// <exception cref="NotSupportedException">The protocol or reader features are unsupported.</exception>
    internal static bool Parse(JsonElement value)
    {
        var reader = ReadVersion(value, "minReaderVersion");
        var writer = ReadVersion(value, "minWriterVersion");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                throw new FormatException("Repeated Delta protocol property.");
            }
        }

        var readerFeatures = ReadFeatures(value, "readerFeatures");
        var writerFeatures = ReadFeatures(value, "writerFeatures");
        if (reader == LegacyReaderVersion)
        {
            ValidateLegacy(writer, readerFeatures, writerFeatures);
            return false;
        }

        if (reader != FeatureReaderVersion || writer != FeatureWriterVersion || readerFeatures is null || writerFeatures is null)
        {
            throw new NotSupportedException("The Delta protocol version or feature declarations are unsupported.");
        }

        return CheckFeatures(readerFeatures, writerFeatures);
    }

    /// <summary>Validates the feature declarations for a legacy reader.</summary>
    /// <param name="writer">Writer version.</param>
    /// <param name="readerFeatures">Optional reader feature set.</param>
    /// <param name="writerFeatures">Optional writer feature set.</param>
    /// <exception cref="NotSupportedException">The table requires another reader.</exception>
    private static void ValidateLegacy(int writer, HashSet<string>? readerFeatures, HashSet<string>? writerFeatures)
    {
        if (readerFeatures is not null || writer is < LegacyReaderVersion or > FeatureWriterVersion
            || (writer == FeatureWriterVersion) != (writerFeatures is not null)
            || writerFeatures?.Contains(TimestampNtzFeature) == true)
        {
            throw new NotSupportedException("Invalid legacy Delta feature declarations.");
        }
    }

    /// <summary>Validates reader and writer agreement for supported table features.</summary>
    /// <param name="readerFeatures">Reader feature set.</param>
    /// <param name="writerFeatures">Writer feature set.</param>
    /// <returns>Whether timestamps without zones are enabled.</returns>
    /// <exception cref="NotSupportedException">The required feature is unknown or inconsistent.</exception>
    private static bool CheckFeatures(HashSet<string> readerFeatures, HashSet<string> writerFeatures)
    {
        foreach (var feature in readerFeatures)
        {
            if (!string.Equals(feature, TimestampNtzFeature, StringComparison.Ordinal))
            {
                throw new NotSupportedException($"The Delta reader feature '{feature}' is unsupported.");
            }
        }

        var timestampNtz = readerFeatures.Contains(TimestampNtzFeature);
        if (timestampNtz != writerFeatures.Contains(TimestampNtzFeature))
        {
            throw new NotSupportedException("The timestampNtz feature must be declared for both reader and writer.");
        }

        return timestampNtz;
    }

    /// <summary>Reads an integer protocol version.</summary>
    /// <param name="value">The protocol object.</param>
    /// <param name="name">The version property.</param>
    /// <returns>The declared version.</returns>
    /// <exception cref="FormatException">The version is absent or is not an integer.</exception>
    private static int ReadVersion(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var result))
        {
            throw new FormatException($"Delta protocol requires an integer {name}.");
        }

        return result;
    }

    /// <summary>Reads an optional list of unique nonempty feature names.</summary>
    /// <param name="value">The protocol object.</param>
    /// <param name="name">The feature property.</param>
    /// <returns>The feature set, or null when absent.</returns>
    /// <exception cref="FormatException">The feature list is malformed.</exception>
    private static HashSet<string>? ReadFeatures(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var features))
        {
            return null;
        }

        if (features.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException($"Delta protocol {name} must be an array.");
        }

        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var feature in features.EnumerateArray())
        {
            var text = feature.ValueKind == JsonValueKind.String ? feature.GetString() : null;
            if (string.IsNullOrWhiteSpace(text) || !result.Add(text))
            {
                throw new FormatException($"Delta protocol {name} must contain unique nonempty string names.");
            }
        }

        return result;
    }
}
