// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds independently authored workbooks for temporal value tests.</summary>
internal static class ExcelTemporalFixture
{
    /// <summary>Creates a workbook with supplied cells and optional styles and date system.</summary>
    /// <param name="cells">Raw cell elements for the first worksheet row.</param>
    /// <param name="styles">Raw child elements for the style sheet, or null to omit the part.</param>
    /// <param name="date1904">Raw workbook date1904 attribute value, or null to omit it.</param>
    /// <returns>A workbook stream positioned at its start.</returns>
    internal static MemoryStream Open(string cells, string? styles = null, string? date1904 = null)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var styleOverride = styles is null ? string.Empty : "<Override PartName='/xl/styles.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml'/>";
            Part(archive, "[Content_Types].xml", $$"""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                {{styleOverride}}
                </Types>
                """);
            Part(archive, "_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            var workbookProperties = date1904 is null ? string.Empty : $"<workbookPr date1904='{date1904}'/>";
            const string root = "<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'";
            Part(
                archive,
                "xl/workbook.xml",
                $"{root} xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>{workbookProperties}<sheets><sheet name='Sheet1' sheetId='1' r:id='rId1'/></sheets></workbook>");
            var styleRelationship = styles is null ? string.Empty : "<Relationship Id='rId2' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles' Target='styles.xml'/>";
            Part(archive, "xl/_rels/workbook.xml.rels", $$"""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                {{styleRelationship}}
                </Relationships>
                """);
            Part(archive, "xl/worksheets/sheet1.xml", $"<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheetData><row r='1'>{cells}</row></sheetData></worksheet>");
            if (styles is not null)
            {
                Part(archive, "xl/styles.xml", $"<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>{styles}</styleSheet>");
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Creates cell format entries in the supplied order.</summary>
    /// <param name="ids">Number format identifiers.</param>
    /// <returns>Cell format XML without an implicit default entry.</returns>
    internal static string Styles(params int[] ids)
    {
        var xml = new StringBuilder("<cellXfs>");
        foreach (var id in ids)
        {
            _ = xml.Append("<xf numFmtId='").Append(id.ToString(CultureInfo.InvariantCulture)).Append("'/>");
        }

        return xml.Append("</cellXfs>").ToString();
    }

    /// <summary>Writes one workbook package part.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="name">Part path.</param>
    /// <param name="xml">XML content.</param>
    private static void Part(ZipArchive archive, string name, string xml)
    {
        using var output = archive.CreateEntry(name).Open();
        using var writer = new StreamWriter(output);
        writer.Write(xml);
    }
}
