Quest-like estimate: vFOV 96, aspect 0.95, LOD bias 1, shadow distance 40 m (Mobile quality level).
| Route sample | Visible triangles | Renderers (draw calls*) | Shadow-caster triangles |
|---|---|---|---|
| 1 | 369,962 | 351 | 47,701 |
| 2 | 317,232 | 215 | 72,856 |
| 3 | 337,185 | 150 | 69,047 |
| 4 | 375,234 | 272 | 105,873 |
| 5 | 372,620 | 267 | 77,363 |
| 6 | 374,003 | 355 | 110,409 |
| 7 | 445,623 | 463 | 89,134 |
| 8 | 304,296 | 249 | 58,694 |
| 9 | 329,269 | 194 | 71,943 |
| 10 | 334,472 | 140 | 82,020 |
| 11 | 359,948 | 280 | 121,230 |
| 12 | 369,542 | 293 | 92,634 |
| 13 | 388,072 | 534 | 59,386 |

Average 359,804 / max 445,623 visible triangles; max 534 renderers. *Draw calls before SRP-batcher/multiview savings; per-eye multiview renders geometry once.
Scene mesh data: 1905 meshes, 8,551,106 vertices, ~205 MB GPU vertex+index buffers; ~14 MB also kept CPU-readable in a player build.
Planning guide for Quest 2 at 72 Hz (not a measurement): roughly 0.75-1.0 M triangles and 150-300 draw calls per frame.
