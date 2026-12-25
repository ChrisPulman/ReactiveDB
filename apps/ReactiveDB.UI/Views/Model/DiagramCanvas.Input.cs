// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Model;

/// <content>Pointer, keyboard and context menu.</content>
internal sealed partial class DiagramCanvas
{
    /// <summary>Scale change of one step.</summary>
    internal const double ZoomStep = 1.2;

    /// <summary>Distance after which a pressed pointer drags.</summary>
    private const double DragDistance = 4;

    /// <summary>Distance that a key moves the diagram.</summary>
    private const double PanStep = 60;

    /// <summary>Distance that a key moves a table.</summary>
    private const double MoveStep = 10;

    /// <summary>Weight of the distance beside the direction of an arrow key.</summary>
    private const double SideWeight = 2;

    /// <summary>Cursor over a column that can start a relation.</summary>
    private static readonly Cursor RelateCursor = new(StandardCursorType.Cross);

    /// <summary>Cursor over a table name.</summary>
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);

    /// <summary>What the pressed pointer does.</summary>
    private DiagramGesture _gesture;

    /// <summary>Whether the pointer moved far enough to drag.</summary>
    private bool _dragging;

    /// <summary>Pressed point in the view.</summary>
    private Point _pressed;

    /// <summary>Latest point in the view.</summary>
    private Point _pointer;

    /// <summary>Place of the diagram or of the table when the pointer was pressed.</summary>
    private Vector _origin;

    /// <summary>Pressed table.</summary>
    private DiagramBox? _box;

    /// <summary>Pressed row.</summary>
    private int _row;

    /// <summary>Row under a relation that is being drawn.</summary>
    private (DiagramBox Box, int Row)? _target;

    /// <summary>Ends together with the present gesture, or null when nobody waits for that.</summary>
    private TaskCompletionSource? _ended;

    /// <summary>Open context menu.</summary>
    private ContextMenu? _menu;

    /// <summary>Whether Shift+F10 is held. Its menu opens when F10 is released, even when Shift was released before.</summary>
    private bool _opensMenu;

    /// <summary>Gets a task that ends when the pressed pointer is released, or null while none is pressed.</summary>
    internal Task? Gesture => _gesture is DiagramGesture.None ? null : (_ended ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0 || e.Delta.Y == 0)
        {
            Pan(new Vector(e.Delta.X == 0 ? e.Delta.Y : e.Delta.X, 0) * PanStep);
        }
        else
        {
            SetZoom(Zoom * Math.Pow(ZoomStep, e.Delta.Y), e.GetPosition(this));
        }

        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _ = Focus();
        var properties = e.GetCurrentPoint(this).Properties;
        if (Scene is not { } scene || !(properties.IsLeftButtonPressed || properties.IsMiddleButtonPressed))
        {
            return;
        }

        e.Handled = true;
        _pressed = e.GetPosition(this);
        _pointer = _pressed;
        _dragging = false;
        _box = properties.IsMiddleButtonPressed ? null : scene.At(ToDiagram(_pressed), Selected);
        if (_box is null)
        {
            _gesture = DiagramGesture.Pan;
            _origin = _offset;
            if (properties.IsLeftButtonPressed)
            {
                Select(null);
            }

            return;
        }

        Select(_box);
        if (e.ClickCount > 1)
        {
            EndGesture();
            Opened.OnNext(Selected!);
            return;
        }

        _row = _box.RowAt(ToDiagram(_pressed));
        _gesture = _row >= 0 && CanRelate(_box) ? DiagramGesture.Relate : DiagramGesture.Move;
        _origin = _box.Position;
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        if (_gesture is DiagramGesture.None)
        {
            ShowCursor();
            return;
        }

        var distance = _pointer - _pressed;
        _dragging |= Math.Max(Math.Abs(distance.X), Math.Abs(distance.Y)) >= DragDistance;
        if (!_dragging)
        {
            return;
        }

        switch (_gesture)
        {
            case DiagramGesture.Pan:
            {
                _fits = false;
                _offset = _origin + distance;
                break;
            }

            case DiagramGesture.Move:
            {
                _box!.Position = (Point)(_origin + (distance / Zoom));
                break;
            }

            default:
            {
                var point = ToDiagram(_pointer);
                _target = Scene?.At(point, Selected) is { } box && !(ReferenceEquals(box, _box) && box.RowAt(point) == _row) ? (box, box.RowAt(point)) : null;
                break;
            }
        }

        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (gesture, dragging, box, row, target) = (_gesture, _dragging, _box, _row, _target);
        EndGesture();
        if (!dragging || box is null)
        {
            return;
        }

        if (gesture is DiagramGesture.Move)
        {
            Moved.OnNext(box);
        }
        else if (target is { } end)
        {
            RelationDrawn.OnNext(new(box, box.Columns[row].Name, end.Box, end.Row < 0 ? null : end.Box.Columns[end.Row].Name));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndGesture();
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional && Selected is null && SelectsFirst())
        {
            SelectFirst();
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Scene is null)
        {
            return;
        }

        _opensMenu = e is { Key: Key.F10, KeyModifiers: KeyModifiers.Shift };
        var command = Gestures.IsCommand(e.KeyModifiers);
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        if ((e.KeyModifiers & KeyModifiers.Alt) != 0)
        {
            return;
        }

        e.Handled = Direction(e.Key) is { } direction ? MoveBy(direction, command, shift) : Run(e.Key);
    }

    /// <inheritdoc/>
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (!e.Handled && e.Key is Key.F10 && _opensMenu)
        {
            e.Handled = OpenMenu(null);
        }

        _opensMenu &= e.Key is not Key.F10;
    }

    /// <summary>Converts an arrow key.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Its direction, or null for another key.</returns>
    private static Vector? Direction(Key key) => key switch
    {
        Key.Left => new(-1, 0),
        Key.Right => new(1, 0),
        Key.Up => new(0, -1),
        Key.Down => new(0, 1),
        _ => null,
    };

    /// <summary>Moves the diagram, the selected table or the selection.</summary>
    /// <param name="direction">Direction of the key.</param>
    /// <param name="pan">Whether the diagram moves.</param>
    /// <param name="move">Whether the selected table moves.</param>
    /// <returns>Always <see langword="true"/>, because the diagram uses every arrow key.</returns>
    private bool MoveBy(Vector direction, bool pan, bool move)
    {
        if (pan)
        {
            Pan(-direction * PanStep);
        }
        else if (!move)
        {
            SelectNext(direction);
        }
        else if (Selected is { } box)
        {
            box.Position += direction * MoveStep;
            Reveal(box);
            Moved.OnNext(box);
        }

        return true;
    }

    /// <summary>Runs the action of a key.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Whether the key has an action.</returns>
    private bool Run(Key key)
    {
        switch (key)
        {
            case Key.Enter when Selected is { } box:
            {
                Opened.OnNext(box);
                return true;
            }

            case Key.OemPlus or Key.Add:
            {
                SetZoom(Zoom * ZoomStep);
                return true;
            }

            case Key.OemMinus or Key.Subtract:
            {
                SetZoom(Zoom / ZoomStep);
                return true;
            }

            case Key.D0 or Key.NumPad0:
            {
                SetZoom(1);
                return true;
            }

            case Key.Home:
            {
                Fit();
                return true;
            }

            case Key.Escape when _gesture is not DiagramGesture.None:
            {
                CancelGesture();
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Moves the whole diagram.</summary>
    /// <param name="distance">Distance in the view.</param>
    private void Pan(Vector distance)
    {
        _fits = false;
        _offset += distance;
        InvalidateVisual();
    }

    /// <summary>Selects the first visible table.</summary>
    private void SelectFirst()
    {
        if (Scene is not { Boxes.Count: > 0 } scene)
        {
            return;
        }

        var area = VisibleArea;
        DiagramBox? first = null;
        foreach (var box in scene.Boxes)
        {
            if (area.Intersects(box.Bounds) && (first is null || box.Position.X + box.Position.Y < first.Position.X + first.Position.Y))
            {
                first = box;
            }
        }

        Select(first ?? scene.Boxes[0]);
    }

    /// <summary>Selects the nearest table in a direction.</summary>
    /// <param name="direction">Direction.</param>
    private void SelectNext(Vector direction)
    {
        if (Selected is not { } current || Scene is not { } scene)
        {
            SelectFirst();
            return;
        }

        var nearest = double.MaxValue;
        DiagramBox? next = null;
        foreach (var box in scene.Boxes)
        {
            var distance = box.Bounds.Center - current.Bounds.Center;
            var ahead = (distance.X * direction.X) + (distance.Y * direction.Y);
            var beside = Math.Abs((distance.X * direction.Y) - (distance.Y * direction.X));
            var cost = ahead + (beside * SideWeight);
            if (ahead > 1 && cost < nearest)
            {
                (nearest, next) = (cost, box);
            }
        }

        if (next is null)
        {
            return;
        }

        Select(next);
        Reveal(next);
    }

    /// <summary>Shows what a drag would do.</summary>
    private void ShowCursor()
    {
        var point = ToDiagram(_pointer);
        var cursor = Cursor.Default;
        if (Scene?.At(point, Selected) is { } box)
        {
            cursor = box.RowAt(point) >= 0 && CanRelate(box) ? RelateCursor : MoveCursor;
        }

        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    /// <summary>Forgets the pressed pointer.</summary>
    private void EndGesture()
    {
        _gesture = DiagramGesture.None;
        _dragging = false;
        _box = null;
        _target = null;
        InvalidateVisual();
        _ended?.SetResult();
        _ended = null;
    }

    /// <summary>Returns everything to where it was when the pointer was pressed.</summary>
    private void CancelGesture()
    {
        if (_gesture is DiagramGesture.Pan)
        {
            _offset = _origin;
        }
        else
        {
            _box!.Position = (Point)_origin;
        }

        EndGesture();
    }

    /// <summary>Draws the line of a new relation from its column to the pointer.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="colors">Colors.</param>
    private void DrawRelation(DrawingContext context, DiagramColors colors)
    {
        if (_gesture is not DiagramGesture.Relate || !_dragging || _box is not { } box)
        {
            return;
        }

        var row = box.RowBounds(_row);
        var start = ToView(new(ToDiagram(_pointer).X < row.Center.X ? row.X : row.Right, row.Center.Y));
        context.DrawLine(new Pen(colors.Accent, FocusWidth, DashStyle.Dash), start, _pointer);
    }

    /// <summary>Opens the context menu for a right click or the menu key.</summary>
    /// <param name="sender">This control.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e) => e.Handled |= OpenMenu(e.TryGetPosition(this, out var point) ? point : null);

    /// <summary>Opens the context menu at the pointer, or at the selected table for the keyboard.</summary>
    /// <param name="point">Place of the pointer, or null.</param>
    /// <returns>Whether a menu opened.</returns>
    private bool OpenMenu(Point? point)
    {
        if (Menu is not { } create || Scene is not { } scene)
        {
            return false;
        }

        var menu = new ContextMenu();
        var box = Selected;
        string? column = null;
        if (point is { } place)
        {
            box = scene.At(ToDiagram(place), Selected);
            Select(box);
            column = box?.RowAt(ToDiagram(place)) is >= 0 and var row ? box.Columns[row].Name : null;
        }
        else if (box is not null)
        {
            Reveal(box);
            menu.Placement = PlacementMode.AnchorAndGravity;
            menu.PlacementAnchor = PopupAnchor.BottomLeft;
            menu.PlacementGravity = PopupGravity.BottomRight;
            menu.PlacementRect = new Rect(ToView(box.Position), box.RowBounds(DiagramBox.TitleRow).Size * Zoom).Intersect(new(Bounds.Size));
        }

        var items = create(box, column);
        if (items.Count == 0)
        {
            return false;
        }

        _menu?.Close();
        _menu = menu;
        menu.ItemsSource = items;
        menu.Open(this);
        return true;
    }
}
