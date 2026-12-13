"""用 Blender 后台模式批量导出《山海遗梦》2m 中式建筑套件。"""
import argparse
import json
from math import radians
from pathlib import Path
import sys

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[2]
CATALOG = ROOT / "My/Assets/Resources/ShanHai/BuildingCatalog.json"
COLORS = (
    ("Timber", (0.52, 0.34, 0.19)),
    ("RedLacquer", (0.58, 0.19, 0.13)),
    ("BlueTile", (0.21, 0.32, 0.36)),
    ("GreenStone", (0.44, 0.50, 0.49)),
    ("Bamboo", (0.41, 0.53, 0.25)),
    ("Thatch", (0.65, 0.53, 0.27)),
    ("DarkIron", (0.23, 0.22, 0.27)),
)


def read_args():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path, help="FBX / GLB 输出目录")
    parser.add_argument("--format", choices=("fbx", "glb", "both"), default="both")
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    return parser.parse_args(args)


def materials():
    result = []
    for name, rgb in COLORS:
        mat = bpy.data.materials.new(name)
        mat.diffuse_color = (*rgb, 1.0)
        mat.use_nodes = True
        shader = mat.node_tree.nodes.get("Principled BSDF")
        shader.inputs["Base Color"].default_value = (*rgb, 1.0)
        shader.inputs["Roughness"].default_value = 0.85
        result.append(mat)
    return result


def to_blender(position):
    return Vector((position["x"], -position["z"], position["y"]))


def make_piece(piece, palette):
    shapes = []
    for part in piece["parts"]:
        if part["cylinder"]:
            bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.5, depth=1)
        else:
            bpy.ops.mesh.primitive_cube_add(size=1)

        shape = bpy.context.object
        shape.location = to_blender(part["center"])
        size = part["size"]
        shape.scale = (size["x"], size["z"], size["y"])
        shape.rotation_euler.x = radians(part["pitch"])
        shape.data.materials.append(palette[part["tone"]])
        shapes.append(shape)

    for shape in shapes:
        shape.select_set(True)
    bpy.context.view_layer.objects.active = shapes[0]
    bpy.ops.object.join()
    model = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    model.name = piece["id"]
    model.data.name = piece["id"]
    return model


def add_snap_markers(model, piece):
    # 空物体保留吸附点在导出文件内。模型原点始终对应游戏的模块局部原点。
    markers = []
    for index, point in enumerate(piece["snaps"]):
        marker = bpy.data.objects.new(f"Snap_{index:02}", None)
        bpy.context.collection.objects.link(marker)
        marker.parent = model
        marker.location = to_blender(point)
        marker.select_set(True)
        markers.append(marker)
    return markers


def main():
    args = read_args()
    args.out.mkdir(parents=True, exist_ok=True)
    kit = json.loads(CATALOG.read_text(encoding="utf-8"))["pieces"]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    palette = materials()

    for piece in kit:
        model = make_piece(piece, palette)
        markers = add_snap_markers(model, piece)
        base = args.out / piece["id"]
        if args.format in ("fbx", "both"):
            result = bpy.ops.export_scene.fbx(
                filepath=str(base.with_suffix(".fbx")), use_selection=True,
                axis_forward="-Z", axis_up="Y", apply_unit_scale=True,
                apply_scale_options="FBX_SCALE_UNITS", bake_anim=False,
                object_types={"MESH", "EMPTY"},
            )
            if "FINISHED" not in result:
                raise RuntimeError(f"FBX 导出失败 {piece['id']}")
        if args.format in ("glb", "both"):
            result = bpy.ops.export_scene.gltf(
                filepath=str(base.with_suffix(".glb")), export_format="GLB", use_selection=True
            )
            if "FINISHED" not in result:
                raise RuntimeError(f"GLB 导出失败 {piece['id']}")
        mesh = model.data
        for obj in [*markers, model]:
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.meshes.remove(mesh)

    print(f"已导出 {len(kit)} 件构件至 {args.out}")


if __name__ == "__main__":
    main()
