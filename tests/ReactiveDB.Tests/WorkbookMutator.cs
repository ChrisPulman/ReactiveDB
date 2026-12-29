// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Changes the XML parts of a workbook and packs them again, so that the changes pass the checksums of the package.</summary>
/// <param name="mutator">Source of deterministic changes.</param>
internal sealed class WorkbookMutator(BoundedMutator mutator)
{
    /// <summary>Most changes to one workbook.</summary>
    private const int MaximumEdits = 3;

    /// <summary>One of this many workbooks is changed without its structure.</summary>
    private const int RawPeriod = 6;

    /// <summary>One of this many parts is changed without its structure.</summary>
    private const int BytePeriod = 4;

    /// <summary>Number of element changes.</summary>
    private const int ElementEdits = 8;

    /// <summary>Texts at and beyond the limits of coordinates, numbers, dates, identifiers and paths.</summary>
    private static readonly string[] Texts =
    [
        string.Empty, "-1", "0", "1", "99999999999", "2147483647", "4294967296", "1e999", "NaN", "A1", "XFE1048577", "XFD1048576", "A1:XFD1048576", "ZZZZZZZ9", "B2", "x",
        "../../x", "/", "true", "_x000", "rId1", "Data!$A$1:$XFD$1048576", "s", "d", "b", "n", "str", "9999-99-99", "-0.5", "1e300", "2958466", "\uFFFD",
    ];

    /// <summary>Changes one workbook.</summary>
    /// <param name="workbook">Valid package.</param>
    /// <returns>Changed package.</returns>
    internal byte[] Mutate(byte[] workbook)
    {
        if (mutator.Next(RawPeriod) == 0)
        {
            return mutator.Mutate(workbook);
        }

        var parts = Read(workbook);
        var edits = 1 + mutator.Next(MaximumEdits);
        for (var edit = 0; edit < edits; edit++)
        {
            var index = mutator.Next(parts.Count);
            var (name, content) = parts[index];
            parts[index] = (name, mutator.Next(BytePeriod) == 0 ? mutator.Mutate(content) : MutateXml(content));
        }

        return Write(parts);
    }

    /// <summary>Unpacks a workbook.</summary>
    /// <param name="workbook">Package.</param>
    /// <returns>Names and contents in order.</returns>
    private static List<(string Name, byte[] Content)> Read(byte[] workbook)
    {
        var parts = new List<(string Name, byte[] Content)>();
        using var archive = new ZipArchive(new MemoryStream(workbook));
        foreach (var entry in archive.Entries)
        {
            using var input = entry.Open();
            using var content = new MemoryStream();
            input.CopyTo(content);
            parts.Add((entry.FullName, content.ToArray()));
        }

        return parts;
    }

    /// <summary>Packs a workbook without compression.</summary>
    /// <param name="parts">Names and contents.</param>
    /// <returns>Package.</returns>
    private static byte[] Write(List<(string Name, byte[] Content)> parts)
    {
        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, true))
        {
            foreach (var (name, content) in parts)
            {
                using var output = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                output.Write(content);
            }
        }

        return package.ToArray();
    }

    /// <summary>Changes one element and keeps the XML well formed.</summary>
    /// <param name="content">XML part, possibly damaged by an earlier change.</param>
    /// <returns>Changed part.</returns>
    private byte[] MutateXml(byte[] content)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(new MemoryStream(content));
        }
        catch (System.Xml.XmlException)
        {
            return content;
        }

        var elements = new List<XElement>(document.Descendants());
        Edit(elements[mutator.Next(elements.Count)]);
        using var changed = new MemoryStream();
        document.Save(changed, SaveOptions.DisableFormatting);
        return changed.ToArray();
    }

    /// <summary>Removes, repeats or changes an element or one of its attributes.</summary>
    /// <param name="element">Element.</param>
    private void Edit(XElement element)
    {
        const int repeat = 1;
        const int content = 2;
        const int attribute = 3;
        var text = Texts[mutator.Next(Texts.Length)];
        var attributes = new List<XAttribute>(element.Attributes()).FindAll(static item => !item.IsNamespaceDeclaration && item.Name.Namespace != XNamespace.Xml);
        switch (mutator.Next(ElementEdits))
        {
            case 0 when element.Parent is not null:
            {
                element.Remove();
                break;
            }

            case repeat when element.Parent is not null:
            {
                element.AddAfterSelf(new XElement(element));
                break;
            }

            case attribute when attributes.Count != 0:
            {
                attributes[mutator.Next(attributes.Count)].Remove();
                break;
            }

            case > content when attributes.Count != 0:
            {
                attributes[mutator.Next(attributes.Count)].Value = text;
                break;
            }

            default:
            {
                element.Value = text;
                break;
            }
        }
    }
}
