# Composite inference

CTAS inference for mapped application columns shares the existing MaximumDepth budget across list and structure levels. Each container consumes one level; scalar and null leaves consume none. Fields must match the schema grammar's word identifiers before they enter generated SQL. Field lookup remains case insensitive and retains declaration order.
