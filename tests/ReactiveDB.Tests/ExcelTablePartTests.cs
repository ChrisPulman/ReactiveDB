// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks worksheet table part identities, cardinality and structural boundaries.</summary>
public sealed class ExcelTablePartTests
{
    /// <summary>Malformed direct table part declarations are rejected before discovery returns metadata.</summary>
    /// <param name="parts">Worksheet table part markup.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<tableParts/><tableParts/>")]
    [Arguments("<tableParts><tablePart/></tableParts>")]
    [Arguments("<tableParts><tablePart id=''/></tableParts>")]
    [Arguments("<tableParts><tablePart id=' '/></tableParts>")]
    [Arguments("<tableParts><tablePart id='r1' r:id='different'/></tableParts>")]
    [Arguments("<tableParts><tablePart id='r1'/><tablePart id='r1'/></tableParts>")]
    [Arguments("<tableParts count='2'><tablePart id='r1'/></tableParts>")]
    [Arguments("<tableParts count='0'><tablePart id='r1'/></tableParts>")]
    [Arguments("<tableParts count='-1'/>")]
    [Arguments("<tableParts count='invalid'/>")]
    public async Task MalformedPartDeclarationsAreRejectedAsync(string parts)
    {
        await using var stream = ExcelTableFixture.Create(parts: parts);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Foreign namespace and nested table metadata are ignored rather than interpreted as direct declarations.</summary>
    /// <param name="parts">Markup containing decoys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<other:tableParts xmlns:other='urn:other'><other:tablePart/></other:tableParts>")]
    [Arguments("<wrapper><tableParts><tablePart/></tableParts></wrapper>")]
    [Arguments("<tableParts count='0'><wrapper><tablePart/></wrapper></tableParts>")]
    [Arguments("<tableParts count='0'><other:tablePart xmlns:other='urn:other'/></tableParts>")]
    public async Task NamespaceAndDepthDecoysAreIgnoredAsync(string parts)
    {
        await using var stream = ExcelTableFixture.Create(parts: parts);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Empty table part collections leave orphan table files undiscovered.</summary>
    /// <param name="parts">Empty declaration form.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("<tableParts/>")]
    [Arguments("<tableParts count='0'/>")]
    public async Task EmptyTablePartsProduceNoTablesAsync(string parts)
    {
        await using var stream = ExcelTableFixture.Create(parts: parts);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream);
        await Assert.That(tables.Count).IsEqualTo(0);
    }

    /// <summary>The declared relationship namespace resolves a valid r-prefixed identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamespacedRelationshipIdIsAcceptedAsync()
    {
        await using var stream = ExcelTableFixture.Create(parts: "<tableParts count='1'><tablePart r:id='r1'/></tableParts>");
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo("Sensors");
    }
}
