# Full text query syntax

The internal parser preserves literal text for the index analyzer. Double quotes
select a phrase, including reserved words. Uppercase NOT, AND and OR are boolean
operators, in descending precedence; adjacent expressions imply AND. Parentheses
override precedence. Empty input, empty or unterminated phrases, unbalanced groups
and missing operands throw FormatException. Nesting is limited to 64 expression
levels, including unary operators. Cancellation is checked while scanning and
building nodes. Syntax nodes expose Kind, Text, Left and Right for ranking
integration; parsing does not execute SQL or tokenize documents.

Output syntax trees are also limited to height 64, including flat boolean chains.
