// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using Avalonia;
using ReactiveDB.UI.Data.Model;

namespace ReactiveDB.UI.Views.Model;

/// <summary>The tables and lines of a diagram with their places.</summary>
internal sealed class DiagramScene
{
    /// <summary>Boxes by position in the graph.</summary>
    private readonly Dictionary<int, DiagramBox> _byTable;

    /// <summary>Initializes a new instance of the <see cref="DiagramScene"/> class.</summary>
    /// <param name="graph">Tables and references.</param>
    /// <param name="boxes">Displayed tables.</param>
    /// <param name="lines">Displayed references.</param>
    /// <param name="byTable">Boxes by position in the graph.</param>
    private DiagramScene(ModelGraph graph, DiagramBox[] boxes, DiagramLine[] lines, Dictionary<int, DiagramBox> byTable)
    {
        Graph = graph;
        Boxes = boxes;
        Lines = lines;
        _byTable = byTable;
    }

    /// <summary>Gets all tables of the source.</summary>
    internal ModelGraph Graph { get; }

    /// <summary>Gets the displayed tables.</summary>
    internal IReadOnlyList<DiagramBox> Boxes { get; }

    /// <summary>Gets the references between displayed tables.</summary>
    internal IReadOnlyList<DiagramLine> Lines { get; }

    /// <summary>Gets the area that contains every box and line.</summary>
    internal Rect Bounds
    {
        get
        {
            Rect? bounds = null;
            foreach (var box in Boxes)
            {
                bounds = bounds?.Union(box.Bounds) ?? box.Bounds;
            }

            return bounds ?? default;
        }
    }

    /// <summary>Measures and arranges tables. This can take a while, so callers use a worker thread.</summary>
    /// <param name="graph">Tables and references.</param>
    /// <param name="tables">Positions of the displayed tables.</param>
    /// <param name="keysOnly">Whether only columns that belong to keys and references are listed.</param>
    /// <param name="fonts">Fonts to measure with.</param>
    /// <param name="places">Places that the user chose, by position in the graph.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The scene.</returns>
    internal static DiagramScene Create(
        ModelGraph graph,
        IReadOnlyCollection<int> tables,
        bool keysOnly,
        DiagramFonts fonts,
        IReadOnlyDictionary<int, Point> places,
        CancellationToken cancellationToken)
    {
        var boxes = new DiagramBox[tables.Count];
        var byTable = new Dictionary<int, DiagramBox>(tables.Count);
        var positions = new Dictionary<int, int>(tables.Count);
        var schema = Common(graph, tables);
        foreach (var table in tables)
        {
            var model = graph.Tables[table];
            var title = model.Item.Schema is { } name && name != schema ? $"{name}.{model.Item.Name}" : model.Item.Name;
            var box = new DiagramBox(table, model, title, keysOnly, fonts);
            positions.Add(table, byTable.Count);
            boxes[byTable.Count] = box;
            byTable.Add(table, box);
        }

        var lines = new List<DiagramLine>();
        var links = new List<(int From, int To)>();
        foreach (var link in graph.Links)
        {
            if (!byTable.TryGetValue(link.From, out var from) || !byTable.TryGetValue(link.To, out var to))
            {
                continue;
            }

            lines.Add(new(link, from, to));
            links.Add((positions[link.From], positions[link.To]));
        }

        Separate(lines);
        var arranged = ModelLayout.Arrange(Array.ConvertAll(boxes, static box => (box.Bounds.Width, box.Bounds.Height)), links, cancellationToken);
        for (var index = 0; index < boxes.Length; index++)
        {
            boxes[index].Position = places.TryGetValue(boxes[index].Table, out var place) ? place : new(arranged[index].X, arranged[index].Y);
        }

        if (places.Count != 0)
        {
            Uncover(boxes, places);
        }

        return new(graph, boxes, [.. lines], byTable);
    }

