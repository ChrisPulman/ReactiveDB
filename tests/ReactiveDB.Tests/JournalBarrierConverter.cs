// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Allows one synchronous serialization to wait while a competing transaction completes.</summary>
/// <param name="barrier">Rendezvous shared with the test.</param>
internal sealed class JournalBarrierConverter(Barrier barrier) : JsonConverter<int>
{
    /// <summary>Seconds before a stalled rendezvous fails.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Indicates the next write should pause.</summary>
    private int _armed;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetInt32();

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        if (Interlocked.Exchange(ref _armed, 0) != 0)
        {
            Meet();
            Meet();
        }

        writer.WriteNumberValue(value);
    }

    /// <summary>Pauses exactly the next serialization.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Arm() => Volatile.Write(ref _armed, 1);

    /// <summary>Synchronizes with the checkpoint thread.</summary>
    /// <exception cref="TimeoutException">The competing operation never arrived.</exception>
    internal void Meet()
    {
        if (!barrier.SignalAndWait(TimeSpan.FromSeconds(TimeoutSeconds)))
        {
            throw new TimeoutException("Checkpoint synchronization timed out.");
        }
    }
}
