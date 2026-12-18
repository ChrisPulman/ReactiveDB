// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Drills;

/// <summary>Signals and holds the disposable writer while it serializes one armed row value.</summary>
internal sealed class AbruptWriterRecoveryGate : JsonConverter<int>
{
    /// <summary>Exit code used when the supervisor disappears while the writer is held.</summary>
    internal const int OrphanedExitCode = 3;

    /// <summary>Row value that triggers the gate, or zero when disarmed.</summary>
    private static int _armedValue;

    /// <summary>Line written to standard output when the gate is reached.</summary>
    private static string _signal = string.Empty;

    /// <inheritdoc/>
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetInt32();

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        if (value != 0 && Interlocked.CompareExchange(ref _armedValue, 0, value) == value)
        {
            SignalAndHold(_signal);
        }

        writer.WriteNumberValue(value);
    }

    /// <summary>Arms the gate for one row value.</summary>
    /// <param name="value">Row value to intercept.</param>
    /// <param name="signal">Handshake line.</param>
    internal static void Arm(int value, string signal)
    {
        _signal = signal;
        Volatile.Write(ref _armedValue, value);
    }

    /// <summary>Signals the supervisor, then blocks until it terminates this process or closes standard input.</summary>
    /// <param name="signal">Handshake line.</param>
    internal static void SignalAndHold(string signal)
    {
        using (var output = Console.OpenStandardOutput())
        {
            output.Write(Encoding.UTF8.GetBytes($"{signal}\n"));
            output.Flush();
        }

        using (var input = Console.OpenStandardInput())
        {
            input.CopyTo(Stream.Null);
        }

        Environment.Exit(OrphanedExitCode);
    }
}
