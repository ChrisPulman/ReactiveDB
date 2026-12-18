// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Checks present FILE references without accessing external resources.</summary>
internal static class ParquetFileReference
{
    /// <summary>FILE logical type tag.</summary>
    internal const int LogicalType = 19;

    /// <summary>Validates the locator combination and numeric ranges.</summary>
    /// <param name="fields">Materialized fields after schema validation.</param>
    /// <exception cref="FormatException">The reference cannot resolve to bytes.</exception>
    internal static void Validate(IReadOnlyDictionary<string, object?> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var uri = Read<string>(fields, "uri");
        var inline = Read<byte[]>(fields, "inline");
        var offset = Read<long?>(fields, "offset");
        var size = Read<long?>(fields, "size");
        var hasUri = !string.IsNullOrEmpty(uri);
        if (inline is null && !hasUri)
        {
            throw new FormatException("FILE requires inline bytes or a URI.");
        }

        if ((offset is not null && (!hasUri || size is null)) || (size is not null && !hasUri))
        {
            throw new FormatException("FILE locator fields require URI and offset requires size.");
        }

        if (offset.GetValueOrDefault() < 0 || size.GetValueOrDefault() < 0)
        {
            throw new FormatException("FILE ranges must be nonnegative.");
        }
    }

    /// <summary>Reads a nullable field with its expected runtime type.</summary>
    /// <typeparam name="T">Expected type.</typeparam>
    /// <param name="fields">Field values.</param>
    /// <param name="name">Field name.</param>
    /// <returns>Typed field or default.</returns>
    /// <exception cref="FormatException">The field type is invalid.</exception>
    private static T? Read<T>(IReadOnlyDictionary<string, object?> fields, string name)
    {
        _ = fields.TryGetValue(name, out var value);
        if (value is null)
        {
            return default;
        }

        return value is T typed ? typed : throw new FormatException("FILE field has an invalid value type.");
    }
}
