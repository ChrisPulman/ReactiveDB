# Reduction result schemas

`CREATE TABLE ... AS SELECT` (CTAS) uses a known input declaration to determine the declared type of supported grouped and windowed reductions. The declaration is available even when the query returns no rows or only null results. Use `DESCRIBE` on the created table to inspect its persisted columns. CTAS copies query results, not source constraints.

For `SUM` with a known numeric input, the result declaration is determined as follows.

| Input declaration | CTAS declaration |
| --- | --- |
| `BOOLEAN`, signed integers through `HUGEINT`, and unsigned integers through `UBIGINT` | `HUGEINT` |
| `UHUGEINT` or `BIGNUM` | `BIGNUM` |
| `DECIMAL(p,s)` | `DECIMAL(38,s)` |
| `FLOAT` or `DOUBLE` | `DOUBLE` |

`AVG` of a known numeric input declares `DOUBLE`. `COUNT` declares `BIGINT`. Supported variance, standard deviation, covariance, correlation and regression-valued reductions declare `DOUBLE`, while `REGR_COUNT` declares `UINTEGER` for paired regression counts.

```sql
CREATE TABLE measurements (device INTEGER, amount DECIMAL(9,2), pulses BIGINT);
CREATE TABLE device_totals AS
SELECT device, SUM(amount) AS total, SUM(pulses) AS pulse_total,
       AVG(amount) AS average_amount, COUNT(*) AS samples
FROM measurements GROUP BY device;
DESCRIBE device_totals;
```

In this example `total` is `DECIMAL(38,2)`, `pulse_total` is `HUGEINT`, `average_amount` is `DOUBLE`, and `samples` is `BIGINT`, even if `measurements` is empty.

## Values and windows

When the argument declaration is known, value-preserving aggregates such as `MIN`, `MAX`, `FIRST`, `LAST`, `ANY_VALUE` and `MODE` retain it. `LIST` and `ARRAY_AGG` retain it as the element type of an array declaration. These rules also apply when those aggregates use `OVER`.

Ranking functions `ROW_NUMBER`, `RANK`, `DENSE_RANK` and `NTILE` declare `BIGINT`. `PERCENT_RANK` and `CUME_DIST` declare `DOUBLE`. Navigation functions such as `FIRST_VALUE`, `LAST_VALUE` and `NTH_VALUE` retain a known argument declaration. `LAG` and `LEAD` retain it when there is no default. With a default, both sources share one declaration, as described in [mixed navigation defaults](#mixed-navigation-defaults).

```sql
CREATE TABLE windowed_measurements AS
SELECT device, amount,
       SUM(amount) OVER (PARTITION BY device ORDER BY pulses) AS running_total,
       ROW_NUMBER() OVER (PARTITION BY device ORDER BY pulses) AS sequence_number,
       LAG(amount) OVER (PARTITION BY device ORDER BY pulses) AS previous_amount,
       LIST(pulses) OVER (PARTITION BY device ORDER BY pulses) AS pulse_history
FROM measurements;
DESCRIBE windowed_measurements;
```

The declared types of `running_total`, `sequence_number`, `previous_amount` and `pulse_history` are `DECIMAL(38,2)`, `BIGINT`, `DECIMAL(9,2)` and `BIGINT[]` respectively. The window frame and null handling still determine the values in each row.

## Mixed navigation defaults

`LAG(value, distance, default)` and `LEAD` choose the result type when the query is bound. The type is the same for empty, all-null and populated inputs. The same rule applies with `IGNORE NULLS` and with an argument `ORDER BY`.

| Value and default | Declared type |
| --- | --- |
| Same type, or either is an untyped `NULL` | The known type |
| Integers of different widths | The wider integer |
| Integer or decimal with a decimal | A decimal that holds every whole digit and the larger scale |
| Any number with `FLOAT` or `DOUBLE` | The floating type |
| `BOOLEAN` with a number | The number type |
| `DATE` with `TIMESTAMP` | `TIMESTAMP` |
| Lists, maps, structs and unions of the types above | The same shape with widened elements. Struct fields are combined, and fixed arrays of different lengths become a list. |
| A text literal that converts to the value type | The value type |
| Any other combination, or an operand without a known type | `VARIANT` |

The engine converts both sources to a shared type. With `VARIANT`, a direct query returns each source value unchanged. `HUGEINT`, `UHUGEINT` and `BIGNUM` use `VARIANT` with a decimal default because `DECIMAL(38,s)` cannot hold every value.

```sql
CREATE TABLE defaults AS
SELECT LAG(pulses, 1, 0) OVER (ORDER BY device) AS previous_pulses,
       LAG(device, 1, 0.5) OVER (ORDER BY device) AS previous_device,
       LAG(device, 1, 'none') OVER (ORDER BY device) AS previous_or_text
FROM measurements;
DESCRIBE defaults;
```

The columns are `BIGINT`, `DECIMAL(28,1)` and `VARIANT`. Cast the value to `VARCHAR` to get a text column instead of `VARIANT`.

The sum, difference and product of integers up to 64 bits have a known type here. Cast other arithmetic operands to keep a specific type.

## Declarations and expression values

The CTAS declaration describes the destination column. It is separate from the CLR carrier used while evaluating a SQL expression. For example, an ordinary numeric `SUM` or `AVG` expression can produce a `decimal` value during evaluation, while its CTAS column is declared as shown above. Creating the table applies its declared type to the stored result. Storing a `DOUBLE` can round large integers or decimal fractions. Use an explicit decimal cast around the aggregate when the destination needs a particular decimal scale.

These rules require a known supported input declaration. An expression whose declaration cannot be resolved continues to use the normal observed-value inference rules. An empty or all-null expression with no known declaration falls back to `INTEGER`; an observed empty list without a known element type falls back to `INTEGER[]`. An explicit cast can supply a declaration when appropriate. See [SQL queries](Queries.md) and [window expressions](WindowExpressions.md) for query and frame behavior.

## Additional statistical projections

With a known numeric argument, product, compensated totals (`fsum`,
`sumkahan`, `kahan_sum`), compensated mean (`favg`), geometric mean,
skewness and kurtosis declare `DOUBLE`. Entropy declares `DOUBLE` and
approximate distinct count declares `BIGINT`, including for text input.
These rules also apply to the corresponding window functions and typed
list reductions when creating a table without any input rows. The declaration
does not change the aggregate's definition of an empty result.

## Pivoted reductions

A fixed or discovered PIVOT repeats each bound measure declaration for every
category in output order. For example, this creates a table with a BIGINT
group key, a HUGEINT sum and a BIGINT count for each category, even when the
input is empty.

```sql
CREATE TABLE sensor_readings (site BIGINT, kind VARCHAR, n INTEGER);
CREATE TABLE sensor_totals AS
PIVOT sensor_readings ON kind IN ('pulse', 'alarm')
USING SUM(n) AS total, COUNT(*) AS samples GROUP BY site;
DESCRIBE sensor_totals;
```

Changing from inferred storage to a known integer SUM declaration can change
the CLR type returned by a subsequent query over the created table to Int128.
Unknown measure types still use value inference when materialized.

PIVOT compares group keys and categories using the text collation bound to
each expression. An explicit category list cannot contain two values equal
under that policy. UNPIVOT keeps comparison policies on carried fields and
resolves one common policy per output value position. Incompatible explicit
policies fail during binding, including for empty inputs.
