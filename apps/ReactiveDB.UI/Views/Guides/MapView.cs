// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Draws points, lines and areas. The mouse or the arrow keys move the map, and the wheel or plus and minus change its size.</summary>
internal sealed class MapView : Control
{
    /// <summary>Factor of one step of the wheel or one key.</summary>
    internal const double ZoomStep = 1.4;

    /// <summary>Pixels that an arrow key moves the map.</summary>
    private const double MoveStep = 60;

    /// <summary>Distance in pixels within which a shape is found.</summary>
    private const double Reach = 8;

    /// <summary>Distance in pixels after which a pressed button moves the map instead of selecting a shape.</summary>
    private const double DragStart = 4;

    /// <summary>Text size relative to that of the interface.</summary>
    private const double SmallText = 11;

    /// <summary>Width of the line around the selected shape.</summary>
    private const double SelectionWidth = 3;

    /// <summary>Width of the frame that shows where the keyboard is.</summary>
    private const double FocusWidth = 2;

    /// <summary>Identifies the background.</summary>
    private static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<MapView, IBrush?>("Surface");

    /// <summary>Identifies the brush of the lines behind the shapes.</summary>
    private static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<MapView, IBrush?>("Line");

    /// <summary>Identifies the brush of the numbers.</summary>
    private static readonly StyledProperty<IBrush?> MutedProperty = AvaloniaProperty.Register<MapView, IBrush?>("Muted");

    /// <summary>Identifies the brush of the selected shape.</summary>
    private static readonly StyledProperty<IBrush?> TextProperty = AvaloniaProperty.Register<MapView, IBrush?>("Text");

    /// <summary>Identifies the brush of the shapes.</summary>
    private static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<MapView, IBrush?>("Accent");

    /// <summary>What the keys do.</summary>
    private static readonly Dictionary<Key, Action<MapView>> Keys = new()
    {
        [Key.Left] = static view => view.Move(view._camera.Move(MoveStep, 0)),
        [Key.Right] = static view => view.Move(view._camera.Move(-MoveStep, 0)),
        [Key.Up] = static view => view.Move(view._camera.Move(0, MoveStep)),
        [Key.Down] = static view => view.Move(view._camera.Move(0, -MoveStep)),
        [Key.Add] = static view => view.Zoom(ZoomStep),
        [Key.OemPlus] = static view => view.Zoom(ZoomStep),
        [Key.Subtract] = static view => view.Zoom(1 / ZoomStep),
        [Key.OemMinus] = static view => view.Zoom(1 / ZoomStep),
        [Key.PageDown] = static view => view.SelectNext(1),
        [Key.PageUp] = static view => view.SelectNext(-1),
        [Key.Home] = static view => view.ShowAll(),
        [Key.Escape] = static view => view.Select(-1),
    };

    /// <summary>Prepared shapes, or null after a change of the size.</summary>
    private MapDrawing? _drawing;

    /// <summary>Current view.</summary>
    private MapCamera _camera;

    /// <summary>Index of the selected shape, or a negative number.</summary>
    private int _selected = -1;

    /// <summary>Shape below the pointer, or a negative number.</summary>
    private int _pointed = -1;

    /// <summary>Position at which the button was pressed, and the latest position, or null.</summary>
    private (Point Start, Point Last, bool IsMoving)? _pressed;

    /// <summary>Whether the user has not moved the map, so that it fits into every new size.</summary>
    private bool _isWhole = true;

