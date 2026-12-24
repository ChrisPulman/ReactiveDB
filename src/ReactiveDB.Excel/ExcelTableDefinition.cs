// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Validates a structured worksheet table definition.</summary>
internal static class ExcelTableDefinition
{
    /// <summary>Parses the table metadata associated with one worksheet.</summary>
    /// <param name="root">Table definition root element.</param>
    /// <param name="sheetName">Owning worksheet name.</param>
    /// <returns>The validated table metadata.</returns>
    /// <exception cref="InvalidDataException">The table definition is malformed or inconsistent.</exception>
    internal static ExcelTable Parse(XElement root, string sheetName)
    {
        if (root.Name.LocalName != "table")
        {
            throw new InvalidDataException("Invalid worksheet table root.");
        }

        var name = ExcelText.Decode(Required(root, "displayName"));
        var reference = Required(root, "ref");
        var rectangle = Rectangle(reference);
        var header = RowCount(root, "headerRowCount", 1);
        var totals = RowCount(root, "totalsRowCount", 0);
        if (header + totals > rectangle.End.Row - rectangle.Start.Row + 1)
        {
            throw new InvalidDataException("Table headers and totals exceed the table range.");
        }

        var columns = Columns(root);
        if (columns.Count != rectangle.End.Column - rectangle.Start.Column + 1)
        {
            throw new InvalidDataException("Table columns do not match the table range.");
        }

        return new(name, sheetName, reference, columns, header, totals);
    }

    /// <summary>Checks an optional declared element count against its actual value.</summary>
    /// <param name="declared">Declared unsigned count, or null when omitted.</param>
    /// <param name="actual">Number of matching elements.</param>
    /// <exception cref="InvalidDataException">The count is malformed or inconsistent.</exception>
    internal static void CheckCount(string? declared, int actual)
    {
        if (declared is not null && (!int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count != actual))
        {
            throw new InvalidDataException("Declared table element count is invalid.");
        }
    }

    /// <summary>Reads a required nonblank attribute.</summary>
    /// <param name="element">Metadata element.</param>
    /// <param name="name">Unqualified attribute name.</param>
    /// <returns>Attribute value.</returns>
    /// <exception cref="InvalidDataException">The attribute is missing or blank.</exception>
    private static string Required(XElement element, string name)
    {
        var value = (string?)element.Attribute(name);
        return !string.IsNullOrWhiteSpace(value) ? value : throw new InvalidDataException("Required table metadata is missing.");
    }

    /// <summary>Parses a bounded ordered worksheet rectangle.</summary>
    /// <param name="reference">A1 reference text.</param>
    /// <returns>The parsed rectangle.</returns>
    /// <exception cref="InvalidDataException">The reference is invalid.</exception>
    private static ExcelRectangle Rectangle(string reference)
    {
        try
        {
            return ExcelRectangle.Parse(reference);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Invalid table range.", error);
        }
    }

    /// <summary>Reads an optional zero-or-one row count.</summary>
    /// <param name="root">Table root.</param>
    /// <param name="name">Attribute name.</param>
    /// <param name="fallback">Value used when absent.</param>
    /// <returns>The row count.</returns>
    /// <exception cref="InvalidDataException">The row count is not zero or one.</exception>
    private static int RowCount(XElement root, string name, int fallback)
    {
        var text = (string?)root.Attribute(name);
        if (text is null)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is 0 or 1
            ? count
            : throw new InvalidDataException("Table row count must be zero or one.");
    }

    /// <summary>Reads direct table columns with ordinal-ignore-case uniqueness.</summary>
    /// <param name="root">Table root.</param>
    /// <returns>Read-only column names in document order.</returns>
    /// <exception cref="InvalidDataException">The collection or a column is invalid.</exception>
    private static ReadOnlyCollection<string> Columns(XElement root)
    {
        XElement? collection = null;
        foreach (var child in root.Elements(root.Name.Namespace + "tableColumns"))
        {
            if (collection is not null)
            {
                throw new InvalidDataException("Duplicate table column collection.");
            }

            collection = child;
        }

        if (collection is null)
        {
            throw new InvalidDataException("Table column collection is missing.");
        }

        var names = new List<string>();
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in collection.Elements(collection.Name.Namespace + "tableColumn"))
        {
            var name = ExcelText.Decode(Required(child, "name"));
            if (!unique.Add(name))
            {
                throw new InvalidDataException("Duplicate table column name.");
            }

            names.Add(name);
        }

        CheckCount((string?)collection.Attribute("count"), names.Count);
        return names.AsReadOnly();
    }
}
