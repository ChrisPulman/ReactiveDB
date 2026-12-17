# TO_BASE

`TO_BASE(number, radix[, minimum_length])` converts a nonnegative integer to
uppercase digits in a base from 2 through 36. The optional minimum length is
between 0 and 64 and pads the result on the left with zeros. It never truncates
digits. A null argument produces null; invalid arguments produce an error.

For example, `SELECT TO_BASE(42, 16, 5)` returns `0002A`.
