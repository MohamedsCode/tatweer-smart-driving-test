# Builds every kit module (LOD0 + LOD1), bakes ambient occlusion for LOD0 into one shared atlas (UV map "UVMap"),
# saves the editable .blend and exports one FBX for Unity. Run inside Blender after exec'ing core/villas/modules.
import bpy, math, os, time
from mathutils import Vector

PROJECT = "c:/UnityProjects/VRRR/"
OUT_DIR = PROJECT + "Assets/Driving/World/Architecture/"
SRC_DIR = PROJECT + "ArtSource/Blender/"
ATLAS = 2048
GRID = 6                     # 6 x 6 regions in the AO atlas
GROUNDED = ("Villa", "Wall", "Gate", "Carport", "AptBase", "OfficeBase", "Parade", "Streetlight", "BusShelter", "Bench", "Bollard", "Bin", "Cabinet")

MODULES = [
    # (name, builder(lod) -> Builder, has_ao)
    ("VillaEmirati_A", lambda l, n: villa_emirati(n, seed=3, wing=True, tower=True, lod=l)),
    ("VillaEmirati_B", lambda l, n: villa_emirati(n, seed=8, wing=False, tower=False, lod=l)),
    ("VillaModern_A", lambda l, n: villa_modern(n, seed=4, lod=l)),
    ("VillaContemporary_A", lambda l, n: villa_contemporary(n, seed=6, lod=l)),
    ("WallSeg", lambda l, n: wall_segment(n, lod=l)),
    ("Gate", lambda l, n: gate(n, lod=l)),
    ("Carport", lambda l, n: carport(n, lod=l)),
    ("AptBase_Lobby_24", lambda l, n: apt_base(n, 24, 16, False, lod=l)),
    ("AptBase_Shops_24", lambda l, n: apt_base(n, 24, 16, True, lod=l)),
    ("AptFloor_A_24", lambda l, n: apt_floor(n, 24, 16, "A", lod=l)),
    ("AptFloor_B_24", lambda l, n: apt_floor(n, 24, 16, "B", lod=l)),
    ("AptRoof_24", lambda l, n: apt_roof(n, 24, 16, 2, lod=l)),
    ("AptBase_Lobby_30", lambda l, n: apt_base(n, 30, 18, False, lod=l)),
    ("AptBase_Shops_30", lambda l, n: apt_base(n, 30, 18, True, lod=l)),
    ("AptFloor_A_30", lambda l, n: apt_floor(n, 30, 18, "A", lod=l)),
    ("AptFloor_B_30", lambda l, n: apt_floor(n, 30, 18, "B", lod=l)),
    ("AptRoof_30", lambda l, n: apt_roof(n, 30, 18, 5, lod=l)),
    ("OfficeBase", lambda l, n: office_base(n, lod=l)),
    ("OfficeFloor", lambda l, n: office_floor(n, lod=l)),
    ("OfficeRoof", lambda l, n: office_roof(n, seed=7, lod=l)),
    ("ParadeBay", lambda l, n: parade_bay(n, lod=l)),
    ("ParadeEnd", lambda l, n: parade_end(n, lod=l)),
    ("Streetlight", lambda l, n: streetlight(n, lod=l)),
    ("BusShelter", lambda l, n: bus_shelter(n, lod=l)),
    ("Bench", lambda l, n: bench(n, lod=l)),
    ("Bollard", lambda l, n: bollard(n, lod=l)),
    ("Bin", lambda l, n: bin_(n, lod=l)),
    ("Cabinet", lambda l, n: utility_cabinet(n, lod=l)),
    ("RoundHQ", lambda l, n: round_hq(n, lod=l)),
    ("Mosque_A", lambda l, n: mosque(n, seed=1, dome=False, lod=l)),
    ("Mosque_B", lambda l, n: mosque(n, seed=2, dome=True, lod=l)),
    ("Petrol", lambda l, n: petrol_station(n, lod=l)),
    ("Fort", lambda l, n: fort(n, lod=l)),
    ("LeaningTower", lambda l, n: leaning_tower(n, lod=l)),
    ("GrandMosque", lambda l, n: grand_mosque(n, lod=l)),
]


