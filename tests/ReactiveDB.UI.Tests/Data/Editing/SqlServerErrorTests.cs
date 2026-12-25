// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Checks that refused rows of SQL Server name their cell when the server chose the names of the rules.</summary>
public sealed class SqlServerErrorTests
{
    /// <summary>Table whose keys and checks have no names, with unique indexes of one and of several columns.</summary>
    private const string Script = """
        CREATE TABLE dbo.[odd ]] table] (
            id int PRIMARY KEY, code nvarchar(5) UNIQUE, mail varchar(20), region int, [the ]] number] int CHECK ([the ]] number] > 0), born date, place hierarchyid, area geography, page xml);
        CREATE UNIQUE INDEX [mail's index] ON dbo.[odd ]] table] (mail) WHERE mail IS NOT NULL;
        CREATE UNIQUE INDEX both ON dbo.[odd ]] table] (region DESC, born);
        CREATE TABLE dbo.notes (id int PRIMARY KEY, owner int NOT NULL REFERENCES dbo.[odd ]] table] (id));
        INSERT INTO dbo.[odd ]] table] (id, code, mail, region, [the ]] number], born) VALUES (1, 'a', 'a@b', 1, 1, '2026-01-31'), (2, 'b', 'b@b', 2, 2, '2026-01-31');
        INSERT INTO dbo.notes VALUES (1, 1)
        """;

    /// <summary>Explanation of the server for a path that it cannot read.</summary>
    private const string Path = "SqlHierarchyId.Parse failed because the input string 'x' is not a valid string representation of a SqlHierarchyId node.";

    /// <summary>A refused change names its column in the words of the application.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RefusedValuesNameCell()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const string number = "the ] number";
        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var table = await session.DescribeAsync(new(CatalogKind.Table, "odd ] table", scope.Schema), CancellationToken.None);
        await using var reader = session.OpenReader();
        var rows = await reader.ReadAsync(TestTable.Query(table, table.RowKey[0]), 0, 1 + 1, CancellationToken.None);
        (RowChange Change, string Expected)[] cases =
        [
            (Change.Update(rows[1], "id=1"), "0 id: Another row already has this value in 'id'."),
            (Change.Update(rows[1], "code=a"), "0 code: Another row already has this value in 'code'."),
            (Change.Update(rows[1], "mail=a@b"), "0 mail: Another row already has this value in 'mail'."),
            (Change.Update(rows[1], "region=1"), "0 : Another row already has the same combination of 'region' and 'born'."),
            (Change.With(Change.Update(rows[1], string.Empty), number, 0), $"0 {number}: The row breaks the rule [{number.Replace("]", "]]", StringComparison.Ordinal)}]>(0)."),
            (Change.Update(rows[1], "code=much too long"), "0 code: The value in 'code' is too long."),
            (Change.Insert("code=x"), "0 id: 'id' needs a value."),
            (Change.Delete(rows[0]), "0 : Rows in 'notes' still use this row."),
            (Change.Update(rows[1], "place=x"), $"0 place: The value in 'place' does not fit the type of the column. {Path}"),
            (Change.Update(rows[1], "born=2026-01-31;area=POINT (1 200)"), "0 area: The value in 'area' does not fit the type of the column. Latitude values must be between -90 and 90 degrees."),
            (Change.Update(rows[1], "code=<;page=<a"), "0 page: The value in 'page' does not fit the type of the column."),
            (Change.Update(rows[1], "code=<;region=x"), "0 region: The value in 'region' does not fit the type of the column."),
        ];
        var problems = new List<string>();
        foreach (var (change, expected) in cases)
        {
            var error = await Assert.That(async () => await session.Editor!.ApplyAsync(table, [change], CancellationToken.None)).Throws<RowChangeException>();
            if (Change.Text(error) != expected)
            {
                problems.Add($"{Change.Text(error)} instead of {expected}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }
}
