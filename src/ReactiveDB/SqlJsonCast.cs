// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Validates document text and serializes supported SQL values for JSON casts.</summary>
internal static class SqlJsonCast
{
    /// <summary>Converts a value without throwing for malformed or unsupported input.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>JSON text or null when conversion fails.</returns>
    internal static object? Convert(object? value)
    {
        try
        {
            if (value is string json)
            {
                using var document = JsonDocument.Parse(json);
                return json;
            }

            return SqlJsonWrite.Create("TO_JSON", [value]);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
