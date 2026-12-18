# Set name binding

`UNION [ALL] BY NAME` aligns columns without regard to position. Output labels start with the left operand and append unmatched right labels. Missing cells are null; the matching declaration remains available for typed results, including empty inputs. Each operand must have unique labels under case-insensitive comparison.

Parenthesized operands apply their own `ORDER BY` and `LIMIT` before combination. Trailing clauses outside parentheses apply to the complete combined result. Parenthesize an ordered or paged operand before another set operator.
