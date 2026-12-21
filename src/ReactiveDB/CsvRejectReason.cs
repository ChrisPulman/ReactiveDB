// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies why a CSV record was rejected.</summary>
public enum CsvRejectReason
{
    /// <summary>The record has fewer fields than expected.</summary>
    TooFewFields = 0,

    /// <summary>The record has more fields than expected.</summary>
    TooManyFields = 1,

    /// <summary>A field could not be converted to its declared type.</summary>
    Conversion = 2,
}
