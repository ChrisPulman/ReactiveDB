# Age relative to today

AGE(value) subtracts a date or timestamp from the transaction UTC date at midnight. It returns a symbolic interval containing months, days and microseconds. The same captured date applies to every row and nested expression in the statement.

AGE(value) has the same result as AGE(today(), value). A null argument returns null. The two-argument AGE(first, second) continues to subtract the second operand from the first.
