# Wide integer expressions

HUGEINT casts produce signed Int128 values. Addition, subtraction, multiplication, integer division (//), remainder, unary minus and abs preserve that width and check overflow. Ordinary division (/) returns a double.

Mixed integral comparisons are exact. Numeric keys hash consistently with existing integer keys. Decimal arithmetic promotes to decimal and throws when the wide operand exceeds that range. Floating arithmetic promotes to double and follows its precision limits. Comparisons with a floating value use its [exact number](NumericKeys.md).

bit_count on HUGEINT returns a short so that all 128 set bits can be represented. Median and continuous quantile interpolation on wide integers use double precision. Decimal range offsets still require keys within the decimal range.

## Casting DOUBLE to DECIMAL

When casting a `DOUBLE` to `DECIMAL(p,s)`, ReactiveDB rounds once to scale `s`, with halfway cases going away from zero. For a scale up to 28 and a rounded coefficient that fits in 96 bits, the input is the [exact SQL number](NumericKeys.md). Wider results use the represented binary value. In both cases the rounded coefficient must fit the declared precision.

Rounding to an intermediate decimal first could lose a tie or create one at the requested scale. The first example is exactly halfway under the SQL number rule. The second is just below halfway.

```sql
SELECT CAST(5e-29 AS DECIMAL(28,28)),
       CAST(4.9999999999999995e-14 AS DECIMAL(38,13));
-- 0.0000000000000000000000000001, 0.0000000000000
```