    /// <summary>Initializes static members of the <see cref="MapView"/> class.</summary>
    static MapView()
    {
        AffectsRender<MapView>(SurfaceProperty, LineProperty, MutedProperty, TextProperty, AccentProperty, IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<MapView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<MapView>(true);
    }

    /// <summary>Gets or sets the action that is called when another shape is selected.</summary>
    internal Action? Selection { get; set; }

    /// <summary>Gets the function that returns the values of a shape with a text between them.</summary>
    internal required Func<MapShape, string, string> Describe { get; init; }

    /// <summary>Gets the shapes.</summary>
    internal MapLayer Layer { get; private set; } = MapLayer.Empty;

    /// <summary>Gets the selected shape, or null.</summary>
    internal MapShape? Selected => _selected < 0 ? null : Layer.Shapes[_selected];

    /// <summary>Gets the current view.</summary>
    internal MapCamera Camera => _camera;

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(GetValue(SurfaceProperty) ?? Brushes.Transparent, new(Bounds.Size));
        if (Layer.Shapes.Count == 0 || GetValue(AccentProperty) is not { } accent)
        {
            return;
        }

        MapGrid.Draw(context, _camera, Layer.Bounds.IsEarth, GetValue(LineProperty), GetValue(MutedProperty), SmallText);
        if (_drawing is null || !_drawing.Covers(_camera))
        {
            _drawing = MapDrawing.Create(Layer.Shapes, _camera);
        }

        _drawing.Draw(context, _camera, accent, GetValue(SurfaceProperty));
        if (Selected is { } shape && GetValue(TextProperty) is { } text)
        {
            MapDrawing.Create([shape], _camera).Outline(context, new Pen(text, SelectionWidth, lineJoin: PenLineJoin.Round));
        }

        if (IsFocused)
        {
            context.DrawRectangle(new Pen(accent, FocusWidth), new Rect(Bounds.Size).Deflate(1));
        }
    }

    /// <summary>Creates a map whose colors follow the theme.</summary>
    /// <param name="describe">Returns the values of a shape with a text between them.</param>
    /// <returns>The control.</returns>
    internal static MapView Create(Func<MapShape, string, string> describe)
    {
        var view = new MapView { Describe = describe };
        foreach (var (property, key) in (ReadOnlySpan<(StyledProperty<IBrush?>, string)>)
            [(SurfaceProperty, Palette.Surface), (LineProperty, Palette.Line), (MutedProperty, Palette.Muted), (TextProperty, Palette.Text), (AccentProperty, Palette.Accent)])
        {
            _ = Build.Paint(view, property, key);
        }

        ToolTip.SetPlacement(view, PlacementMode.Pointer);
        return view;
    }

    /// <summary>Shows other shapes.</summary>
    /// <param name="layer">Shapes.</param>
    /// <param name="keepsView">Whether they come from the same query as the present ones, so that the visible part and the selected shape stay. Otherwise all of them are visible.</param>
    internal void Show(MapLayer layer, bool keepsView = false)
    {
        var (chosen, isWhole) = (keepsView ? Selected : null, !keepsView || _isWhole);
        Select(-1);
        Layer = layer;
        _drawing = null;
        _pointed = -1;
        ToolTip.SetTip(this, null);
        Select(chosen is null ? -1 : IndexOf(chosen));
        if (isWhole)
        {
            ShowAll();
        }
        else
        {
            InvalidateVisual();
        }
    }

    /// <summary>Shows every shape.</summary>
    internal void ShowAll()
    {
        _isWhole = true;
        Move(MapCamera.Fit(Layer, Bounds.Width, Bounds.Height));
        _isWhole = true;
    }

    /// <summary>Enlarges or reduces the map around its middle.</summary>
    /// <param name="factor">Factor.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Zoom(double factor) => Zoom(factor, new Rect(Bounds.Size).Center);

