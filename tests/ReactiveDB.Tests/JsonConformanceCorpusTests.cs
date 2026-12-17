// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Replays version one of the independently authored JSON conformance corpus.</summary>
public sealed class JsonConformanceCorpusTests
{
    /// <summary>Machine-readable cases with SQL, CLR types, values and expected errors.</summary>
    private const string Corpus = """
        {"version":1,"cases":[
        {"sql":"SELECT json_extract('[7,9]','/0') AS result","type":"System.String","value":"7"},
        {"sql":"SELECT json_extract_string('[\"oak\"]','/0') AS result","type":"System.String","value":"oak"},
        {"sql":"SELECT json_extract('{}','/absent') AS result","type":null,"value":null},
        {"sql":"SELECT json_value('[{}]','/0') AS result","type":null,"value":null},
        {"sql":"SELECT json_valid('broken') AS result","type":"System.Boolean","value":"False"},
        {"sql":"SELECT json_valid('null') AS result","type":"System.Boolean","value":"True"},
        {"sql":"SELECT json_valid(NULL) AS result","type":null,"value":null},
        {"sql":"SELECT json_type('-9') AS result","type":"System.String","value":"BIGINT"},
        {"sql":"SELECT json_type('false') AS result","type":"System.String","value":"BOOLEAN"},
        {"sql":"SELECT json_type('null') AS result","type":"System.String","value":"NULL"},
        {"sql":"SELECT json_array_length('[4,null,6]') AS result","type":"System.UInt64","value":"3"},
        {"sql":"SELECT json_contains('[1,9]','9') AS result","type":"System.Boolean","value":"True"},
        {"sql":"SELECT json_contains('[1,2]','3') AS result","type":"System.Boolean","value":"False"},
        {"sql":"SELECT json_structure('[true,false]') AS result","type":"System.String","value":"[\"BOOLEAN\"]"},
        {"sql":"SELECT json_structure('[]') AS result","type":"System.String","value":"[\"NULL\"]"},
        {"sql":"SELECT json_group_array(v) AS result FROM (VALUES (4),(NULL),(6)) t(v)","type":"System.String","value":"[4,null,6]"},
        {"sql":"SELECT json_group_object(k,v) AS result FROM (VALUES ('x',4)) t(k,v)","type":"System.String","value":"{\"x\":4}"},
        {"sql":"SELECT json_extract('broken','$') AS result","error":"FormatException"},
        {"sql":"SELECT json_type() AS result","error":"FormatException"},
        {"sql":"SELECT json_group_object(NULL,1) AS result","error":"FormatException"}
        ]}
        """;

    /// <summary>Checks each case's runtime type and invariant value or expected error.</summary>
    /// <returns>Replay completion.</returns>
    [Test]
    public async Task Replay()
    {
        using var document = JsonDocument.Parse(Corpus);
        await Assert.That(document.RootElement.GetProperty("version").GetInt32()).IsEqualTo(1);
        foreach (var item in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            var sql = item.GetProperty("sql").GetString()!;
            if (item.TryGetProperty("error", out var error))
            {
                await Assert.That(error.GetString()).IsEqualTo(nameof(FormatException));
                await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
                continue;
            }

            var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
            var actual = row["result"];
            await Assert.That(actual?.GetType().FullName).IsEqualTo(item.GetProperty("type").GetString());
            await Assert.That(Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(item.GetProperty("value").GetString() ?? string.Empty);
        }
    }
}
