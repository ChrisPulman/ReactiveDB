# Wide integer expressions

HUGEINT casts produce signed Int128 values. Addition, subtraction, multiplication, integer division (//), remainder, unary minus and abs preserve that width and check overflow. Ordinary division (/) returns a double.

Mixed integral comparisons are exact. Numeric keys hash consistently with existing integer keys. Decimal arithmetic promotes to decimal and throws when the wide operand exceeds that range. Floating arithmetic and comparisons promote to double and follow its precision limits.

bit_count on HUGEINT returns a short so that all 128 set bits can be represented. Median and continuous quantile interpolation on wide integers use double precision. Decimal range offsets still require keys within the decimal range.
