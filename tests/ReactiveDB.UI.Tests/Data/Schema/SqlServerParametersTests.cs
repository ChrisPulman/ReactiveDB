// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Tests the default values that are read from the text of functions and procedures of SQL Server.</summary>
public sealed class SqlServerParametersTests
{
    /// <summary>Verifies that every form of a default value is found, and that the body is not read.</summary>
    /// <param name="definition">Text after the name.</param>
    /// <param name="expected">Default value of each parameter.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("@a int, @b int AS SELECT @a = 5", "|")]
    [Arguments("@a nvarchar(40) = N'x, y', @b decimal(10, 2) = -1.5 AS SELECT 1", "N'x, y'|-1.5")]
    [Arguments("(@a AS int = 5 OUTPUT, @b varchar(3) = NULL) WITH RECOMPILE AS SELECT @b = 'z'", "5|NULL")]
    [Arguments("(@a int = 1, -- first = 2\n @b int = 0x0F) RETURNS int AS BEGIN DECLARE @c int = 3; RETURN @c; END", "1|0x0F")]
    [Arguments("@A int = 7, @b app.list READONLY FOR REPLICATION AS SELECT 1", "7|")]
    public async Task DefaultsAreRead(string definition, string expected)
    {
        const string number = "int";
        const string input = "IN";
        var parameters = SqlServerParameters.WithDefaults([new("@a", number, input), new("@b", number, input)], $"CREATE PROCEDURE [a@b=1].p {definition}");
        await Assert.That(string.Join('|', parameters.ConvertAll(static parameter => parameter.Default))).IsEqualTo(expected);
    }
}
