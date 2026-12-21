// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CTAS types for ordered window values and interpolation.</summary>
public sealed class WindowOrderedTypeTests
{
    /// <summary>Scenario with only null values.</summary>
    private const int NullScenario = 1;

    /// <summary>Scenario with populated and missing values.</summary>
    private const int PopulatedScenario = 2;

    /// <summary>Number of source rows in nonempty scenarios.</summary>
    private const int RowCount = 3;

    /// <summary>Retained output declarations in projection order.</summary>
    private const string ExpectedTypes = "INTEGER, VARCHAR, VARCHAR, VARCHAR, DECIMAL(10,2), INTEGER";

    /// <summary>Preserves value types with argument ordering and null modifiers in each input state.</summary>
    /// <param name="scenario">Empty, all-null or populated input.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(NullScenario)]
    [Arguments(PopulatedScenario)]
    public async Task OrderedValuesAndFillTypes(int scenario)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, label VARCHAR, amount DECIMAL(10,2), value INTEGER)", CancellationToken.None);
        if (scenario == NullScenario)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (1,NULL,NULL,NULL), (2,NULL,NULL,NULL), (3,NULL,NULL,NULL)", CancellationToken.None);
        }
        else if (scenario == PopulatedScenario)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (1,NULL,NULL,10), (2,'middle',2.00,NULL), (3,'last',4.00,30)", CancellationToken.None);
        }

        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE output AS SELECT id, FIRST_VALUE(label ORDER BY id IGNORE NULLS) OVER () AS first_label, "
            + "LAST_VALUE(label ORDER BY id RESPECT NULLS) OVER () AS last_label, "
            + "NTH_VALUE(label, 2 ORDER BY id IGNORE NULLS) OVER () AS second_label, "
            + "FILL(amount ORDER BY id) OVER () AS filled_amount, FILL(value) OVER (ORDER BY id) AS filled_value FROM source",
            CancellationToken.None);
        var types = await db.Current.QuerySql("SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('output')", CancellationToken.None).SingleAsync();
        await Assert.That(types["types"]).IsEqualTo(ExpectedTypes);
        var rows = await db.Current.QuerySql("SELECT * FROM output ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(scenario == 0 ? 0 : RowCount);
        if (scenario == NullScenario)
        {
            foreach (var row in rows)
            {
                await Assert.That(row["first_label"]).IsNull();
                await Assert.That(row["last_label"]).IsNull();
                await Assert.That(row["second_label"]).IsNull();
                await Assert.That(row["filled_amount"]).IsNull();
                await Assert.That(row["filled_value"]).IsNull();
            }
        }
        else if (scenario == PopulatedScenario)
        {
            const decimal firstAmount = 0M;
            const int middleValue = 20;
            await Assert.That(rows[0]["first_label"]).IsEqualTo("middle");
            await Assert.That(rows[0]["last_label"]).IsEqualTo("last");
            await Assert.That(rows[0]["second_label"]).IsEqualTo("last");
            await Assert.That(rows[0]["filled_amount"]).IsEqualTo(firstAmount);
            await Assert.That(rows[1]["filled_value"]).IsEqualTo(middleValue);
        }
    }
}
