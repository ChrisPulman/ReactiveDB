// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the supported type catalog.</summary>
public sealed class SqlNativeTypesTests
{
    /// <summary>Checks canonical types, aliases and fixed widths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypesDescribeSupportedDeclarations()
    {
        var token = CancellationToken.None;
        var db = new Database();
        var rows = await db.Current.QuerySql("SELECT type_name, type_size, type_category FROM reactivedb_types() WHERE type_name = 'INTEGER'", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["type_size"]).IsEqualTo(sizeof(int));
        await Assert.That(rows[0]["type_category"]).IsEqualTo("numeric");
        var empty = await db.Current.QuerySql("SELECT type_name FROM reactivedb_types() WHERE type_name = 'UNKNOWN'", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_types()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Checks nullable and unknown identifiers and canonical alias resolution.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypeIdentifiersResolveDeclarations()
    {
        await Assert.That(SqlInformation.NativeTypeId(null)).IsNull();
        await Assert.That(SqlInformation.NativeTypeId("unknown")).IsNull();
        await Assert.That(SqlInformation.NativeTypeId(" int ")).IsEqualTo(SqlInformation.NativeTypeId("INTEGER"));
        await Assert.That(SqlInformation.NativeTypeId("NUMERIC(10, 2)")).IsEqualTo(SqlInformation.NativeTypeId("DECIMAL"));
        await Assert.That(SqlInformation.NativeTypeId("INTEGER[4]")).IsEqualTo(SqlInformation.NativeTypeId("ARRAY"));
        await Assert.That(SqlInformation.NativeTypeId("INTEGER[]")).IsEqualTo(SqlInformation.NativeTypeId("LIST"));
    }
}
