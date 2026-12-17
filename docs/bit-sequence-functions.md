# Bit sequence functions

R15 adds binary text scalar functions. BITSTRING(value, length) pads on the left with zeroes; a length shorter than the input is rejected. BIT_POSITION(needle, value) returns a one-based first position, or zero when absent. GET_BIT(value, index) and SET_BIT(value, index, new_value) use zero-based indices from the left. SET_BIT returns a new string and accepts zero or one. Null arguments propagate. Invalid bit text, out-of-range indices, and invalid arity are rejected.
