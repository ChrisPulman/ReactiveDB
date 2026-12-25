// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks the advice for real failures of SQL Server. Its errors cannot be created without a server.</summary>
public sealed class SqlServerErrorTextTests
{
    /// <summary>Failing statements with the start of the message and the marked part. The server names only the line of most mistakes, so a mistake without a name marks all of it.</summary>
    private static readonly (string Sql, string Message, string? Marked)[] Failures =
    [
        ("SELECT * FROM itmes", "There is no table or view named 'itmes'.", "itmes"),
        ("SELECT * FROM [dbo].[my itmes]", "There is no table or view named 'dbo.my itmes'.", "my itmes"),
        ("SELECT nme FROM items", "There is no column named 'nme'.", "nme"),
        ("SELECT * FROM items WHERE ,", "The statement cannot be understood at ','.", ","),
        ("BEGIN;", "The statement cannot be understood at ';'.", null),
        ("SELECT * FROM items WHERE name = $nme", "There is no column or parameter named '$nme'.", "$nme"),
        ("SELECT 1; CREATE VIEW v AS SELECT 1 AS a", "CREATE VIEW must be the first statement of its batch.", null),
        ("SELECT @total", "There is no variable or parameter named @total.", null),
        ("EXEC [dbo].[no such one]", "There is no procedure named 'dbo.no such one'.", "no such one"),
        ("SELECT * FROM items WHERE ORDER BY id", "The word 'ORDER' is not expected here.", "ORDER"),
        ("SELECT squash(name) FROM items", "There is no function named 'squash'.", "squash"),
        ("SELECT id FROM items a, items b", "Several tables have a column named 'id'.", "id"),
        ("SELECT name, COUNT(*) FROM items", "The column 'items.name' must be in GROUP BY", "name"),
        ("SELECT CONVERT(int, name) FROM items", "A text cannot be converted to a number.", null),
        ("SELECT CONVERT(decimal(5, 2), name) FROM items", "A value cannot be converted to the needed type.", null),
        ("INSERT INTO items (name) VALUES ('b')", "The column 'id' needs a value.", string.Empty),
        ("INSERT INTO items (id, name) VALUES (1, 'b')", "Another row already has this value.", null),
        ("INSERT INTO items (id, name) VALUES (2, 'a')", "Another row already has this value.", null),
        ("INSERT INTO items (id, name) VALUES (2, 'much too long')", "The text is longer than the column allows.", null),
        ("INSERT INTO items (id, name, owner) VALUES (2, 'b', 9)", "The change breaks a rule or a link between tables.", null),
        ("CREATE TABLE #first (id int IDENTITY, a int); INSERT INTO #first (id, a) VALUES (1, 1)", "The server numbers the rows of '#first' itself.", null),
        ("CREATE TABLE #second (id int IDENTITY, a int); UPDATE #second SET id = 5", "The server writes the numbers in 'id' itself", null),
        ("CREATE TABLE items (id int)", "'items' already exists.", null),
        ("SELECT 1 / (id - 1) FROM items", "The statement divides by zero.", null),
        ("EXEC ('DELETE FROM items') AS USER = 'few'", "Your user is not allowed to do this with 'items'.", null),
        ("EXEC ('SELECT * FROM items') AS USER = 'few'", "Your user is not allowed to read or change the column 'owner'.", null),
        (
            "SET XACT_ABORT ON; BEGIN TRANSACTION; BEGIN TRY SELECT 1 / 0 AS a; END TRY BEGIN CATCH DELETE FROM items; END CATCH",
            "An earlier failure ended the changes of this transaction.",
            null),
    ];

    /// <summary>A certificate that the server wrote itself is refused with the setting that accepts it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsCertificate()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var error = await Assert.That(async () => await scope.AnotherAsync(scope.Details with { Encryption = ServerEncryption.Verified })).ThrowsException();
        await Assert.That(ErrorText.For(error!)).IsEqualTo(
            "This computer does not trust the certificate of the server. SQL Server writes its own certificate when none is installed. "
            + "If you trust the network, choose \"Encrypted, but the certificate is not checked\" under the other settings.");
    }

    /// <summary>Failures become advice that names and marks the mistake.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsFailures()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(
            "CREATE TABLE items (id int NOT NULL PRIMARY KEY, name varchar(5), owner int REFERENCES items (id)); CREATE UNIQUE INDEX names ON items (name); INSERT INTO items VALUES (1, 'a', NULL); "
            + "CREATE USER few WITHOUT LOGIN; GRANT SELECT ON items TO few; DENY SELECT ON items (owner) TO few",
            CancellationToken.None);
        var problems = new List<string>();
        foreach (var (sql, message, marked) in Failures)
        {
            var error = await Assert.That(async () => await SessionReader.TextAsync(scope.Session, sql)).ThrowsException();
            var details = ErrorText.Describe(error!, sql);
            var found = details.Position < 0 ? string.Empty : sql.Substring(details.Position, details.Length);
            if (!details.Message.StartsWith(message, StringComparison.Ordinal) || found != (marked ?? sql))
            {
                problems.Add($"{sql}: {details.Message} [{found}]");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }
}
