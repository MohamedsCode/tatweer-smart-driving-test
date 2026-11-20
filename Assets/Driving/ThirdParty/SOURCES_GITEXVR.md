# Asset sources

| File | Source | Licence |
|---|---|---|
| `sky_4k.jpg` | Poly Haven, "Kloofendal 48d Partly Cloudy (Pure Sky)", https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky | CC0 (no credit required) |
| `asphalt_01_diff_1k.jpg` | Poly Haven, "Asphalt 01", https://polyhaven.com/a/asphalt_01 | CC0 (no credit required) |

The sky was resized from 8192x4096 to 4096x2048 and shifted sideways so the sun sits
30 degrees to the right of straight ahead (matching `SUN_DIR` in `src/textures.js`).

## 3D models (credit required)

These are licensed CC-BY-4.0: commercial use is allowed, and the author must be credited
wherever the simulator is shown or shared. The full licence text is in each model's folder.

| Folder | Model | Author | Used for |
|---|---|---|---|
| `low-poly_sedan_car/` | "Low-Poly Sedan car", https://sketchfab.com/3d-models/low-poly-sedan-car-aeb2699532b4402e8b75ec8888b800b9 | scailman | Fallback driver's car if the Vento cannot load |
| `generic_lowpoly_sedan/` | "Generic Lowpoly Sedan", https://sketchfab.com/3d-models/generic-lowpoly-sedan-35f6ef7fc08c451eb714c3fc70f6a6e5 | scailman | Traffic, further away |
| `low_poly_small_car/` | "Low Poly Small car", https://sketchfab.com/3d-models/low-poly-small-car-ebe7c5e98a7448b5abb2eaf0cb22b766 | scailman | Traffic, further away |
| `casual_man_character/` | "Casual Man Character", https://sketchfab.com/3d-models/casual-man-character-05d9dd5bdddd4157bd46dc179781ee6e | Bogdan Streletskiy | Pedestrian |
| `game_ready__pbr_volkswagen_vento_vr6/` | "(Game Ready / PBR) Volkswagen Vento VR6", https://sketchfab.com/3d-models/game-ready-pbr-volkswagen-vento-vr6-d14ef521134c4627bb888614718a2dbd | CCamo | The driver's car and its interior |
| `toyota_camry_40/` | "Toyota Camry 40", https://sketchfab.com/3d-models/toyota-camry-40-560c174d073f4a10bb153ded41ada8c9 | mamont nikita | Traffic, close to the driver |
| `low_poly_game_ready_nissan_patrol_car/` | "Low Poly Game Ready Nissan Patrol Car", https://sketchfab.com/3d-models/low-poly-game-ready-nissan-patrol-car-497d495f37f741dbb87caa4507dcba88 | costoWRLD | Traffic, close to the driver |

Changes made at load time (`src/models.js`): the models are rescaled to real lengths, repainted
and merged; the driver's car has its windows removed and its steering wheel separated from the
dashboard so it can turn; the Patrol's floating label and interior are left out and the green
entries in its colour palette are turned grey; the pedestrian's walk plays in place.

The car models depict real vehicles (Volkswagen, Toyota, Nissan). The licence covers the 3D
models, not the manufacturers' trademarks.

## Hand models

| File | Source | Licence |
|---|---|---|
| `hands/left.glb`, `hands/right.glb` | WebXR Input Profiles "generic-hand" (W3C Immersive Web), `@webxr-input-profiles/assets` 1.0.20, https://github.com/immersive-web/webxr-input-profiles | MIT |

Used unchanged except for the skin-coloured material set at load time (`src/hands.js`).

## Optional driver's car (Sketchfab Standard licence)

| Folder | Model | Author | Licence |
|---|---|---|---|
| `volkswagen_jetta_gli_2025/` | "Volkswagen Jetta GLI (2025)" | geyges | Sketchfab Standard: may be used in a project, but the model files may not be redistributed. Keep this folder out of anything published. |

## Brand

| Folder | What | Source |
|---|---|---|
| `brand/` | Tatweer logo (full colour, light, and symbol-only versions) | Tatweer's own logo, supplied by Tatweer; backgrounds made transparent for the simulator. |
