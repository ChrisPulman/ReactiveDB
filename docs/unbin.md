# Binary text decoding

`UNBIN(value)` and its alias `FROM_BINARY(value)` decode a string of `0` and `1` digits to a blob, the same type that `UNHEX` returns. Digits are grouped from the right in bytes; a partial leading group is padded with zeros. For example, `UNBIN('0110')` produces the byte `06`, and `FROM_BINARY('100000001')` produces bytes `01 01`.

An empty string produces an empty blob. A null input produces null. Other characters, non-string operands, and incorrect argument counts are rejected.
