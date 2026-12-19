// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.PowerLoss;

/// <summary>A minimal QEMU Machine Protocol client for block device hotplug.</summary>
/// <param name="channel">Connected monitor channel.</param>
internal sealed class Qmp(LineChannel channel)
{
    /// <summary>Events received while waiting for command replies.</summary>
    private readonly List<JsonElement> _events = [];

    /// <summary>Reads the greeting and enters command mode.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completion.</returns>
    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        _ = await channel.ReadAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync("""{"execute":"qmp_capabilities"}""", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs one command and requires success.</summary>
    /// <param name="command">Command JSON.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">QEMU reported an error.</exception>
    internal async Task ExecuteAsync(string command, CancellationToken cancellationToken)
    {
        await channel.WriteAsync(command).ConfigureAwait(false);
        while (true)
        {
            using var reply = JsonDocument.Parse(await channel.ReadAsync(cancellationToken).ConfigureAwait(false));
            var root = reply.RootElement;
            if (root.TryGetProperty("return", out _))
            {
                return;
            }

            if (root.TryGetProperty("error", out var error))
            {
                throw new InvalidOperationException($"QMP command failed: {command} -> {error.GetRawText()}");
            }

            _events.Add(root.Clone());
        }
    }

    /// <summary>Waits for a DEVICE_DELETED event for a device.</summary>
    /// <param name="device">Device identifier.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completion.</returns>
    internal async Task WaitDeletedAsync(string device, CancellationToken cancellationToken)
    {
        while (!_events.Exists(item => IsDeleted(item, device)))
        {
            using var message = JsonDocument.Parse(await channel.ReadAsync(cancellationToken).ConfigureAwait(false));
            _events.Add(message.RootElement.Clone());
        }

        _ = _events.RemoveAll(item => IsDeleted(item, device));
    }

    /// <summary>Recognizes a DEVICE_DELETED event.</summary>
    /// <param name="message">QMP message.</param>
    /// <param name="device">Device identifier.</param>
    /// <returns>Whether the message reports the device deletion.</returns>
    private static bool IsDeleted(JsonElement message, string device) =>
        message.TryGetProperty("event", out var name) && name.GetString() == "DEVICE_DELETED"
        && message.TryGetProperty("data", out var data) && data.TryGetProperty(nameof(device), out var id) && id.GetString() == device;
}
