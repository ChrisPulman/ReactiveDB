// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;

namespace Smoke;

/// <summary>Runs the TYPES-16 storage matrix and the STRINGS-17 aliases against the installed package.</summary>
internal static class TypeMatrixChecks
{
    /// <summary>Canonical catalog names, input expressions and independent recovery predicates.</summary>
    private static readonly (string Declaration, string Value, string Predicate)[] Cases =
    [
        ("BOOLEAN", "true", "v IS TRUE"),
        ("TINYINT", "-128", "v = -128"),
        ("SMALLINT", "-32768", "v = -32768"),
        ("INTEGER", "-2147483648", "v = -2147483648"),
        ("BIGINT", "'-9223372036854775808'::BIGINT", "v = '-9223372036854775808'::BIGINT"),
        ("HUGEINT", "'170141183460469231731687303715884105727'::HUGEINT", "v = '170141183460469231731687303715884105727'::HUGEINT"),
        ("UTINYINT", "255", "v = 255"),
        ("USMALLINT", "65535", "v = 65535"),
        ("UINTEGER", "4294967295", "v = 4294967295"),
        ("UBIGINT", "'18446744073709551615'::UBIGINT", "v = '18446744073709551615'::UBIGINT"),
        ("REAL", "'-0'::REAL", "1.0 / v = '-Infinity'::DOUBLE"),
        ("DOUBLE", "'NaN'::DOUBLE", "v = 'NaN'::DOUBLE"),
        ("DECIMAL(18,6)", "123456789012.340000", "v = 123456789012.34"),
        ("DECIMAL(38,0)", "'99999999999999999999999999999999999999'::DECIMAL(38,0)", "v::VARCHAR = '99999999999999999999999999999999999999'"),
        ("VARCHAR", "'aé'", "v = 'aé'"),
        ("VARCHAR(1)", "'abc'", "v = 'abc'"),
        ("BLOB", "''::BLOB", "octet_length(v) = 0"),
        ("UUID", "'00000000-0000-0000-0000-000000000001'::UUID", "v::VARCHAR = '00000000-0000-0000-0000-000000000001'"),
        ("DATE", "DATE '2000-02-29'", "v = DATE '2000-02-29'"),
        ("DATE", "DATE '0001-12-31 BC'", "v::VARCHAR = '0001-12-31 BC'"),
        ("TIME", "TIME '12:34:56.123456'", "v = TIME '12:34:56.123456'"),
        ("TIME WITH TIME ZONE", "TIMETZ '24:00:00+01:02:03'", "v::VARCHAR = '24:00:00.000000+01:02:03'"),
        ("TIMESTAMP", "TIMESTAMP '2000-02-29 12:34:56.123456'", "v = TIMESTAMP '2000-02-29 12:34:56.123456'"),
        ("TIMESTAMP_NS", "'1969-12-31 23:59:59.999999999'::TIMESTAMP_NS", "epoch_ns(v) = -1"),
        ("TIMESTAMP WITH TIME ZONE", "TIMESTAMPTZ '2000-02-29 00:00:00+01:00'", "v = TIMESTAMPTZ '2000-02-28 23:00:00+00:00'"),
        ("INTERVAL", "INTERVAL '1 month -2 days 3 microseconds'", "v = INTERVAL '1 month -2 days 3 microseconds'"),
        ("BIGINT[]", "[1,NULL]", "len(v) = 2 AND v[1] = 1 AND v[2] IS NULL"),
        ("BIGINT[]", "[]", "len(v) = 0"),
        ("INTEGER[2]", "[1,NULL]", "len(v) = 2 AND v[1] = 1 AND v[2] IS NULL"),
        ("STRUCT(a BIGINT[])", "struct_pack(a := [1,NULL])", "len(v.a) = 2 AND v.a[1] = 1 AND v.a[2] IS NULL"),
        ("MAP(INTEGER, VARCHAR)", "map([2,1],['x',NULL])", "map_contains_entry(v,2,'x') AND map_contains_entry(v,1,NULL)"),
        ("JSON", "'{\"n\":null}'::JSON", "v::VARCHAR = '{\"n\":null}'"),
        ("TYPE", "'MAP(INTEGER,VARCHAR[])'::TYPE", "v::VARCHAR = 'MAP(INTEGER, VARCHAR[])'"),
        ("UHUGEINT", "'340282366920938463463374607431768211455'::UHUGEINT", "v::VARCHAR = '340282366920938463463374607431768211455'"),
        ("BIGNUM", "'-10000000000000000000000000000000000000000'::BIGNUM", "v::VARCHAR = '-10000000000000000000000000000000000000000'"),
        ("BIT", "'001011001'::BIT", "v::VARCHAR = '001011001'"),
        ("VARCHAR", "''", "v = ''"),
        ("TIMESTAMP_S", "'infinity'::TIMESTAMP_S", "v::VARCHAR = 'infinity'"),
        ("TIMESTAMP_MS", "'10000-01-01 00:00:00.001'::TIMESTAMP_MS", "v::VARCHAR = '10000-01-01 00:00:00.001'"),
        ("TUPLE(INTEGER, VARCHAR)", "ROW(7, NULL)", "v[1] = 7 AND v[2] IS NULL"),
        ("UNION(i INTEGER, s VARCHAR)", "union_value(s := 'text')", "union_tag(v) = 's' AND union_extract(v, 's') = 'text' AND union_extract(v, 'i') IS NULL"),
        ("VARIANT", "CAST(struct_pack(a := [7, NULL]) AS VARIANT)", "variant_array_length(v, '$.a') = 2 AND variant_extract_string(v, '$.a[0]') = '7' AND variant_exists(v, '$.a[1]')"),
        ("GEOMETRY", "'POINT (1 2)'", "v::VARCHAR = 'POINT (1 2)'"),
    ];

