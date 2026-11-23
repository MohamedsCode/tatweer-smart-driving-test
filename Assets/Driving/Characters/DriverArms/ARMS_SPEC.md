# Driver Arms: spec

First-person driver arms (left + right), rigged. The fingers hold a permanent steering-wheel grip, and that grip is the bind/rest pose. There is no animation. All numbers below were measured from the exported asset. The Unity values were read back from the imported `DriverArms.fbx` in the editor (read-only).

## Files
| File | What |
|---|---|
| `Assets/Driving/Characters/DriverArms/DriverArms.fbx` | Armature `DriverArmsRig` + skinned meshes `DriverArm.L`, `DriverArm.R`. No helper wheel, cameras, lights or animation. |
| `Assets/Driving/Characters/DriverArms/Textures/` | Self-authored textures (see Materials). |
| `ArtSource/Blender/DriverArms.blend` | Editable source: scene `DriverArms`, helper wheel `HELPER_RefWheel`. Textures are linked by relative path, not packed. |
| `Tools/Blender/arms_*.py` | Procedural build. The .blend is regenerated from these, so edit the scripts, not the mesh. |

Rebuild in the running Blender (MCP :9876), in this order: `arms_build.py`, `arms_export.py`, then optionally `arms_preview.py`, `arms_posetest.py` and `arms_specdata.py` (which prints every number in this file). Wheel and placement constants are at the top of `arms_core.py`: `R_RIM`, `R_TUBE`, `WHEEL_TILT_DEG`, `SHOULDER_*`, `CLEAR`. The grip is re-solved from them.

