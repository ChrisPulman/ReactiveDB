// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.ManagedHeapRecoveryDrill;

/// <summary>Source-generated metadata for persisted drill rows.</summary>
[JsonSerializable(typeof(DrillRow[]))]
internal sealed partial class DrillJsonContext : JsonSerializerContext
{
    /// <summary>Initializes a new instance of the <see cref="DrillJsonContext"/> class.</summary>
    /// <param name="converter">Converter for the fixture rows.</param>
    internal DrillJsonContext(DrillRowConverter converter)
        : this(new JsonSerializerOptions { Converters = { converter } })
    {
    }
}
