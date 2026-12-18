# Collection schema shapes

The internal collection resolver preserves full preorder schema indices. LIST supports canonical wrappers, repeated primitive elements, and legacy array and parent_tuple groups. MAP requires a repeated entry group with a required key and an optional value field. Invalid shapes report the schema path. Ordinary unannotated structs return no collection shape.
