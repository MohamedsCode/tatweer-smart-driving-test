# Preview helpers: palette-mapped preview colours, preview material, sun + sky, camera and an EEVEE still.
import bpy, math
from mathutils import Vector

PREVIEW_PALETTE = {(1.0, 0.0, 1.0): (0.90, 0.84, 0.72), (0.0, 1.0, 1.0): (0.97, 0.95, 0.90), (1.0, 1.0, 0.0): (0.74, 0.64, 0.50)}


def preview_material():
    m = bpy.data.materials.get("ADKitPreview")
    if m: return m
    m = bpy.data.materials.new("ADKitPreview"); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
    attr = nt.nodes.new("ShaderNodeVertexColor"); attr.layer_name = "Preview"
    # back faces render bright red: catches inside-out geometry at a glance
    geo = nt.nodes.new("ShaderNodeNewGeometry"); mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"
    mix.inputs[7].default_value = (1, 0, 0, 1)
    nt.links.new(geo.outputs["Backfacing"], mix.inputs[0]); nt.links.new(attr.outputs["Color"], mix.inputs[6])
    nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = .7
    return m


def make_preview_colors(ob):
    me = ob.data
    src = me.color_attributes.get("Col")
    dst = me.color_attributes.get("Preview") or me.color_attributes.new("Preview", "BYTE_COLOR", "CORNER")
    for i, c in enumerate(src.data):
        k = (round(c.color[0], 2), round(c.color[1], 2), round(c.color[2], 2))
        rgb = PREVIEW_PALETTE.get(k, (c.color[0], c.color[1], c.color[2]))
        dst.data[i].color = (rgb[0], rgb[1], rgb[2], 1)
    if not me.materials: me.materials.append(preview_material())


def stage(target=(0, 0, 4), dist=38, yaw=-35, pitch=14, lens=35):
    sc = bpy.context.scene
    for ob in list(sc.objects):
        if ob.type in ("CAMERA", "LIGHT") or ob.name == "Cube": bpy.data.objects.remove(ob, do_unlink=True)
    cam_data = bpy.data.cameras.new("ADCam"); cam_data.lens = lens
    cam = bpy.data.objects.new("ADCam", cam_data); sc.collection.objects.link(cam)
    t = Vector(target)
    d = Vector((math.sin(math.radians(yaw)) * math.cos(math.radians(pitch)), -math.cos(math.radians(yaw)) * math.cos(math.radians(pitch)), math.sin(math.radians(pitch))))
    cam.location = t + d * dist
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sun_d = bpy.data.lights.new("ADSun", "SUN"); sun_d.energy = 4.0; sun_d.angle = math.radians(1.5)
    sun = bpy.data.objects.new("ADSun", sun_d); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(45), 0, math.radians(-40))
    w = sc.world or bpy.data.worlds.new("World"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes.get("Background"); bg.inputs[0].default_value = (0.55, 0.70, 0.92, 1); bg.inputs[1].default_value = 1.0
    ground = bpy.data.objects.get("ADGround")
    if not ground:
        me = bpy.data.meshes.new("ADGround"); me.from_pydata([(-80, -80, 0), (80, -80, 0), (80, 80, 0), (-80, 80, 0)], [], [(0, 1, 2, 3)])
        ground = bpy.data.objects.new("ADGround", me); sc.collection.objects.link(ground)
        gm = bpy.data.materials.new("ADGroundMat"); gm.use_nodes = True
        gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.78, 0.70, 0.56, 1)
        me.materials.append(gm)
    try: sc.render.engine = "BLENDER_EEVEE_NEXT"
    except Exception: sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 1280, 800
    sc.view_settings.view_transform = "Standard"


def render(path):
    sc = bpy.context.scene
    if sc.render.engine == "CYCLES": sc.cycles.device = "CPU"     # keep the GPU free for Unity
    else: sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 16; sc.cycles.use_denoising = True
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path