## Export / axes
- Units are metres and scale is 1 (`FBX_SCALE_ALL`). Axes are forward -Z, up Y, with Apply Transform on. Bone axes are primary Y, secondary X, with no leaf bones.
- In Blender the driver faces -Y, and the driver's left is +X. In Unity (FBX root at identity) the driver faces +Z, and the driver's left is -X. Mapping: `p_unity = (-x, z, -y)` of a Blender point.
- Unity hierarchy: `DriverArms` (identity) holds `DriverArm.L` (localPos (-0.2,0,0)), `DriverArm.R` (localPos (0.2,0,0)) and `DriverArmsRig`. `DriverArmsRig` has localEuler (270,0,0): Blender keeps the axis conversion on the armature node. Each `Shoulder.*` bone has (89.98,0,0) to cancel it, so world-space bone positions and axes are clean. Tick *Bake Axis Conversion* if you want the rig node at identity.
- Both SkinnedMeshRenderers have 40 bones, root bone `Shoulder.R` (Unity's choice).
- Bone local frames keep their physical Y and Z in Unity. Local X flips because of handedness: Unity `right = Cross(up, forward)`.

## Bones (one armature `DriverArmsRig`, 40 bones, `.L` / `.R`)
Rest lengths in metres. Every hand and finger bone has local +Y along the bone and +Z toward the back of the hand (or the nail), so flexion is a rotation about local X. `UpperArm` and `Forearm` have local X on the elbow hinge axis.
```
Shoulder.X   0.060   root, at the shoulder joint, stub pointing up, no skin weights (placement bone)
└ UpperArm.X 0.300   head = shoulder joint
  └ Forearm.X 0.260  head = elbow
    └ Hand.X  0.088  head = wrist joint, tail = middle knuckle
      ├ Thumb1.X 0.042 ─ Thumb2.X 0.031 ─ Thumb3.X 0.025
      ├ Index1.X 0.043 ─ Index2.X 0.025 ─ Index3.X 0.019
      ├ Middle1.X 0.047 ─ Middle2.X 0.029 ─ Middle3.X 0.021
      ├ Ring1.X 0.044 ─ Ring2.X 0.027 ─ Ring3.X 0.020
      ├ Pinky1.X 0.034 ─ Pinky2.X 0.021 ─ Pinky3.X 0.018
      └ GripSocket.X 0.030  deform OFF
```
- Middle fingertip to wrist joint: 0.19 m.
- No forearm twist bone (see Limitations).
- Weights: at most 4 influences per vertex, normalised.
- Rest finger flexion, MCP/PIP/DIP in degrees: Index 58/72/37, Middle 81/71/42, Ring 88/66/28, Pinky 88/45/27. Thumb MCP 23, IP 12.

## Rest pose / placement (relative to the reference wheel)
| | Blender | Unity (model space) |
|---|---|---|
| Wheel centre | (0, -0.500, -0.200) | (0, -0.200, 0.500) |
| Wheel axis, pointing at the driver | (0, 0.927, 0.375) | (0, 0.375, -0.927) |
| 12 o'clock direction | (0, -0.375, 0.927) | (0, 0.927, 0.375) |
| Shoulder.L joint | (0.200, 0, 0) | (-0.200, 0, 0) |
| Shoulder.R joint | (-0.200, 0, 0) | (0.200, 0, 0) |
| **Shoulder.L − wheel centre** | (0.200, 0.500, 0.200) | **(-0.200, 0.200, -0.500)** |
| **Shoulder.R − wheel centre** | (-0.200, 0.500, 0.200) | **(0.200, 0.200, -0.500)** |

- The wheel axis is tilted 22° above horizontal, so the rim top leans toward the dashboard.
- Rim centreline R = 0.185 m, tube r = 0.016 m.
- In words: the shoulders are 0.40 m apart, 0.50 m behind and 0.20 m above the wheel centre.
- Elbow interior angle is 118°. The wrist is 9.5° extended with 4° ulnar deviation. Elbows hang down and slightly outward.
- The left hand grips at 9 o'clock and the right at 3 o'clock.

## Grip sockets (`GripSocket.L` / `GripSocket.R`, child of `Hand.L` / `Hand.R`, deform off)
Each socket is at the centre of the rim tube inside the fist, on the rim centreline circle, at 9 o'clock (L) or 3 o'clock (R).

| Axis | Meaning | Left: Blender | Left: Unity | Right: Blender | Right: Unity |
|---|---|---|---|---|---|
| +Y (Unity `up`) | rim tangent toward 12 o'clock | (0,-0.375,0.927) | (0,0.927,0.375) | (0,-0.375,0.927) | (0,0.927,0.375) |
| +Z (Unity `forward`) | radially outward from the wheel centre | (1,0,0) | (-1,0,0) | (-1,0,0) | (1,0,0) |
| +X (Unity `right`) | wheel axis | toward the **driver** (0,0.927,0.375) | toward the **dashboard** (0,-0.375,0.927) | toward the **dashboard** (0,-0.927,-0.375) | toward the **driver** (0,0.375,-0.927) |

In Blender the frame is right-handed, so X = Y × Z. In Unity, `right = Cross(up, forward)`, and that is why X points the opposite way physically. The robust way to build the target is `Quaternion.LookRotation(radialOut, tangentToward12)`: it is the same for both sides in both engines.

| Rest socket in world | Blender | Unity |
|---|---|---|
| L | (0.185, -0.500, -0.200) | (-0.185, -0.200, 0.500) |
| R | (-0.185, -0.500, -0.200) | (0.185, -0.200, 0.500) |

Socket relative to its hand bone (Unity values verified on the imported asset):

| | Blender bone-local position | Unity `localPosition` | Unity `localRotation` (x,y,z,w) |
|---|---|---|---|
| L | (-0.0040, 0.0600, -0.0310) | (0.0040, 0.0600, -0.0310) | (-0.0229, 0.0371, 0.5252, 0.8498) |
| R | (0.0040, 0.0600, -0.0310) | (-0.0040, 0.0600, -0.0310) | (-0.0229, -0.0371, -0.5252, 0.8498) |

Solving for the hand from a grip target (pos `P`, rot `Q` built as above):
```
handRot = Q * Inverse(socket.localRotation)
handPos = P - handRot * socket.localPosition
```
Then run the two-bone IK from the shoulder to `handPos` and set the hand rotation. The grip is rigid under `Hand`, so the rim stays inside the fist with 1.5 mm skin clearance at any wheel angle. Measured closest skin to the rim:
- Fingers: 1.5–1.8 mm.
- Thumb: 1.5–2.7 mm.
- Palm: 1.5 mm.

## Mesh / budget
| Object | Tris | Skin (hand) | Sleeve | Verts |
|---|---|---|---|---|
| DriverArm.L | 5,640 | 2,600 | 3,040 | 2,856 |
| DriverArm.R | 5,640 (mirror) | 2,600 | 3,040 | 2,856 |

- Topology is all quads except the 32-triangle fan at the shoulder dome. The hand is a Catmull-Clark level-1 cage.
- Mesh object origins are at the shoulder joints.
- Shading is smooth. Tangents are exported (MikkTSpace).
- The hand has a skin stub that runs about 6 cm up into the sleeve. The cuff has a rolled lip and a turned-in lining, so it never shows a back face.
- The upper arm ends in a closed dome at the shoulder (low detail).
- The arms are about 25% under the 7–9k budget, which leaves headroom.

## Materials (2 slots, shared by both arms)
| Slot | Material | Base map | Normal map | Roughness / Unity map |
|---|---|---|---|---|
| 0 | `DriverArms_Skin` | `DriverArms_Skin_BaseColor.png` 1024² sRGB | `DriverArms_Skin_Normal.png` 1024² | `DriverArms_Skin_Roughness.png`, `DriverArms_Skin_MetallicSmoothness.png` |
| 1 | `DriverArms_Sleeve` | `DriverArms_Sleeve_BaseColor.png` 512² | `DriverArms_Sleeve_Normal.png` 512² | `DriverArms_Sleeve_Roughness.png`, `DriverArms_Sleeve_MetallicSmoothness.png` |

- **Skin:** natural mid tone with low-frequency variation. Palms are lighter and pinker, knuckles slightly redder, and nail beds and free edges are painted. Roughness is about 0.53–0.6 (nails about 0.3). Hand self-AO is baked into the base colour. UVs are non-overlapping in 0–1.
- **Sleeve:** navy-charcoal fine-gauge knit (heathered). Roughness is about 0.85. **The UVs tile**: 1 UV unit = 6 cm of fabric, and the cuff stitches are drawn 2× wider. Use Wrap Mode *Repeat*.
- For URP Lit:
  - Set the normal maps to Texture Type *Normal map*. They are OpenGL / Y+, which is Unity's convention.
  - Use `*_MetallicSmoothness` as the Metallic Map, with smoothness source *Metallic Alpha*. It has RGB = 0 and A = 1 − roughness.
- Every texture is procedurally authored in Blender/numpy. There were no downloads and there are no external sources.

## Deformation check (Blender, linear skinning as in Unity)
Elbow posed −45°/+40° from rest (about 78°–163° interior) and wrist posed ±30° flexion, ±28° deviation and 60° roll:
- No tearing.
- The skin stub never pokes through the cuff.
- The inner elbow forms a soft crease at the tightest bend.

## Limitations
- The rest elbow is 118° rather than ~100°. I placed the shoulders 0.50 m behind the wheel so the joints sit about level with the eyes (with the head 0.55 m behind and 0.40 m above). With a ~100° bend they would end up about 8 cm in front of the eyes, and the shoulder caps would be in view. IK will override the bend anyway. Change `SHOULDER_BACK` (0.47 gives about 108°) and rebuild if you prefer.
- There is no forearm twist bone. Hand roll relative to the forearm beyond about ±60° twists the wrist skin, which is mostly hidden by the cuff. Let the IK pick the forearm roll (pole) so the wrist stays near neutral as the wheel turns.
- The shoulder dome is visible if the camera looks sideways and down at the shoulder. It needs a seat or torso occluder.
- The grip is solved for R = 0.185 / r = 0.016. For other values, edit `arms_core.py` and rebuild (one run: build, bake and export).
