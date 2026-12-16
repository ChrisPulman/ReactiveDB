# SQL text predicates

STARTS_WITH(text, prefix), ENDS_WITH(text, suffix) and CONTAINS(text, part) use ordinal case-sensitive matching, including Unicode text. Each requires exactly two arguments. Either NULL operand returns NULL; an empty search string matches every non-null string. Values use the existing invariant SQL text conversion.