    /// <summary>Copies the present places, so that a worker thread can write them while the user moves tables.</summary>
    /// <returns>The copy.</returns>
    internal DiagramScene Copy()
    {
        var byTable = new Dictionary<int, DiagramBox>(Boxes.Count);
        var boxes = new DiagramBox[Boxes.Count];
        for (var index = 0; index < boxes.Length; index++)
        {
            boxes[index] = Boxes[index].Copy();
            byTable.Add(boxes[index].Table, boxes[index]);
        }

        var lines = new DiagramLine[Lines.Count];
        for (var index = 0; index < lines.Length; index++)
        {
            var link = Lines[index].Link;
            lines[index] = new(link, byTable[link.From], byTable[link.To]) { IsMixed = Lines[index].IsMixed };
        }

        return new(Graph, boxes, lines, byTable);
    }

    /// <summary>Finds a displayed table.</summary>
    /// <param name="table">Position in the graph.</param>
    /// <returns>The box, or null when it is not displayed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal DiagramBox? Find(int table) => _byTable.GetValueOrDefault(table);

    /// <summary>Finds the topmost box at a point.</summary>
    /// <param name="point">Point in the diagram.</param>
    /// <param name="first">Box that is drawn above the others, or null.</param>
    /// <returns>The box, or null.</returns>
    internal DiagramBox? At(Point point, DiagramBox? first)
    {
        if (first?.Bounds.Contains(point) is true)
        {
            return first;
        }

        for (var index = Boxes.Count - 1; index >= 0; index--)
        {
            if (Boxes[index].Bounds.Contains(point))
            {
                return Boxes[index];
            }
        }

        return null;
    }

    /// <summary>Moves tables down that cover others, which happens when tables are added beside places chosen by the user or show more columns.</summary>
    /// <param name="boxes">Tables.</param>
    /// <param name="places">Places that the user chose, which are kept if possible.</param>
    private static void Uncover(DiagramBox[] boxes, IReadOnlyDictionary<int, Point> places)
    {
        DiagramBox[] order = [.. boxes];
        Array.Sort(order, (left, right) =>
        {
            var chosen = places.ContainsKey(right.Table).CompareTo(places.ContainsKey(left.Table));
            var down = chosen != 0 ? chosen : left.Position.Y.CompareTo(right.Position.Y);
            return down != 0 ? down : left.Table.CompareTo(right.Table);
        });
        for (var index = 1; index < order.Length; index++)
        {
            // Each step moves the table further down, so it reaches free space.
            var other = 0;
            while (other < index)
            {
                if (order[index].Bounds.Intersects(order[other].Bounds))
                {
                    order[index].Position = order[index].Position.WithY(order[other].Bounds.Bottom + ModelLayout.RowGap);
                    other = 0;
                }
                else
                {
                    other++;
                }
            }
        }
    }

    /// <summary>Finds columns where optional and required references end.</summary>
    /// <param name="lines">References.</param>
    private static void Separate(List<DiagramLine> lines)
    {
        var kinds = new Dictionary<(int Table, string Column), (bool Optional, bool Required)>();
        foreach (var line in lines)
        {
            ref var kind = ref CollectionsMarshal.GetValueRefOrAddDefault(kinds, (line.To.Table, line.Target), out _);
            kind = (kind.Optional || line.IsOptional, kind.Required || !line.IsOptional);
        }

        foreach (var line in lines)
        {
            line.IsMixed = kinds[(line.To.Table, line.Target)] is (true, true);
        }
    }

    /// <summary>Finds the schema of most tables, whose name is left out.</summary>
    /// <param name="graph">Tables.</param>
    /// <param name="tables">Displayed tables.</param>
    /// <returns>The schema, or null.</returns>
    private static string? Common(ModelGraph graph, IReadOnlyCollection<int> tables)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        string? common = null;
        foreach (var table in tables)
        {
            if (graph.Tables[table].Item.Schema is not { } schema)
            {
                continue;
            }

            var count = counts.GetValueOrDefault(schema) + 1;
            counts[schema] = count;
            common = common is null || count > counts[common] ? schema : common;
        }

        return common;
    }
}
