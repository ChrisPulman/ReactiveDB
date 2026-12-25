// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Shell;

/// <summary>The tab of a page.</summary>
internal sealed class PageTab : TabStripItem, IDisposable
{
    /// <summary>Title text size.</summary>
    private const double TitleSize = 13;

    /// <summary>Largest width of a title before it is shortened.</summary>
    private const double TitleWidth = 200;

    /// <summary>Largest width of a source name before it is shortened.</summary>
    private const double SourceWidth = 120;

    /// <summary>Height of a tab.</summary>
    private const double TabHeight = 32;

    /// <summary>Space around the Close button.</summary>
    private const double CloseGap = 2;

    /// <summary>Mark in front of a changed title.</summary>
    private const string ChangeMark = "● ";

    /// <summary>Page name.</summary>
    private readonly TextBlock _name = Build.Label(string.Empty);

    /// <summary>Source name.</summary>
    private readonly TextBlock _source = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Closes the page.</summary>
    private readonly Button _close;

    /// <summary>Follows the title.</summary>
    private IDisposable? _title;

    /// <summary>Initializes a new instance of the <see cref="PageTab"/> class.</summary>
    /// <param name="page">Page.</param>
    /// <param name="close">Closes the page.</param>
    private PageTab(IPage page, Action<IPage> close)
    {
        Page = page;
        _close = Build.IconAction(Icons.Close, "Close", () => close(page));
    }

    /// <summary>Gets the page.</summary>
    internal IPage Page { get; }

    /// <inheritdoc/>
    protected override Type StyleKeyOverride => typeof(TabStripItem);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _title?.Dispose();

    /// <summary>Creates a tab.</summary>
    /// <param name="page">Page.</param>
    /// <param name="close">Closes the page.</param>
    /// <returns>The tab, which follows the title of the page.</returns>
    internal static PageTab Create(IPage page, Action<IPage> close)
    {
        var tab = new PageTab(page, close) { MinHeight = TabHeight, Padding = new(Build.Gap + CloseGap, 0, CloseGap, 0), FontSize = TitleSize };
        tab._name.MaxWidth = TitleWidth;
        tab._source.MaxWidth = SourceWidth;
        tab._source.FontSize = TitleSize - 1;
        tab._close.Focusable = false;
        tab.Content = Build.Row(tab._name, tab._source, tab._close);
        tab._title = page.Title.Subscribe(tab.Show);
        return tab;
    }

    /// <summary>Displays a title.</summary>
    /// <param name="title">Title.</param>
    private void Show(PageTitle title)
    {
        _name.Text = title.IsChanged ? ChangeMark + title.Text : title.Text;
        _source.Text = title.Source;
        _source.IsVisible = title.Source.Length != 0;
        var source = title.Source.Length == 0 ? string.Empty : $", {title.Source}";
        AutomationProperties.SetName(this, $"{title.Text}{source}{(title.IsChanged ? ", changed" : string.Empty)}");
        AutomationProperties.SetName(_close, $"Close {title.Text}");
        ToolTip.SetTip(_close, $"Close {title.Text} {Gestures.Local("(Ctrl+W)")}");
        ToolTip.SetTip(this, title.Source.Length == 0 ? title.Text : $"{title.Text}{Environment.NewLine}{title.Source}");
    }
}
