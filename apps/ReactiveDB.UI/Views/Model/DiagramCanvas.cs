// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Shows tables and their relations. Only what is visible is drawn, so moving stays smooth with thousands of tables.</summary>
internal sealed partial class DiagramCanvas : Control, IDisposable
{
    /// <summary>Largest scale.</summary>
    private const double MaximumZoom = 3;

    /// <summary>Smallest scale.</summary>
    private const double MinimumZoom = 0.02;

    /// <summary>Space around a diagram that fits the view.</summary>
    private const double FitMargin = 28;

    /// <summary>Space around a table that is moved into view.</summary>
    private const double RevealMargin = 40;

    /// <summary>Width of the outline around a focused diagram without a selection.</summary>
    private const double FocusWidth = 2;

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Identifies the background.</summary>
    private static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Background));

    /// <summary>Identifies the background of columns.</summary>
    private static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Surface));

    /// <summary>Identifies the background of table names.</summary>
    private static readonly StyledProperty<IBrush?> HeaderProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Header));

    /// <summary>Identifies the color of outlines and lines.</summary>
    private static readonly StyledProperty<IBrush?> OutlineProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Outline));

    /// <summary>Identifies the color of names.</summary>
    private static readonly StyledProperty<IBrush?> TextProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Text));

    /// <summary>Identifies the color of types.</summary>
    private static readonly StyledProperty<IBrush?> MutedProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Muted));

    /// <summary>Identifies the color of the selected table.</summary>
    private static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Accent));

    /// <summary>Identifies the background of the selected name.</summary>
    private static readonly StyledProperty<IBrush?> SelectionProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Selection));

    /// <summary>Identifies the color of found tables.</summary>
    private static readonly StyledProperty<IBrush?> FoundProperty = AvaloniaProperty.Register<DiagramCanvas, IBrush?>(nameof(DiagramColors.Found));

    /// <summary>Colors that follow the theme.</summary>
    private static readonly (StyledProperty<IBrush?> Property, string Key)[] Shades =
    [
        (BackgroundProperty, Palette.Chrome),
        (SurfaceProperty, Palette.Surface),
        (HeaderProperty, Palette.Header),
        (OutlineProperty, Palette.Border),
        (TextProperty, Palette.Text),
        (MutedProperty, Palette.Muted),
        (AccentProperty, Palette.Accent),
        (SelectionProperty, Palette.Selection),
        (FoundProperty, Palette.Changed),
    ];

    /// <summary>Draws the tables.</summary>
    private readonly DiagramPainter _painter;

    /// <summary>Place of the diagram in the view.</summary>
    private Vector _offset;

    /// <summary>Whether the whole diagram stays visible when the view gets another size, until the user moves it.</summary>
    private bool _fits;

    /// <summary>Initializes static members of the <see cref="DiagramCanvas"/> class.</summary>
    static DiagramCanvas()
    {
        AffectsRender<DiagramCanvas>([.. Array.ConvertAll(Shades, static shade => shade.Property), IsFocusedProperty]);
        FocusableProperty.OverrideDefaultValue<DiagramCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<DiagramCanvas>(true);
    }

    /// <summary>Initializes a new instance of the <see cref="DiagramCanvas"/> class.</summary>
    /// <param name="fonts">Fonts.</param>
    private DiagramCanvas(DiagramFonts fonts)
    {
        Fonts = fonts;
        _painter = new(fonts);
    }

    /// <summary>Gets tables to open.</summary>
    internal Signal<DiagramBox> Opened { get; } = new();

    /// <summary>Gets notifications that another table is selected.</summary>
    internal Signal<DiagramBox?> SelectionChanged { get; } = new();

    /// <summary>Gets tables that the user moved.</summary>
    internal Signal<DiagramBox> Moved { get; } = new();

    /// <summary>Gets notifications of the scale.</summary>
    internal Signal<double> Zoomed { get; } = new();

    /// <summary>Gets relations that the user drew.</summary>
    internal Signal<DiagramDrop> RelationDrawn { get; } = new();

    /// <summary>Gets the fonts.</summary>
    internal DiagramFonts Fonts { get; }

    /// <summary>Gets or sets the function that creates the menu of a table and a column, or of the diagram when nothing is under the pointer.</summary>
    internal Func<DiagramBox?, string?, IReadOnlyList<Control>>? Menu { get; set; }

    /// <summary>Gets or sets a function that tells whether a relation can start at a table.</summary>
    internal Func<DiagramBox, bool> CanRelate { get; set; } = static _ => false;

    /// <summary>Gets or sets a function that tells whether the first table is selected when the keyboard reaches the diagram. It is not when another one is about to be selected.</summary>
    internal Func<bool> SelectsFirst { get; set; } = static () => true;

    /// <summary>Gets the displayed tables, or null.</summary>
    internal DiagramScene? Scene { get; private set; }

    /// <summary>Gets the selected table, or null.</summary>
    internal DiagramBox? Selected { get; private set; }

    /// <summary>Gets the scale.</summary>
    internal double Zoom { get; private set; } = 1;

    /// <summary>Gets or sets the tables that a search found, as positions in the graph.</summary>
    internal IReadOnlySet<int> Found
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = new HashSet<int>();

    /// <summary>Gets the present colors.</summary>
    internal DiagramColors Colors => new(
        GetValue(BackgroundProperty),
        GetValue(SurfaceProperty),
        GetValue(HeaderProperty),
        GetValue(OutlineProperty),
        GetValue(TextProperty),
        GetValue(MutedProperty),
        GetValue(AccentProperty),
        GetValue(SelectionProperty),
        GetValue(FoundProperty));

    /// <summary>Gets the visible part of the diagram.</summary>
    internal Rect VisibleArea => new(ToDiagram(default), Bounds.Size / Zoom);

    /// <inheritdoc/>
    public void Dispose()
    {
        Scene = null;
        _painter.Dispose();
        Opened.Dispose();
        SelectionChanged.Dispose();
        Moved.Dispose();
        Zoomed.Dispose();
        RelationDrawn.Dispose();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var colors = Colors;
        context.FillRectangle(colors.Background ?? Brushes.Transparent, new(Bounds.Size));
        if (Scene is { } scene)
        {
            using (context.PushTransform(Matrix.CreateScale(Zoom, Zoom) * Matrix.CreateTranslation(_offset)))
            {
                _painter.Draw(context, scene, colors, new(Selected, Found, _target), VisibleArea, Zoom);
            }

            DrawRelation(context, colors);
        }

        if (IsFocused && Selected is null)
        {
            context.DrawRectangle(new Pen(colors.Accent, FocusWidth), new Rect(Bounds.Size).Deflate(FocusWidth * Half));
        }
    }

    /// <summary>Creates a diagram whose colors follow the theme.</summary>
    /// <returns>The diagram.</returns>
    internal static DiagramCanvas Create()
    {
        var canvas = new DiagramCanvas(DiagramFonts.Create());
        foreach (var (property, key) in Shades)
        {
            _ = Build.Paint(canvas, property, key);
        }

        canvas.AddHandler(ContextRequestedEvent, canvas.OnContextRequested);
        return canvas;
    }

    /// <summary>Shows other tables.</summary>
    /// <param name="scene">Tables and lines, or null.</param>
    /// <param name="keepView">Whether to keep the place and scale. Otherwise the whole diagram is shown.</param>
    internal void Show(DiagramScene? scene, bool keepView)
    {
        var selected = Selected?.Model.Item;
        Scene = scene;
        _painter.Clear();
        EndGesture();
        Selected = selected is null || scene?.Graph.Find(selected) is not (>= 0 and var table) ? null : scene.Find(table);
        SelectionChanged.OnNext(Selected);
        if (!keepView)
        {
            Fit();
        }

        InvalidateVisual();
    }

    /// <summary>Shows the whole diagram.</summary>
    internal void Fit()
    {
        _fits = true;
        if (Bounds.Width <= 0 || Bounds.Height <= 0 || Scene is not { Boxes.Count: > 0, Bounds: var area })
        {
            return;
        }

        var zoom = Math.Min((Bounds.Width - FitMargin - FitMargin) / area.Width, (Bounds.Height - FitMargin - FitMargin) / area.Height);
        Zoom = Math.Clamp(zoom, MinimumZoom, 1);
        _offset = new((Bounds.Width * Half) - (area.Center.X * Zoom), (Bounds.Height * Half) - (area.Center.Y * Zoom));
        Zoomed.OnNext(Zoom);
        InvalidateVisual();
    }

    /// <summary>Changes the scale.</summary>
    /// <param name="zoom">Wanted scale.</param>
    /// <param name="point">Point in the view that stays in place, or null for the selected table or the center.</param>
    internal void SetZoom(double zoom, Point? point = null)
    {
        var anchor = point ?? (Selected is { } box && new Rect(Bounds.Size).Contains(ToView(box.Bounds.Center)) ? ToView(box.Bounds.Center) : new Rect(Bounds.Size).Center);
        var fixedPoint = ToDiagram(anchor);
        Zoom = Math.Clamp(zoom, MinimumZoom, MaximumZoom);
        _fits = false;
        _offset = anchor - (fixedPoint * Zoom);
        Zoomed.OnNext(Zoom);
        InvalidateVisual();
    }

    /// <summary>Selects a table.</summary>
    /// <param name="box">Table, or null.</param>
    internal void Select(DiagramBox? box)
    {
        if (ReferenceEquals(box, Selected))
        {
            return;
        }

        var peer = ControlAutomationPeer.FromElement(this) as DiagramPeer;
        var before = peer?.Value;
        Selected = box;
        InvalidateVisual();
        SelectionChanged.OnNext(box);
        peer?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, peer.Value);
    }

    /// <summary>Moves the diagram by the shortest way that shows a table, and makes it large enough to read.</summary>
    /// <param name="box">Table.</param>
    internal void Reveal(DiagramBox box)
    {
        if (Bounds.Width <= 0)
        {
            return;
        }

        if (Zoom < DiagramPainter.DetailZoom)
        {
            Zoom = 1;
            _fits = false;
            _offset = new Rect(Bounds.Size).Center - (box.Bounds.Center * Zoom);
            Zoomed.OnNext(Zoom);
        }

        var place = new Rect(ToView(box.Position), box.Bounds.Size * Zoom);
        var shift = new Vector(Shift(place.X, place.Right, Bounds.Width), Shift(place.Y, place.Bottom, Bounds.Height));
        _fits = _fits && shift == default;
        _offset += shift;
        InvalidateVisual();

        static double Shift(double start, double end, double size)
        {
            var isFirst = start < RevealMargin || end - start > size - RevealMargin - RevealMargin;
            return isFirst ? RevealMargin - start : Math.Min(0, size - RevealMargin - end);
        }
    }

    /// <summary>Converts a point of the view.</summary>
    /// <param name="point">Point in this control.</param>
    /// <returns>Point in the diagram.</returns>
    internal Point ToDiagram(Point point) => (point - _offset) / Zoom;

    /// <summary>Converts a point of the diagram.</summary>
    /// <param name="point">Point in the diagram.</param>
    /// <returns>Point in this control.</returns>
    internal Point ToView(Point point) => (point * Zoom) + _offset;

    /// <inheritdoc/>
    protected override AutomationPeer OnCreateAutomationPeer() => new DiagramPeer(this);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BoundsProperty || Zoomed.IsDisposed)
        {
            return;
        }

        if (_fits)
        {
            Fit();
        }
    }
}
