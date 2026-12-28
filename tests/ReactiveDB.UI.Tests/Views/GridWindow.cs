// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>A window that contains only a grid, used with real keys and pointer input.</summary>
internal sealed class GridWindow : IDisposable
{
    /// <summary>Window width.</summary>
    private const double WindowWidth = 800;

    /// <summary>Window height.</summary>
    private const double WindowHeight = 480;

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Initializes a new instance of the <see cref="GridWindow"/> class.</summary>
    /// <param name="source">Displayed rows, or null.</param>
    private GridWindow(IRowSource? source)
    {
        Panel = GridPanel.Create(Reports.Add);
        Window = new() { Width = WindowWidth, Height = WindowHeight, Content = Panel };
        Window.Show();
        Grid.Show(source);
        Interface.Focus(Grid);
        Draw();
    }

    /// <summary>Gets the window.</summary>
    internal Window Window { get; }

    /// <summary>Gets the grid with its scroll bars.</summary>
    internal GridPanel Panel { get; }

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => Panel.Grid;

    /// <summary>Gets the reported outcomes.</summary>
    internal List<string> Reports { get; } = [];

    /// <inheritdoc/>
    public void Dispose()
    {
        Window.Close();
        Panel.Dispose();
    }

    /// <summary>Runs a check on the interface thread.</summary>
    /// <param name="source">Displayed rows, or null.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(IRowSource? source, Func<GridWindow, Task> check) => Interface.RunAsync(async (_, _) =>
    {
        using var window = new GridWindow(source);
        await check(window);
    });

    /// <summary>Handles waiting work and draws one frame.</summary>
    internal static void Draw()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Reads a color of the drawn window.</summary>
    /// <param name="point">Place in the window.</param>
    /// <returns>The color.</returns>
    internal Avalonia.Media.Color ColorAt(Point point)
    {
        using var frame = Window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var place = ((int)point.Y * pixels.RowBytes) + ((int)point.X * sizeof(int));
        var color = Avalonia.Media.Color.FromUInt32((uint)System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, place));
        return pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? color : new(color.A, color.B, color.G, color.R);
    }

    /// <summary>Presses and releases a key.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Keys held at the same time.</param>
    internal void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks a place.</summary>
    /// <param name="point">Position in the window.</param>
    /// <param name="button">Mouse button.</param>
    /// <param name="modifiers">Keys held at the same time.</param>
    internal void Click(Point point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseDown(point, button, modifiers);
        Window.MouseUp(point, button, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Gets the center of a cell.</summary>
    /// <param name="row">Row.</param>
    /// <param name="position">Column position.</param>
    /// <returns>Position in the window.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Point Cell(int row, int position) => Place(position, Grid.Top(row) + (Grid.RowHeight * Half));

    /// <summary>Gets the center of a column name.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>Position in the window.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Point Header(int position) => Place(position, Grid.HeaderHeight * Half);

    /// <summary>Gets a place inside a column.</summary>
    /// <param name="position">Column position.</param>
    /// <param name="top">Height in the grid.</param>
    /// <returns>Position in the window.</returns>
    private Point Place(int position, double top)
    {
        var scroll = position < Grid.Columns.Frozen ? 0 : Grid.Offset.X;
        var left = Grid.Gutter + Grid.Columns.Left(position) + (Grid.Columns.Width(position) * Half) - scroll;
        return Grid.TranslatePoint(new(left, top), Window)!.Value;
    }
}
