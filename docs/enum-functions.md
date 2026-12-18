# Bound enum functions

Bind a SqlEnumValue through a typed source column selector. enum_code(v) returns its zero-based declaration index or null for a typed null. enum_first(v), enum_last(v), and enum_range(v) inspect the domain, including when v is a typed null.

enum_range_boundary(lower,upper) returns inclusive labels in declaration order. A null bound opens that end; at least one bound must carry an enum domain. Reversed bounds produce an empty list. Different domains and non-enum operands produce FormatException. These expressions do not declare SQL types.
