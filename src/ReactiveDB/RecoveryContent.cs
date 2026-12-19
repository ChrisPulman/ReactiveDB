// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Classifies decoder failures caused by checksum-valid but malformed recovery content.</summary>
internal static class RecoveryContent
{
    /// <summary>Marks host configuration failures that must not be reported as malformed content.</summary>
    private const string ConfigurationKey = "ReactiveDB.Configuration";

    /// <summary>Exceptions raised by JSON accessors, codecs and conversions when persisted values have the wrong shape.</summary>
    private static readonly Type[] DecoderFailures =
    [
        typeof(InvalidOperationException),
        typeof(FormatException),
        typeof(KeyNotFoundException),
        typeof(ArgumentException),
        typeof(JsonException),
        typeof(IndexOutOfRangeException),
        typeof(OverflowException),
        typeof(InvalidCastException),
    ];

    /// <summary>Determines whether a failure describes malformed persisted content rather than cancellation or I/O.</summary>
    /// <param name="exception">The decoder failure.</param>
    /// <returns>Whether the failure should be reported as invalid data.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsMalformed(Exception exception) =>
        !exception.Data.Contains(ConfigurationKey) && Array.Exists(DecoderFailures, type => type.IsInstanceOfType(exception));

    /// <summary>Marks a failure caused by the host schema rather than persisted content.</summary>
    /// <param name="exception">The configuration failure.</param>
    /// <returns>The same failure, excluded from malformed-content classification.</returns>
    internal static Exception Configuration(Exception exception)
    {
        exception.Data[ConfigurationKey] = true;
        return exception;
    }

    /// <summary>Creates the documented recovery failure while retaining the decoder failure for diagnostics.</summary>
    /// <param name="exception">The decoder failure.</param>
    /// <returns>The invalid-data failure.</returns>
    internal static InvalidDataException Malformed(Exception exception) =>
        new("Malformed ReactiveDB checkpoint or journal content.", exception);

    /// <summary>Reads required persisted text without allowing a JSON null to become a null reference.</summary>
    /// <param name="element">The persisted value.</param>
    /// <returns>The non-null text.</returns>
    /// <exception cref="InvalidDataException">The value is not a JSON string.</exception>
    internal static string Text(JsonElement element) =>
        element.ValueKind == JsonValueKind.String ? element.GetString()! : throw new InvalidDataException("Expected persisted text.");
}
