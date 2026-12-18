# Structural DISTINCT keys

DISTINCT compares nested list and struct components by value. Null components form one duplicate group; numeric signed zero and NaN values use the shared numeric key domain.

DISTINCT ON with ORDER BY retains the first representative in that ordering, including keys omitted from the projection. Equal ordering values retain the earliest source representative. LIMIT and OFFSET apply after duplicate elimination.
