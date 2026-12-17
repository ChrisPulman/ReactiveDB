# Scalar greatest and least

GREATEST and LEAST accept one or more expressions. They ignore null operands and return null when every operand is null. Operands are evaluated once in order.

Mixed numeric values widen to a common representation. Dates and timestamps can be compared after dates are promoted to midnight. Strings use the ordinary SQL text order. Other values use existing SQL comparison rules and incompatible values raise an error. Use an explicit cast when a common type is required.
