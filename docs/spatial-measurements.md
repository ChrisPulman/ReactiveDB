# Planar spatial measurements

After [loading spatial](spatial-load-bindings.md), pass a single geometry to each measurement function. SQL NULL returns NULL. Other input types and incorrect argument counts raise a format error.

| Function | Measurement |
| --- | --- |
| `ST_Area` | Sum of polygon areas after subtracting holes, in square coordinate units |
| `ST_Perimeter` | Length of polygon boundaries, including hole boundaries |
| `ST_Length` | Length of linear components |

Empty or noncontributing components measure zero. All three calculations use Cartesian XY coordinates. For point distances in metres from longitude and latitude, use [spheroid measurements](sql-spheroid.md).
