// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Chooses another source for the rows of a table, view or query.</summary>
internal sealed class CopyView : UserControl, IDisposable
{
    /// <summary>Destination source.</summary>
    private readonly ComboBox _targets = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Initializes a new instance of the <see cref="CopyView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">First destination.</param>
    private CopyView(AppShell shell, IDataSession session) => Store = StorePanel.Create(shell, session, null, Build.Field("To", _targets));

    /// <summary>Gets the destination with its preview.</summary>
    internal StorePanel Store { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Store.Dispose();

    /// <summary>Creates the view and reads the first rows.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="sessions">Sources that accept rows, the suggested one first.</param>
    /// <param name="offer">Rows to copy.</param>
    /// <returns>The view.</returns>
    internal static CopyView Create(AppShell shell, IReadOnlyList<IDataSession> sessions, RowsOffer offer)
    {
        var view = new CopyView(shell, sessions[0]);
        view._targets.ItemsSource = Array.ConvertAll([.. sessions], static session => $"{session.Name} ({session.Adapter})");
        view._targets.SelectedIndex = 0;
        view._targets.SelectionChanged += (_, _) => view.Store.Use(sessions[Math.Max(view._targets.SelectedIndex, 0)]);
        view.Content = view.Store;
        view.Store.Load(async token => await RawRows.FromAsync(await ExportDialog.OpenAsync(offer, offer.IsComplete, token).ConfigureAwait(false), token).ConfigureAwait(false), null);
        return view;
    }

    /// <summary>Moves the keyboard to the first field.</summary>
    internal void Start() => _ = _targets.Focus(Avalonia.Input.NavigationMethod.Tab);
}
