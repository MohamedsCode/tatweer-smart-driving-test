# Third-party asset manifest

All assets below are CC0 1.0 (public domain dedication): commercial use is allowed and no attribution is required. Attribution is recorded here anyway for provenance. They are embedded in the shipped Quest build; nothing is downloaded at runtime.

| Asset | Source | Author | License | Acquired | Modifications |
|---|---|---|---|---|---|
| clean_asphalt (diffuse, normal GL, 1K JPG) | https://polyhaven.com/a/clean_asphalt | Poly Haven contributors (see page) | CC0 1.0 | 2026-11-19 | Tinted via material base colour |
| rectangular_paving (diffuse, normal GL, 1K) | https://polyhaven.com/a/rectangular_paving | Poly Haven contributors | CC0 1.0 | 2026-11-19 | Tinted via material base colour |
| coast_sand_01 (diffuse, normal GL, 1K) | https://polyhaven.com/a/coast_sand_01 | Poly Haven contributors | CC0 1.0 | 2026-11-19 | Tinted to a desert sand colour |
| leafy_grass (diffuse, normal GL, 1K) | https://polyhaven.com/a/leafy_grass | Poly Haven contributors | CC0 1.0 | 2026-11-19 | Tinted to irrigated-lawn green |
| brushed_concrete (diffuse, normal GL, 1K) | https://polyhaven.com/a/brushed_concrete | Poly Haven contributors | CC0 1.0 | 2026-11-19 | Tinted to ivory kerb concrete |
| Grass005 (colour, normal GL, 1K JPG) as `manicured_lawn_*` | https://ambientcg.com/a/Grass005 | ambientCG (Lennart Demes) | CC0 1.0 | 2026-11-20 | Tinted to irrigated-lawn green; also tiled in the foliage atlas |
| Foliage atlas `WB_FoliageAtlas.png` (2048 px, composed) | see the rows below | - | CC0 1.0 | 2026-11-20 | Cropped, resized and packed into one atlas by `Tools/Art/compose_foliage_atlas.py`; frond desaturated; flower converted to neutral grey (tinted per plant) |
| Palm05 frond, DriPalm02 dead frond | 3TD Tropical Environment Pack v2.0, https://opengameart.org/content/3td-tropical-environment-pack-v20 | Ron Kapaun (3TD) | CC0 1.0 (per the OpenGameArt page) | 2026-11-20 | Atlas regions "frond", "deadFrond" |
| AcaciaBranch_03, AfricaBranch_01 | 3TD Africa Savanna Pack v1.0, https://opengameart.org/content/3td-africa-savanna-pack-v10 | Ron Kapaun (3TD) | CC0 1.0 (per the OpenGameArt page) | 2026-11-20 | Atlas regions "ghaf", "neem" |
| Palm trunk (diamond leaf bases) | Free palm treeZ v3, https://opengameart.org/content/free-palm-treez-v3 | Nobiax / Yughues | CC0 1.0 | 2026-11-20 | Left half of the palm atlas, region "trunk" |
| Hedge leaves; bush 03 / 04 / 05 leaves and flower | Free Hedges / Bushes, https://opengameart.org/content/free-hedges , https://opengameart.org/content/bushes | Nobiax / Yughues | CC0 1.0 | 2026-11-20 | Regions "hedge", "shrub", "bougainvilleaLeaf", "flower", "oleander" |
| Foliage001 grass blades | https://ambientcg.com/a/Foliage001 | ambientCG | CC0 1.0 | 2026-11-20 | Colour + opacity, region "grass" |
| white_stucco (diffuse, normal GL, 1K) | https://polyhaven.com/a/white_stucco | Poly Haven contributors | CC0 1.0 | 2026-11-19 | Packed to 512 px detail map (R = albedo variation, GB = normal XY) as `white_stucco_detail.png` |

All other art in the project is authored procedurally by the project's editor tools (`Assets/Driving/Editor`), except:
- the Nissan Patrol Y61 model, recorded separately;
- the Meta Quest 2 controller models, under the Oculus SDK License (Meta-platform apps only);
- the TATWEER logo, supplied by the client.
