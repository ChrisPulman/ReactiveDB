# Type and function conformance inventory

This inventory tracks executable evidence for the types, conversions, scalar functions and aggregates in [Technical Specification](../TechnicalSpecification.md), chapters 10–15 and 23 ([#332](https://github.com/ChrisPulman/ReactiveDB/issues/332)). It complements the SQL grammar inventory: statement syntax, external resource lifecycles, and authorization policy are not tested by this fixture.

Each row names a case in `TypeFunctionConformanceTests`. The case ID is part of the TUnit test argument list and failure output. Run `dotnet run --file scripts\VerifyTypeFunctionInventory.cs` from the repository root to verify the two-way mapping; the TUnit run verifies the SQL results.

| Inventory ID | Specification | Executable scope |
| --- | --- | --- |
| R15-VARIANT | 10 | Typed extraction, nested null presence and missing members in mixed payloads; normalization and comparator keys, including SQL null propagation. |
| R15-VARIANT-AGGREGATES | 10, 15.4 | Array and object aggregation, including SQL null results for empty input. |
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
| R15-BITWISE | 10.2, 11.4, 15.4 | Packed XOR and shifts, list AND, grouped OR with NULL inputs, empty aggregate results and logical widths. |
| R15-SEM | 15.5 | Sample standard error in grouped, windowed, range and list reductions; null when fewer than two observations contribute. |
| R15-SUM | 15.4 | `sum_no_overflow` uses the ordinary checked/widening sum policy, including filters, distinct and window frames. |
| R15-LIST | 14.3, 23.2 | List and array aliases, and child-type retention when popping the only element or a typed null. |
| R15-TEMPORAL-FORMAT | 10.5, 13.7, TIME-14/16 | `strftime` and `strptime` across BC years, years past 9999, infinities and nanoseconds; nanosecond layouts declare `TIMESTAMP_NS` and survive recovery. |
| R15-TEMPORAL-DIFF | 13.5, TIME-14 | `date_diff`, `date_sub` and `age` on extended dates and timestamps, including the nanosecond unit; infinite operands give NULL differences and an `age` error. |
| R15-TEMPORAL-BUCKET | 13.6 | `time_bucket` on BC and post-9999 values, infinities and nanosecond timestamps, with month and fixed-width buckets. [Named zones](TimeBucketZones.md) use an IANA local calendar grid. |
| R15-TEMPORAL-SERIES | 13.9, TIME-12/13 | Timestamp `generate_series` and `range` across the 9999/10000 boundary, BC dates and nanosecond steps, as tables and lists. |
| R15-ZONE | 10.5, 13.8, TIME-11 | Named zones and links from the embedded IANA `2025b` database: full history, northern and southern daylight rules, half-hour changes, a skipped date, folds, gaps, extended years and recovered results. |
| R15-UTILITY | 11.7, 23.4 | `icu_sort_key`, `stats`, `sleep_ms` and `get_block_size` contracts. |
| R15-RECOVERY-NUMERIC | 10.2, 10.7, TYPES-16 | SQL nulls and representative values for integer widths through signed 128-bit and unsigned 64-bit, exact 38-digit decimal, floating-point, and Boolean. |
| R15-RECOVERY-SCALAR | 10.2.2, 10.7, TYPES-12/16 | UTF-8 text, non-enforcing text length annotations, empty binary, and canonical UUID. |
| R15-RECOVERY-TEMPORAL | 10.5, 10.7, 13.2, TIME-16 | Dates including BC, local and offset clocks, naive and aware timestamps including nanoseconds, and signed interval components. |
| R15-RECOVERY-NESTED | 10.3, 10.7, 14.2, TYPES-07/16 | Lists, fixed arrays, structs, ordered maps, JSON and logical type descriptors; null and empty are distinct. |

Recovery cases verify the catalog declaration and SQL values after journal replay, then again after checkpoint publication and reopen. The inventory describes evidence, not full coverage of every specification overload and carrier.

[Join collation policies](JoinCollations.md) cover direct equality, `USING`
and `NATURAL` hash join keys, and ASOF ordered and partition keys. The separate
`SqlCollatedCompositeTests`, `SqlAsOfCollatedPartitionTests` and
`SqlAsOfTextOrderTests` exercise these policies. R15 remains open for the
remaining release evidence below.

[Set comparisons](set-collation.md) retain aligned policies in positional and by-name projections. `SetCollationTests` and `SqlJoinRelationCollationTests` cover set operations, chained derived joins, lateral predicates and dynamic-row views. `RecursivePolicyViewTests` exercises a renamed view over a set through checkpoint and reopen.

[Recursive CTEs](RecursiveCollations.md) resolve matching anchor and step policies before scanning rows. The `RecursivePolicy` tests cover ordinary, keyed and mutual recursion, including lookups through accumulated history, mixed column policies, joins and outer set operations.

Byte-size formatting selects the largest available unit that does not exceed the magnitude and truncates to one decimal place toward zero. It reports counts below the first unit in bytes. Binary formatting keeps the existing IEC suffixes; decimal formatting uses powers of 1000 (`kB` through `EB`).

Extended temporal functions work on exact epoch nanoseconds, so they cover the whole stored DATE and TIMESTAMP range rather than the CLR calendar.

- `strftime` renders proleptic Gregorian fields. `%Y` and `%G` print astronomical years with at least four digits, so 44 BC is `-0043`. Infinite values render as `infinity` or `-infinity`. Aware timestamps render in UTC.
- `strptime` first tries the invariant CLR layout, then a managed parser that accepts signed years of up to six digits. An unzoned layout with `%n` returns `TIMESTAMP_NS`. Zone-qualified layouts declare `TIMESTAMP WITH TIME ZONE`. With `%n`, numeric offsets (`%z`) and named zones (`%Z`) preserve up to nine fractional digits in a UTC-adjusted `NanosecondTimestamp`. [Nanosecond parsing](NanosecondParsing.md) describes the finite range after offset adjustment. `ParseDateNanosecondZoneTests.Exact` verifies fractional precision and boundaries. `ListPromotion` covers mixed format lists. Layouts without `%n` also support extended years with `%z` or `%Z`, with finite microsecond bounds checked after UTC adjustment; see [extended zone parsing](ExtendedZoneParsing.md).
- Differences with an infinite operand are NULL. `age` rejects infinite operands.
- Series keep the start's unit (`TIMESTAMP_S`, `_MS`, `_NS` or `WITH TIME ZONE`). A step that does not move the value, or an infinite endpoint, is an error. A step past the representable range ends the series.

Named zones come from the full IANA time zone database (release `2025b`), compiled into the library instead of read from the host's ICU or Windows data, so Windows, Linux and macOS give the same results. Every zone and backward-compatible link resolves, case-insensitively, with its whole history from local mean time onward, including `Etc/GMT±N` fixed offsets. After a zone's last listed transition its two recurring daylight saving rules apply, so far-future dates keep changing clocks. Unknown names raise an error that names the release. For local times, a repeated time takes the later occurrence (standard time when daylight saving ends) and a skipped time applies the offset before the transition, as TIME-11 requires. See [time zone conversions](timezone.md) for the data file and how to regenerate it.

[Time-zone version metadata](ZoneMetadata.md) records the embedded release in newly serialized Checkpoint4 and WAL3 payloads and validates it during recovery. `timezone_version()` exposes the running release as VARCHAR. `ZoneMetadataHeaderTests` and `ZoneMetadataSqlTests` cover the header and SQL contract. Supported legacy payloads remain readable without recorded release provenance.

`icu_sort_key(text, collation)` returns a version byte (`1`) followed by the UTF-8 key of a managed collation (`binary`, `nocase`, `noaccent` and their combinations). Keys compare like their collation, but are not portable across key versions. ICU locale names are rejected.

`stats(expression)` returns `STRUCT(type, min, max, has_null, has_no_null)`. Bounds and null flags are known only for literals; for other expressions they are NULL (unknown).

`sleep_ms(ms)` waits between 0 and 60,000 milliseconds and returns NULL. It stops with `OperationCanceledException` when the query's cancellation token fires. Outside a query (for example `CREATE TABLE AS`), the wait cannot be cancelled.

`get_block_size('reactivedb')` returns 4096 for a paged checkpoint, 16384 for a format-3 checkpoint, and NULL for in-memory databases, legacy checkpoints and files without a checkpoint. Other catalog names are rejected. It can be used only in queries.

`getenv` is shell-only: database sessions always get `UnauthorizedAccessException`. ReactiveDB is an embedded library with no shell, so nothing enables it.

## Extended integers

[Extended integer support](ExtendedIntegers.md) includes SQL casts, exact integer operations, mixed numeric ordering, grouped key equivalence and SQL table checkpoint and journal round trips. See `SqlUnsignedWideTests`, `SqlBigNumberTests`, `SqlExtendedIntegerKeyTests`, `SqlExtendedIntegerBoundaryTests` and `SqlExtendedIntegerStorageTests`. The current digit ceiling is fixed.

Extended integer numeric functions preserve `UInt128` or `BigInteger` for `ABS`, `CEIL`/`CEILING`, `FLOOR`, `EVEN`, `ROUND` and `TRUNC`; `SIGN` and the finite predicates also inspect the exact integer. `BIT_COUNT` returns a `short` for `UInt128`, or an `int` counting the absolute magnitude of a `BigInteger`. `GCD` and `LCM` return checked `UInt128` for two `UInt128` operands and `BigInteger` for other extended-integer pairs. `BINOM`, `FACTORIAL` and postfix `!` return `BigInteger` for extended-integer inputs. Extended factorial is limited to 25,205, and `BigInteger` results remain subject to the 100,000-decimal-digit ceiling. Ordinary integer overloads retain their existing limits and result types.

## Bit sequences

### Wide integer bit operations (R15)

[Wide integer bit operations](WideIntegerBits.md) cover unsigned 128-bit and arbitrary precision operators, shifts, grouped, list and window reductions, and packed position ranges. The WideBit tests check mixed signedness, oversized counts, decimal limits, empty result schemas and durable round trips. This closes the extended bit operations case in MATH-17. The broader R15 conformance review remains open.

[Bit sequence functions](bit-sequence-functions.md) document the packed `BIT`/`BITSTRING` type, conversions, typed C# results, durable SQL cell representation, bitwise operators and grouped, list and windowed bitwise reductions. `BITSTRING`, `SET_BIT`, `BITSTRING_AGG`, and `LIST_BITSTRING_AGG` return `BitString` instead of legacy strings. BIT bitwise operations preserve logical length and require equal lengths for binary operations and reductions; NULL values propagate in scalar operations and are ignored by reductions. The existing `TimezoneNamesTests` cover [zone catalog inspection](TimezoneNames.md).

[Tuple and union columns](tuple-union-columns.md) support recursive declarations, conversion, metadata, ordering and structural key comparison. `SqlTaggedRecoveryTests` covers journal and checkpoint replay, including deletion and reinsertion of equal composite keys. `SqlTaggedStorageTests` covers invalid stored shapes and union tags.

## Variant values

[VARIANT](Variant.md) supports immutable typed scalar and nested values,
path inspection, direct extraction, containment and structural comparisons.
The storage codec records the type of each scalar and preserves floating-point
bits and decimal scale. The SQL and storage tests cover missing children,
embedded nulls, rejected payloads and recovery after updates and deletion.

## Nested conversion diagnostics

A strict composite `CAST` identifies the failing target relative to `$`.
Structure fields and known union members use the declared spelling. Lists,
fixed arrays and tuples use one-based positions. Maps use the entry's
one-based insertion position followed by `.key` or `.value`, so messages
can locate a bad key without displaying its contents. A duplicate introduced
by key conversion points to the later key. A length mismatch identifies the
array itself. Tuple arity errors identify the first missing or extra slot.

```sql
SELECT CAST(struct_pack(samples := ['7', 'bad'])
            AS STRUCT(samples INTEGER[])) AS reading;
```

This fails with `Cannot convert nested value at $.samples[2].` Changing
`CAST` to `TRY_CAST` returns SQL null for the entire reading. Null elements
in otherwise valid inputs stay null. Invalid target declarations, including
oversized decimal precision and scale, still fail before reading rows.
A standalone scalar list retains its existing `Cannot convert list element`
message.

Shape failures use the path of the declared target, such as `$.Outer`, and
do not include source field names or values. A missing structure field identifies the declared field.
Duplicate source names identify the containing structure. Supply exactly one matching field. Extra
structure fields report `Cannot convert nested value at $. Unexpected structure fields.`
at the root, or the corresponding nested target path. Remove fields outside
the target declaration before running this cast.

```sql
SELECT CAST(struct_pack(reading := 7, extra := 8) AS STRUCT(reading INTEGER));
```

An unknown union member reports `Cannot convert nested value at $. Unknown union member.`
at the root, or the corresponding nested union path. Use a member declared by
the target union. When the input has the wrong shape for a structure,
union, tuple, map or nested collection, the path identifies that target value. Supply
a value with the target's shape. For a malformed map entry envelope, the path
identifies the entry by its one-based ordinal. Supply a key and value for that
entry. Fixed-array length mismatches still identify the array itself, and tuple
arity errors still identify the first missing or extra slot.

## Collection projections

[Collection result declarations](CollectionDeclarations.md) describe element and shape propagation through ordering, selection, concatenation, map lookup, lambdas and list reductions. `CollectionPipelineTests` checks the combined projection against empty and null rows. `CollectionDeclarationRecoveryTests` checks stored declarations and values after both journal replay and checkpoint recovery. `CollectionNumericReductionTests` covers typed numeric list totals and means, empty inputs, null elements, journal replay and checkpoint recovery. Dynamic operation names still use value inference.

## Empty reduction schemas

For typed inputs, empty CTAS preserves the declared result of SUM: integer
inputs through signed HUGEINT and unsigned UBIGINT produce HUGEINT;
UHUGEINT and BIGNUM produce BIGNUM; DECIMAL(p,s) produces DECIMAL(38,s);
and floating-point inputs produce DOUBLE. AVG produces DOUBLE for supported
numeric inputs. Direct window reductions retain these declarations as well.
[Reduction schemas](ReductionSchemas.md) describes the supported cases and
limits. `NumericReductionTypeTests`, `WindowReductionTypeTests` and
`ReductionRecoveryTests` provide the corresponding CTAS and recovery evidence;
`WindowNavigationTypeTests` and `WindowRankingTypeTests` cover navigation and
ranking declarations. Expressions without a bound declaration, incompatible
navigation defaults and dynamic JSON schemas can still use value inference.

[JSON result schemas](JsonResultSchemas.md) covers grouped and window JSON
documents, inspection and extraction types, and nested literal transformations.
`JsonDeclarationRecoveryTests` and `JsonTransformRecoveryTests` check
checkpoint recovery. `JsonTransformDynamicSchemaTests` checks per-row targets.

[Session digit limits](BigNumberLimits.md) apply to new BIGNUM conversions and checked results. Per-value bounds do not cap aggregate working memory.

## Extended scalar and persistence evidence

[Extended numeric math](ExtendedNumericMath.md) describes the precision rules for sections 11.2 and 11.3. The Numeric tests cover roots, logarithms, powers, trigonometry, hyperbolic functions, gamma, unit conversion, rounding and floor division. ``NumericRatioTests`` checks IEEE rounding boundaries with exact bit comparisons. ``NumericEmptySchemaTests`` and ``NumericUnaryDeclarationTests`` check the declared types without relying on non-null samples. ``NumericPersistenceTests`` and ``NumericNestedRecoveryTests`` cover computed and nested extended integers across journal and checkpoint recovery.

[Numeric vector metrics](VectorMetrics.md) describe DOUBLE conversion, scaled distance and cosine, compensated dot products and scaled cross products. The `VectorMetric` tests cover aliases, extreme magnitudes, cancellation, declared schemas and recovery. This evidence does not close the remaining numeric review below.

[Bracket slices](BracketSlices.md) cover inclusive list, array and Unicode-scalar text indexing and slicing, including omitted bounds, signed steps and cast expressions. `BracketSliceListTests`, `BracketSliceDynamicTests`, `BracketSliceTextTests`, `BracketSliceCastTests` and `BracketSliceRecoveryTests` provide related executable cases. These are separate from the R15-LIST inventory case above.

## Remaining release evidence

- Complete the review of numeric overloads beyond the scalar cases above and verify persistence of extension-defined values.