    /// <summary>Checks values before closing, after journal replay and after checkpoint recovery.</summary>
    /// <returns>Completion of the package check.</returns>
    internal static async Task VerifyAsync()
    {
        await CheckAliasesAsync("tr-TR").ConfigureAwait(false);
        await CheckAliasesAsync("de-DE").ConfigureAwait(false);
        var directory = Directory.CreateTempSubdirectory("reactivedb-types-");
        var path = Path.Combine(directory.FullName, "matrix.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                for (var index = 0; index < Cases.Length; index++)
                {
                    var (declaration, value, _) = Cases[index];
                    _ = await file.ExecuteSqlAsync($"CREATE TABLE fixture{index} (id INTEGER PRIMARY KEY, v {declaration})", token).ConfigureAwait(false);
                    _ = await file.ExecuteSqlAsync($"INSERT INTO fixture{index} VALUES (1, {value}), (2, NULL)", token).ConfigureAwait(false);
                }

                await CheckAsync(file.Current).ConfigureAwait(false);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await CheckAsync(replayed.Current).ConfigureAwait(false);
                await replayed.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using (var recovered = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await CheckAsync(recovered.Current).ConfigureAwait(false);
            }

            await CheckUnknownCodecAsync(path).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Compares the text aliases with their canonical functions while the process uses another culture.</summary>
    /// <param name="name">Culture for all threads.</param>
    /// <returns>Completion of the alias check.</returns>
    /// <exception cref="InvalidOperationException">An alias or a canonical function changed its result.</exception>
    private static async Task CheckAliasesAsync(string name)
    {
        var (current, threads) = (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture);
        var culture = CultureInfo.GetCultureInfo(name);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        try
        {
            var (compared, differences) = await StringAliasCases.CompareAsync(new Database().Current).ConfigureAwait(false);
            if (compared == 0 || differences.Count != 0)
            {
                throw new InvalidOperationException($"STRINGS-17 {name}: {string.Join(" ", differences)}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
            CultureInfo.DefaultThreadCurrentCulture = threads;
        }
    }

    /// <summary>Checks that a file with an unavailable extension codec opens and fails only when the value is read.</summary>
    /// <param name="path">Disposable format-one checkpoint.</param>
    /// <returns>Completion of the unavailable-codec check.</returns>
    /// <exception cref="InvalidOperationException">The envelope was absent, or the failure was not limited to the value.</exception>
    private static async Task CheckUnknownCodecAsync(string path)
    {
        var token = CancellationToken.None;
        var image = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
        var json = Encoding.UTF8.GetString(image, SHA256.HashSizeInBytes, image.Length - SHA256.HashSizeInBytes);
        var changed = json.Replace("spatial.geometry", "missing.geometry", StringComparison.Ordinal);
        if (changed == json)
        {
            throw new InvalidOperationException("TYPES-16 missing geometry envelope.");
        }

        var payload = Encoding.UTF8.GetBytes(changed);
        byte[] checkpoint = [.. SHA256.HashData(payload), .. payload];
        await File.WriteAllBytesAsync(path, checkpoint, token).ConfigureAwait(false);
        await using var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
        var fixture = Array.FindIndex(Cases, static item => item.Declaration == "GEOMETRY");
        var schema = await file.Current.QuerySql($"SELECT type FROM pragma_table_info('fixture{fixture}') WHERE cid = 1", token).SingleAsync(token).ConfigureAwait(false);
        var row = await file.Current.QuerySql($"SELECT id, v FROM fixture{fixture} WHERE id = 1", token).SingleAsync(token).ConfigureAwait(false);
        string? missing = null;
        try
        {
            _ = row["v"];
        }
        catch (ExtensionCodecUnavailableException error)
        {
            missing = error.CodecName;
        }

        if (schema["type"] is not "GEOMETRY" || row["id"] is not 1 || missing != "missing.geometry")
        {
            throw new InvalidOperationException("TYPES-16 did not defer an unknown extension codec to the value read.");
        }
    }

    /// <summary>Checks declarations, populated rows and contextual nulls without loading spatial functions.</summary>
    /// <param name="snapshot">Current or recovered tables.</param>
    /// <returns>Completion of all queries.</returns>
    /// <exception cref="InvalidOperationException">A catalog or query result changed.</exception>
    private static async Task CheckAsync(DatabaseSnapshot snapshot)
    {
        var token = CancellationToken.None;
        for (var index = 0; index < Cases.Length; index++)
        {
            var (declaration, value, predicate) = Cases[index];
            var schema = await snapshot.QuerySql($"SELECT type FROM pragma_table_info('fixture{index}') WHERE cid = 1", token).SingleAsync(token).ConfigureAwait(false);
            var row = await snapshot.QuerySql($"SELECT v, {predicate} AS ok FROM fixture{index} WHERE id = 1", token).SingleAsync(token).ConfigureAwait(false);
            var missing = await snapshot.QuerySql($"SELECT v FROM fixture{index} WHERE id = 2", token).SingleAsync(token).ConfigureAwait(false);
            if (!string.Equals(schema["type"] as string, declaration, StringComparison.Ordinal)
                || row["v"] is null || row["ok"] is not true || missing["v"] is not null)
            {
                throw new InvalidOperationException($"TYPES-16 expected {declaration} {value}, got {schema["type"]} {row["v"]}.");
            }
        }
    }
}
