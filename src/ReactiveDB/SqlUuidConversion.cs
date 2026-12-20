// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts UUID binary representations in network byte order.</summary>
internal static class SqlUuidConversion
{
    /// <summary>Converts UUID values to sixteen bytes or applies ordinary binary conversion.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Binary value or null when conversion fails.</returns>
    internal static Blob? Blob(object value) => value switch
    {
        Guid uuid => new Blob(uuid.ToByteArray(bigEndian: true)),
        BitString bits => new Blob(SqlBitConversion.Blob(bits)),
        _ => ReactiveDB.Blob.ConvertValue(value),
    };
}