def bake_material(img):
    m = bpy.data.materials.get("ADKitBake") or bpy.data.materials.new("ADKitBake")
    m.use_nodes = True
    nt = m.node_tree
    tex = nt.nodes.get("AOTarget") or nt.nodes.new("ShaderNodeTexImage")
    tex.name = "AOTarget"; tex.image = img
    nt.nodes.active = tex
    return m


def pack_into_region(ob, idx):
    """Smart-project the object's UVs, then fit them into atlas region idx (with a small inset)."""
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.02, area_weight=1.0, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    gx, gy = idx % GRID, idx // GRID
    cell = 1.0 / GRID; pad = 4.0 / ATLAS
    uv = ob.data.uv_layers.active.data
    for d in uv:
        u, v = d.uv
        d.uv = (gx * cell + pad + u * (cell - 2 * pad), 1 - (gy + 1) * cell + pad + v * (cell - 2 * pad))


def white_uv(ob):
    """LOD1 / no-AO meshes: every UV points at the atlas' white top-right texel."""
    if not ob.data.uv_layers: ob.data.uv_layers.new(name="UVMap")
    for d in ob.data.uv_layers.active.data: d.uv = (.99, .01)          # unused bottom-right cell (stays white)


def run(bake=True, samples=48):
    t0 = time.time()
    os.makedirs(OUT_DIR, exist_ok=True); os.makedirs(SRC_DIR, exist_ok=True)
    clear_kit()
    for ob in list(bpy.data.objects):
        if ob.name.startswith(("ADGround", "ADCam", "ADSun", "Cube")): bpy.data.objects.remove(ob, do_unlink=True)
    col = kit_collection()
    img = bpy.data.images.get("AD_AO") or bpy.data.images.new("AD_AO", ATLAS, ATLAS, alpha=False)
    img.generated_color = (1, 1, 1, 1)
    img.pixels[:] = [1.0] * (ATLAS * ATLAS * 4)
    mat = bake_material(img)
    lod0 = []
    report = []
    for i, (name, fn) in enumerate(MODULES):
        for lod in (0, 1):
            ob = fn(lod, f"AD_{name}_LOD{lod}").to_object(col)
            ob.data.materials.clear(); ob.data.materials.append(mat)
            tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
            report.append(f"{ob.name}: {tris} tris")
            if lod == 0: pack_into_region(ob, i); lod0.append(ob)
            else: white_uv(ob)
    # ---- bake AO, one module at a time, alone in the scene (plus a ground plane for grounded modules)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.samples = samples; sc.cycles.use_denoising = False
    sc.cycles.device = "CPU"                     # never compete with the Unity editor for the GPU
    sc.render.bake.use_clear = False; sc.render.bake.margin = 3
    try: sc.world.light_settings.distance = 2.0
    except Exception: pass
    me = bpy.data.meshes.new("ADBakeGround"); me.from_pydata([(-60, -60, 0), (60, -60, 0), (60, 60, 0), (-60, 60, 0)], [], [(0, 1, 2, 3)])
    ground = bpy.data.objects.new("ADBakeGround", me); sc.collection.objects.link(ground)
    if bake:
        all_kit = [o for o in col.objects]
        for ob in lod0:
            for o in all_kit: o.hide_render = (o is not ob)
            ground.hide_render = not ob.name[3:].startswith(GROUNDED)
            bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
            bpy.ops.object.bake(type="AO", margin=3, use_clear=False)
        for o in all_kit: o.hide_render = False
    bpy.data.objects.remove(ground, do_unlink=True)
    img.filepath_raw = OUT_DIR + "AD_KitAO.png"; img.file_format = "PNG"; img.save()
    # ---- save the editable source and export the FBX (Unity: Y up, -Z forward conversion, metres)
    bpy.ops.wm.save_as_mainfile(filepath=SRC_DIR + "AbuDhabiKit.blend", copy=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in col.objects: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=OUT_DIR + "AbuDhabiKit.fbx", use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
                             colors_type="SRGB", use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    report.append(f"export done in {time.time() - t0:.0f} s")
    return "\n".join(report)


print(run())
