// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Opens and uses diagrams like a user.</summary>
internal static class DiagramProbe
{
    /// <summary>Center of a distance.</summary>
    private const double Half = 0.5;

    /// <summary>Opens the sample and its diagram.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The diagram.</returns>
    internal static async Task<DiagramPane> OpenSampleAsync(MainView view)
    {
        await view.Shell.Commands.RunAsync(CommandIds.Sample);
        return await OpenAsync(view);
    }

    /// <summary>Opens the diagram of the only source.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="schema">Schema, or null for the whole source.</param>
    /// <returns>The diagram.</returns>
    internal static async Task<DiagramPane> OpenAsync(MainView view, CatalogItem? schema = null)
    {
        await view.Shell.Commands.RunAsync(ModelFeature.ShowDiagram, new(view.Shell, view.Shell.Sources.Items[0], schema, null));
        return await WaitAsync(view);
    }

    /// <summary>Waits until a diagram has its tables.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The diagram.</returns>
    internal static async Task<DiagramPane> WaitAsync(MainView view)
    {
        DiagramPane? pane = null;
        await Interface.UntilAsync(() =>
        {
            pane = null;
            foreach (var visual in view.GetVisualDescendants())
            {
                pane ??= visual is DiagramPane { IsEffectivelyVisible: true } found ? found : null;
            }

            return pane?.Canvas.Scene is not null;
        });
        return pane!;
    }

    /// <summary>Finds a displayed table.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <param name="title">Table name.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidOperationException">The table is not displayed.</exception>
    internal static DiagramBox Find(DiagramCanvas canvas, string title)
    {
        foreach (var box in canvas.Scene!.Boxes)
        {
            if (box.Title == title)
            {
                return box;
            }
        }

        throw new InvalidOperationException($"{title} is not displayed.");
    }

    /// <summary>Lists the displayed tables.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <returns>Names in alphabetical order.</returns>
    internal static string Titles(DiagramCanvas canvas)
    {
        var titles = new List<string>();
        foreach (var box in canvas.Scene!.Boxes)
        {
            titles.Add(box.Title);
        }

        titles.Sort(StringComparer.Ordinal);
        return string.Join(',', titles);
    }

    /// <summary>Reports whether every table is visible.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <returns>Whether the diagram fits.</returns>
    internal static bool IsComplete(DiagramCanvas canvas)
    {
        var area = canvas.VisibleArea;
        foreach (var box in canvas.Scene!.Boxes)
        {
            if (!area.Contains(box.Bounds))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether a table covers another one.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <returns>Whether two tables overlap.</returns>
    internal static bool Overlaps(DiagramCanvas canvas)
    {
        var boxes = canvas.Scene!.Boxes;
        for (var index = 1; index < boxes.Count; index++)
        {
            for (var other = 0; other < index; other++)
            {
                if (boxes[index].Bounds.Intersects(boxes[other].Bounds))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Lists the places of the displayed tables.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <returns>Places by table name.</returns>
    internal static Dictionary<string, Point> Places(DiagramCanvas canvas)
    {
        var places = new Dictionary<string, Point>(StringComparer.Ordinal);
        foreach (var box in canvas.Scene!.Boxes)
        {
            places.Add(box.Title, box.Position);
        }

        return places;
    }

    /// <summary>Reads the color of the outline of a table in the middle of its left side.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <param name="title">Table name.</param>
    /// <returns>The color.</returns>
    internal static Color Outline(DiagramCanvas canvas, string title)
    {
        var bounds = Find(canvas, title).Bounds;
        var place = canvas.ToView(new(bounds.X, bounds.Bottom - DiagramPainter.Corner - DiagramPainter.Corner));
        using var image = new RenderTargetBitmap(new((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
        image.Render(canvas);
        var pixel = new int[1];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            image.CopyPixels(new((int)place.X, (int)place.Y, 1, 1), handle.AddrOfPinnedObject(), sizeof(int), sizeof(int));
        }
        finally
        {
            handle.Free();
        }

        var color = Color.FromUInt32((uint)pixel[0]);
        return image.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? new(color.A, color.B, color.G, color.R) : color;
    }

    /// <summary>Drags the pointer.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <param name="start">Start in the diagram control.</param>
    /// <param name="end">End in the diagram control.</param>
    internal static void Drag(DiagramCanvas canvas, Point start, Point end)
    {
        var window = TopLevel.GetTopLevel(canvas)!;
        var from = canvas.TranslatePoint(start, window)!.Value;
        var to = canvas.TranslatePoint(end, window)!.Value;
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove((from + to) * Half, RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
    }
}
