# Binary digit conversions

`bin(value)` and `to_binary(value)` return binary digit strings. Text uses UTF-8 bytes and binary values use their raw bytes, with eight digits per byte. Integers omit leading zeroes; negative integers use a 64-bit two’s complement representation, or 128 bits for HUGEINT. Empty text and blobs produce empty strings. NULL propagates. Both functions require one operand.
