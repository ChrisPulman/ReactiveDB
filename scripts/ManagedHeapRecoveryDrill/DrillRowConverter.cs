// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.ManagedHeapRecoveryDrill;

/// <summary>Serializes one fixture row and, when armed, requests one bounded allocation.</summary>
internal sealed class DrillRowConverter : JsonConverter<DrillRow>
{
    /// <summary>Size of the single request, above the 64 MiB verified worker limit.</summary>
    private const int ProbeBytes = 72 * 1024 * 1024;

    /// <summary>Gets or sets a value indicating whether to make the probe request on the next write.</summary>
    internal bool Armed { get; set; }

    /// <summary>Gets the exception thrown at the probe allocation site, if any.</summary>
    internal OutOfMemoryException? AllocationFailure { get; private set; }

    /// <inheritdoc/>
    public override DrillRow Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetInt32());

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DrillRow value, JsonSerializerOptions options)
    {
        if (Armed)
        {
            Armed = false;
            try
            {
                // One request larger than the verified heap cap, with no pressure ramp.
                GC.KeepAlive(new byte[ProbeBytes]);
            }
            catch (OutOfMemoryException error)
            {
                AllocationFailure = error;
                throw;
            }

            throw new InvalidOperationException("The runtime unexpectedly granted the bounded probe allocation.");
        }

        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Id);
    }
}
