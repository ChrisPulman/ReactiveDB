# Bitwise operations

SQL bitwise operations work on integer values. `&` computes bitwise AND, `|` computes bitwise OR, `~` complements the bits, and `xor(a, b)` computes bitwise exclusive OR. `<<` and `>>` shift the left operand by the number of bits in the right operand.

```sql
SELECT 6 & 3 AS bit_and,
       6 | 3 AS bit_or,
       ~6 AS bit_not,
       xor(6, 3) AS bit_xor,
       6 << 1 AS shifted_left,
       6 >> 1 AS shifted_right;
```

The results are `2`, `7`, `-7`, `5`, `12`, and `3`, respectively. Null operands propagate null.

Addition and multiplication bind more tightly than complement. For example, `~1 + 2` means `~(1 + 2)` and returns -4. Use `(~1) + 2` to get 0. Shifts, bitwise AND and bitwise OR have the same precedence and associate left to right.

Left shift rejects negative values and negative counts, and raises an error if a nonzero value is shifted out of range or the result overflows. Zero shifted left by any nonnegative count remains zero. Right shift preserves the sign for counts within the integer width. A negative count or a count at least the integer width returns zero.
