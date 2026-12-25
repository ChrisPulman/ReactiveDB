// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Tasks that write.</summary>
internal static class ChangeCases
{
    /// <summary>Tables with empty values, duplicates, old rows, a table without a key and one with a key of two columns.</summary>
    internal const string Script = """
        CREATE TABLE members (id INTEGER PRIMARY KEY, name VARCHAR(40), city VARCHAR(40), age INTEGER, joined MOMENT);
        INSERT INTO members VALUES (1, 'Ann', 'Oslo', 30, '2001-05-01 10:00:00'), (2, 'Bo', NULL, 20, '2002-05-01 10:00:00'), (3, 'Cy', '', NULL, '2099-01-01 10:00:00'),
            (4, 'Ann', 'Oslo', 40, '2099-01-02 10:00:00'), (5, ' Di ', 'Bergen', 10, NULL);
        CREATE TABLE loose (name VARCHAR(40), amount INTEGER);
        INSERT INTO loose VALUES ('a', 1), ('a', 1), ('b', 2);
        CREATE TABLE pairs (a INTEGER NOT NULL, b INTEGER NOT NULL, name VARCHAR(40), PRIMARY KEY (a, b));
        INSERT INTO pairs VALUES (1, 1, 'x'), (1, 2, 'y'), (2, 1, 'x'), (2, 2, 'x');
        """;

    /// <summary>Sources that can change single rows of a table without a key.</summary>
    private const SqlFlavor WithoutKeys = SqlFlavor.Sqlite | SqlFlavor.PostgreSql | SqlFlavor.SqlServer;

    /// <summary>Reads the cities.</summary>
    private const string Cities = "SELECT id, city FROM members ORDER BY id";

    /// <summary>Reads the ages.</summary>
    private const string Ages = "SELECT id, age FROM members ORDER BY id";

    /// <summary>Reads the keys.</summary>
    private const string Keys = "SELECT id FROM members ORDER BY id";

    /// <summary>Reads the keys of the table whose key has two columns.</summary>
    private const string Pairs = "SELECT a, b FROM pairs ORDER BY a, b";

    /// <summary>Reads the rows of the table and of its archive.</summary>
    private const string Both = "SELECT 'new', id FROM members UNION ALL SELECT 'old', id FROM members_archive ORDER BY 1, 2";

    /// <summary>Gets the cases.</summary>
    internal static IReadOnlyList<ChangeCase> All { get; } =
    [
        new("fill-empty: table=members; column=city", Cities, "2: 1|Oslo;2|Oslo;3|Oslo;4|Oslo;5|Bergen"),
        new("fill-empty: table=members; column=city; how=a value that I enter; entered=L'Aquila; blank=no", Cities, "1: 1|Oslo;2|L'Aquila;3|;4|Oslo;5|Bergen"),
        new("fill-empty: table=members; column=age; how=the average", Ages, "1: 1|30;2|20;3|25;4|40;5|10"),
        new("fill-empty: table=members; column=joined; how=a value that I enter; entered=2024-01-31", "SELECT id, joined FROM members WHERE id = 5", "1: 5|2024-01-31"),
        new("find-replace: table=members; column=city; searched=o; entered=0", Cities, "2: 1|Osl0;2|NULL;3|;4|Osl0;5|Bergen"),
        new("find-replace: table=members; column=city; searched=Osl; entered=", Cities, "2: 1|o;2|NULL;3|;4|o;5|Bergen"),
        new("find-replace: table=members; column=city; searched=Oslo; entered=Paris; whole=yes", Cities, "2: 1|Paris;2|NULL;3|;4|Paris;5|Bergen"),
        new("find-replace: table=members; column=city; searched=OSLO; entered=Paris; whole=yes", Cities, "0: 1|Oslo;2|NULL;3|;4|Oslo;5|Bergen"),
        new("find-replace: table=members; column=city; searched=OSLO; entered=Paris", Cities, "0: 1|Oslo;2|NULL;3|;4|Oslo;5|Bergen"),
        new("change-values: table=members; column=age; how=multiply by; entered=2; where=city; than=Oslo", Ages, "2: 1|60;2|20;3|NULL;4|80;5|10"),
        new("change-values: table=members; column=age; how=add; entered=-5; where=city; comparison=is empty", Ages, "1: 1|30;2|15;3|NULL;4|40;5|10"),
        new("change-values: table=members; column=city; entered=Oslo", Cities, "3: 1|Oslo;2|Oslo;3|Oslo;4|Oslo;5|Oslo"),
        new("change-values: table=members; column=city; entered=oslo", Cities, "5: 1|oslo;2|oslo;3|oslo;4|oslo;5|oslo"),
        new("change-values: table=members; column=city; how=remove the value; where=joined; comparison=is before; than=2002-01-01", Cities, "1: 1|NULL;2|NULL;3|;4|Oslo;5|Bergen"),
        new("change-values: table=members; column=name; how=capital letters", "SELECT id FROM members WHERE name IN ('ANN', 'BO', 'CY', ' DI ') ORDER BY id", "5: 1;2;3;4;5"),
        new("change-values: table=members; column=name; how=remove spaces at both ends", "SELECT id, length(name) FROM members ORDER BY id", "1: 1|3;2|2;3|2;4|3;5|2"),
        new("remove-duplicates: table=members; same=name, city", Keys, "1: 1;2;3;5"),
        new("remove-duplicates: table=members; same=name, city; order=joined; keep=largest or latest value", Keys, "1: 2;3;4;5"),
        new("remove-duplicates: table=loose; same=name, amount", "SELECT name, amount FROM loose ORDER BY name", "1: a|1;b|2") { Flavors = WithoutKeys },
        new("remove-duplicates: table=members", Keys, "0: 1;2;3;4;5"),
        new("remove-duplicates: table=loose", "SELECT name, amount FROM loose ORDER BY name", "1: a|1;b|2") { Flavors = WithoutKeys },
        new("remove-duplicates: table=pairs; same=name", Pairs, "2: 1|1;1|2"),
        new("remove-duplicates: table=pairs; same=name; keep=largest or latest value", Pairs, "2: 1|2;2|1"),
        new("remove-old: table=members; order=joined", Keys, "2: 3;4;5"),
        new("remove-old: table=members; order=joined; age=30; unit=days; archive=yes", Both, "2: new|3;new|4;new|5;old|1;old|2"),
        new("add-key: table=loose", "SELECT count(DISTINCT id), min(id), max(id) FROM loose", "0: 3|1|3") { IsUndone = false },
    ];
}
