# Type and function conformance inventory

This inventory tracks executable evidence for the types, conversions, scalar functions and aggregates in [Technical Specification](../TechnicalSpecification.md), chapters 10–15 and 23 ([#332](https://github.com/ChrisPulman/ReactiveDB/issues/332)). It complements the SQL grammar inventory: statement syntax, external resource lifecycles, and authorization policy are not tested by this fixture.

Each row names a case in `TypeFunctionConformanceTests`. The case ID is part of the TUnit test argument list and failure output. Run `dotnet run --file scripts\VerifyTypeFunctionInventory.cs` from the repository root to verify the two-way mapping; the TUnit run verifies the SQL results.

| Inventory ID | Specification | Executable scope |
| --- | --- | --- |
| R15-CONVERSION | 10.2, 10.4, TYPES-01/02/10 | Narrowing and midpoint rounding; annotated text has no length restriction. |
| R15-OVERFLOW | 10.4, TYPES-01/04 | Signed and unsigned integer boundaries; carry out of decimal precision. |
| R15-NULLS | 10.4, 10.6, TYPES-08/11 | Three-valued and null-safe comparisons; atomic nested `TRY_CAST` failure. |
| R15-SCHEMA | 10.7, 14.2, 15.3, TYPES-05/15 | Declared decimals and recursive list/struct types with empty or all-null inputs. |
| R15-COLLATION | 10.6, TYPES-14 | Bound policies in grouping sets, sorting, boundary peers, duplicate elimination, window partitions and aggregate-local sorting; first retained text is not rewritten. |
| R15-COLLATION-DISTINCT | 10.6, TYPES-14 | Aggregate-local `DISTINCT` in `count`, `string_agg`, `list`, `array_agg` and windowed aggregates uses the argument's policy; the first retained spelling is kept. |
| R15-COLLATION-DERIVED | 10.6, TYPES-14 | Subquery, CTE and view outputs keep their explicit policy for outer comparisons, grouping, sorting, `DISTINCT`, windows and aggregate-local `DISTINCT`, including a view reopened after checkpoint. As within one query, an outer `COLLATE` on an expression replaces the inherited policy, while an `ORDER BY` key `COLLATE` that differs from it is a conflict. |
| R15-TEMPORAL | 10.5, 13.2, TIME-06, TYPES-13 | Negative epoch fractions and instant equality across offsets. |
| R15-ARITHMETIC | 11.2.1 | `add`, `subtract`, `multiply` share arithmetic operator promotion, overflow and nulls. |
| R15-BYTE-SIZE | 11.7, 12.8 | Binary `pg_size_pretty` alias, decimal `formatReadableDecimalSize`, signed extrema and nulls. |
| R15-SEM | 15.5 | Sample standard error in grouped, windowed, range and list reductions; null when fewer than two observations contribute. |
| R15-SUM | 15.4 | `sum_no_overflow` uses the ordinary checked/widening sum policy, including filters, distinct and window frames. |
| R15-LIST | 14.3, 23.2 | List and array aliases, and child-type retention when popping the only element or a typed null. |
| R15-RECOVERY-NUMERIC | 10.2, 10.7, TYPES-16 | SQL nulls and representative values for integer widths through signed 128-bit and unsigned 64-bit, exact 38-digit decimal, floating-point, and Boolean. |
| R15-RECOVERY-SCALAR | 10.2.2, 10.7, TYPES-12/16 | UTF-8 text, non-enforcing text length annotations, empty binary, and canonical UUID. |
| R15-RECOVERY-TEMPORAL | 10.5, 10.7, 13.2, TIME-16 | Dates including BC, local and offset clocks, naive and aware timestamps including nanoseconds, and signed interval components. |
| R15-RECOVERY-NESTED | 10.3, 10.7, 14.2, TYPES-07/16 | Lists, fixed arrays, structs, ordered maps, JSON and logical type descriptors; null and empty are distinct. |

Recovery cases verify the catalog declaration and SQL values after journal replay, then again after checkpoint publication and reopen. The inventory describes evidence, not full coverage of every specification overload and carrier.

Byte-size formatting selects the largest available unit that does not exceed the magnitude and truncates to one decimal place toward zero. It reports counts below the first unit in bytes. Binary formatting keeps the existing IEC suffixes; decimal formatting uses powers of 1000 (`kB` through `EB`).

## Remaining release evidence

The inventory does not yet cover the full `UHUGEINT` and `BIGNUM` domains, durable `BIT`, `TUPLE`, `UNION`, `VARIANT` and extension values, or recursive conversion diagnostics beyond lists and arrays. Extended temporal ranges still need `strftime`/`strptime`, `date_diff`/`date_sub`/`age`, buckets, series, and pinned named-zone data. The `icu_sort_key`, `stats`, `sleep_ms`, `get_block_size`, and shell-only `getenv` contracts remain open.