    /// <summary>Selects the next or an earlier shape, and moves the map when it is not visible.</summary>
    /// <param name="step">Number of shapes.</param>
    internal void SelectNext(int step)
    {
        var count = Layer.Shapes.Count;
        if (count == 0)
        {
            return;
        }

        Select(_selected < 0 ? 0 : (_selected + step + count) % count);
        var bounds = Selected!.Bounds;
        if (!bounds.Touches(_camera.Bounds))
        {
            Move(_camera with { Middle = bounds.Middle });
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationPeer OnCreateAutomationPeer() => new MapPeer(this);

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _drawing = null;
        _camera = _isWhole ? MapCamera.Fit(Layer, e.NewSize.Width, e.NewSize.Height) : _camera.Resize(e.NewSize.Width, e.NewSize.Height);
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            return;
        }

        // Escape closes a selection first and has its usual meaning afterwards.
        if ((e.Key is Key.Escape && _selected < 0) || !Keys.TryGetValue(e.Key, out var action))
        {
            return;
        }

        action(this);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Zoom(Math.Pow(ZoomStep, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = e.GetPosition(this);
        _ = Focus(NavigationMethod.Pointer);
        if (e.ClickCount > 1)
        {
            Zoom(ZoomStep * ZoomStep, position);
        }

        _pressed = (position, position, false);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_pressed is not { } pressed)
        {
            PointAt(position);
            return;
        }

        var way = position - pressed.Last;
        if (!pressed.IsMoving && Point.Distance(position, pressed.Start) < DragStart)
        {
            return;
        }

        _pressed = (pressed.Start, position, true);
        Move(_camera.Move(way.X, way.Y));
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed is not { } pressed)
        {
            return;
        }

        _pressed = null;
        e.Pointer.Capture(null);
        if (!pressed.IsMoving)
        {
            Select(Find(pressed.Start));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = null;
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointed = -1;
        ToolTip.SetTip(this, null);
    }

    /// <summary>Finds a shape again after its query was repeated.</summary>
    /// <param name="shape">Earlier shape.</param>
    /// <returns>Index of the shape at the same positions, or a negative number. When several rows have these positions, the same row is preferred.</returns>
    private int IndexOf(MapShape shape)
    {
        var found = -1;
        for (var index = 0; index < Layer.Shapes.Count; index++)
        {
            var candidate = Layer.Shapes[index];
            if (candidate.Points.AsSpan().SequenceEqual(shape.Points) && (found < 0 || candidate.Row == shape.Row))
            {
                found = index;
            }
        }

        return found;
    }

    /// <summary>Selects a shape.</summary>
    /// <param name="index">Index, or a negative number for none.</param>
    private void Select(int index)
    {
        if (index == _selected)
        {
            return;
        }

        _selected = index;
        InvalidateVisual();
        Selection?.Invoke();
        if (ControlAutomationPeer.FromElement(this) is { } peer)
        {
            peer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, null, (peer as MapPeer)?.Value);
        }
    }

    /// <summary>Shows the values of the shape below the pointer.</summary>
    /// <param name="position">Pointer.</param>
    private void PointAt(Point position)
    {
        var found = Find(position);
        if (found == _pointed)
        {
            return;
        }

        _pointed = found;
        ToolTip.SetTip(this, found < 0 ? null : Describe(Layer.Shapes[found], "\n"));
    }

    /// <summary>Finds the nearest shape. Points and lines win over areas around them.</summary>
    /// <param name="position">Position in pixels.</param>
    /// <returns>The index, or a negative number.</returns>
    private int Find(Point position)
    {
        if (Layer.Shapes.Count == 0)
        {
            return -1;
        }

        var (x, y) = _camera.ToMap(new(position.X, position.Y));
        var reach = Reach / _camera.Scale;
        var near = new MapBounds(x - (reach / _camera.Stretch), y - reach, x + (reach / _camera.Stretch), y + reach);
        var (found, smallest) = (-1, (Area: double.PositiveInfinity, Distance: double.PositiveInfinity));
        for (var index = 0; index < Layer.Shapes.Count; index++)
        {
            var shape = Layer.Shapes[index];
            if (!shape.Bounds.Touches(near))
            {
                continue;
            }

            var distance = shape.Distance(x, y, _camera.Stretch);
            if (distance > reach)
            {
                continue;
            }

            var bounds = shape.Bounds;
            var rank = (Area: shape.Kind is ShapeKind.Area ? (bounds.Right - bounds.Left) * (bounds.Top - bounds.Bottom) : 0, distance);
            if (rank.CompareTo(smallest) < 0)
            {
                (found, smallest) = (index, rank);
            }
        }

        return found;
    }

    /// <summary>Enlarges or reduces the map around a position.</summary>
    /// <param name="factor">Factor.</param>
    /// <param name="position">Position that stays, in pixels.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Zoom(double factor, Point position) => Move(_camera.Zoom(factor, new(position.X, position.Y), MapCamera.Fit(Layer, Bounds.Width, Bounds.Height)));

    /// <summary>Shows another part of the map.</summary>
    /// <param name="camera">View.</param>
    private void Move(in MapCamera camera)
    {
        _isWhole = false;
        _camera = camera;
        InvalidateVisual();
    }
}
