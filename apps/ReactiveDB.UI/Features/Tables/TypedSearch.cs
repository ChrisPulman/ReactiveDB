// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>
/// Waits until the user stops typing before a search starts. It starts at once when the keyboard goes on to the rows,
/// because later it would take the selection away from the row to which the arrow keys went.
/// </summary>
internal sealed class TypedSearch
{
    /// <summary>Time without typing before the search starts.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    /// <summary>Measures the time without typing.</summary>
    private readonly DispatcherTimer _timer;

    /// <summary>Initializes a new instance of the <see cref="TypedSearch"/> class.</summary>
    /// <param name="grid">Rows that are searched.</param>
    /// <param name="search">Searches for the typed text. The value tells whether the keyboard has just gone on to the rows, so that the user has chosen none of them.</param>
    internal TypedSearch(ResultGrid grid, Action<bool> search)
    {
        _timer = new(Delay, DispatcherPriority.Background, (_, _) => search(false));
        _timer.Stop();
        grid.GotFocus += (_, e) =>
        {
            if (IsWaiting && e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
            {
                search(true);
            }
        };
    }

    /// <summary>Gets a value indicating whether a text was typed for which the search has not started.</summary>
    internal bool IsWaiting => _timer.IsEnabled;

    /// <summary>Waits from now on, because the text changed.</summary>
    internal void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Stops waiting, because the search has started or is not wanted any more.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Stop() => _timer.Stop();
}
