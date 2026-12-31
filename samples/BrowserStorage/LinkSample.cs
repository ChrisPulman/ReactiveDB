// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;

namespace ReactiveDB.Browser;

/// <summary>A database link over a WebSocket of the browser. The page calls each method by its name.</summary>
[SupportedOSPlatform("browser")]
internal static partial class LinkSample
{
    /// <summary>Supervised link.</summary>
    private static ReconnectingDatabaseLink? _link;

    /// <summary>Results of the live query.</summary>
    private static ObservationQueue? _observed;

    /// <summary>States of the link in their order.</summary>
    private static List<string> _states = [];

    /// <summary>Connects once, so that a refused upgrade is reported instead of repeated.</summary>
    /// <param name="address">Address of the link, such as wss://localhost/db-link.</param>
    /// <returns>The outcome.</returns>
    [JSExport]
    internal static async Task<string> ProbeAsync(string address)
    {
        await using var client = await DatabaseLinkClient.ConnectWebSocketAsync(new(address), default);
        return "connected";
    }

    /// <summary>Starts a link that connects again after a loss, and observes a query.</summary>
    /// <param name="address">Address of the link.</param>
    /// <param name="query">Registered query with a text column.</param>
    /// <returns>Completion of the start.</returns>
    [JSExport]
    internal static async Task ConnectAsync(string address, string query)
    {
        await DisconnectAsync();
        _states = [];
        _link = new(token => DatabaseLinkClient.ConnectWebSocketAsync(new(address), token));
        _ = _link.ConnectionState.Subscribe(new StateList(_states));
        _observed = new(_link.ObserveQuery(query, default));
    }

    /// <summary>Executes a registered query or command once.</summary>
    /// <param name="operation">Registered name.</param>
    /// <returns>The JSON answer of the host, or the denial.</returns>
    [JSExport]
    internal static async Task<string> ExecuteAsync(string operation)
    {
        try
        {
            return Encoding.UTF8.GetString(await Link().ExecuteAsync(operation, default));
        }
        catch (UnauthorizedAccessException error)
        {
            return $"denied: {error.Message}";
        }
    }

    /// <summary>Waits until the live query contains a text.</summary>
    /// <param name="text">Expected text.</param>
    /// <returns>All texts of this result.</returns>
    /// <exception cref="InvalidOperationException">The page did not call ConnectAsync.</exception>
    [JSExport]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<string> WaitForAsync(string text) =>
        (_observed ?? throw new InvalidOperationException("Call ConnectAsync first.")).WaitForAsync("text", text);

    /// <summary>Lists the states of the link since its start.</summary>
    /// <returns>State names in their order.</returns>
    [JSExport]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string States() => string.Join(", ", _states);

    /// <summary>Closes the link.</summary>
    /// <returns>Completion of the close.</returns>
    [JSExport]
    internal static async Task DisconnectAsync()
    {
        _observed?.Dispose();
        if (_link is not null)
        {
            await _link.DisposeAsync();
        }
    }

    /// <summary>Gets the running link.</summary>
    /// <returns>The link.</returns>
    /// <exception cref="InvalidOperationException">The page did not call ConnectAsync.</exception>
    private static ReconnectingDatabaseLink Link() => _link ?? throw new InvalidOperationException("Call ConnectAsync first.");

    /// <summary>Records connection states.</summary>
    /// <param name="states">Destination.</param>
    private sealed class StateList(List<string> states) : IObserver<DatabaseLinkConnectionState>
    {
        /// <inheritdoc/>
        public void OnCompleted()
        {
            // The last state is already recorded.
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => states.Add(error.Message);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(DatabaseLinkConnectionState value) => states.Add(value.ToString());
    }
}
