# Integer functions

gcd(a,b) and greatest_common_divisor return the nonnegative greatest common divisor. lcm(a,b) and least_common_multiple return the nonnegative least common multiple. Zero operands follow the usual integer identities, including gcd(0,0) = lcm(0,0) = 0.

Results use signed 64-bit integers, or signed 128-bit integers when either mapped operand is Int128. Overflow raises OverflowException. Fractional operands raise FormatException.

factorial(n) returns an Int128. Zero and one return one. Negative inputs and inputs above 33 raise OverflowException. Null operands return null.

Postfix factorial syntax such as 3! is supported. Binomial is not implemented.
