#!/usr/bin/env python3
"""Make the project's working copy of the patient model from the untouched GLB.

Keeps meshes, skin and bone weights. Drops blend shapes and animation, which a static baked patient
never uses, and writes each texture to its own file named after its material, so Unity import
settings can be chosen per texture. The source file is only read.

Usage: prepare_patient_model.py SOURCE.glb OUTPUT_DIR
"""

import argparse
import json
import struct
import sys
from pathlib import Path

GLB_MAGIC = b"glTF"
JSON_CHUNK = b"JSON"
BIN_CHUNK = b"BIN\x00"
COMPONENT_SIZE = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}
TYPE_COUNT = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
MIME_EXTENSION = {"image/png": ".png", "image/jpeg": ".jpg"}


def read_glb(path):
    """Returns the parsed JSON chunk and the binary chunk."""
    data = Path(path).read_bytes()
    if data[:4] != GLB_MAGIC:
        raise ValueError(f"{path} is not a GLB file")
    json_length, json_type = struct.unpack_from("<I4s", data, 12)
    if json_type != JSON_CHUNK:
        raise ValueError(f"{path}: first chunk is not JSON")
    gltf = json.loads(data[20:20 + json_length])
    offset = 20 + json_length
    bin_length, bin_type = struct.unpack_from("<I4s", data, offset)
    if bin_type != BIN_CHUNK:
        raise ValueError(f"{path}: second chunk is not binary")
    return gltf, data[offset + 8:offset + 8 + bin_length]


def write_glb(path, gltf, binary):
    json_bytes = json.dumps(gltf, separators=(",", ":"), sort_keys=True).encode("utf-8")
    json_bytes += b" " * (-len(json_bytes) % 4)
    binary += b"\x00" * (-len(binary) % 4)
    total = 12 + 8 + len(json_bytes) + 8 + len(binary)
    with open(path, "wb") as out:
        out.write(struct.pack("<4sII", GLB_MAGIC, 2, total))
        out.write(struct.pack("<I4s", len(json_bytes), JSON_CHUNK) + json_bytes)
        out.write(struct.pack("<I4s", len(binary), BIN_CHUNK) + binary)


def extract_textures(gltf, binary):
    """Returns {file name: bytes}, naming each image by the material and slot that use it."""
    slots = {}
    for material in gltf.get("materials", []):
        pbr = material.get("pbrMetallicRoughness", {})
        uses = [("color", pbr.get("baseColorTexture")), ("normal", material.get("normalTexture"))]
        for slot, reference in uses:
            if reference is None:
                continue
            source = gltf["textures"][reference["index"]]["source"]
            slots.setdefault(source, f"{material['name']}_{slot}")

    views = gltf["bufferViews"]
    files = {}
    for index, image in enumerate(gltf.get("images", [])):
        if "bufferView" not in image or index not in slots:
            continue
        extension = MIME_EXTENSION.get(image.get("mimeType"))
        if extension is None:
            raise ValueError(f"image {index}: unsupported type {image.get('mimeType')}")
        view = views[image["bufferView"]]
        start = view.get("byteOffset", 0)
        files[slots[index] + extension] = binary[start:start + view["byteLength"]]
    return files


def accessor_bytes(gltf, binary, accessor):
    """Copies an accessor's elements tightly packed, whatever stride its buffer view has."""
    view = gltf["bufferViews"][accessor["bufferView"]]
    element = COMPONENT_SIZE[accessor["componentType"]] * TYPE_COUNT[accessor["type"]]
    start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    stride = view.get("byteStride", element)
    if stride == element:
        return binary[start:start + element * accessor["count"]]
    return b"".join(binary[start + i * stride:start + i * stride + element] for i in range(accessor["count"]))


def strip(gltf, binary):
    """Returns a geometry-only copy: no blend shapes, animation or images."""
    used = []

    def keep(index):
        if index not in used:
            used.append(index)
        return used.index(index)

    result = {key: gltf[key] for key in ("asset", "nodes", "scene", "scenes") if key in gltf}
    meshes = []
    for mesh in gltf["meshes"]:
        primitives = []
        for primitive in mesh["primitives"]:
            copy = {key: value for key, value in primitive.items() if key not in ("targets", "extras")}
            copy["attributes"] = {name: keep(a) for name, a in primitive["attributes"].items()}
            if "indices" in primitive:
                copy["indices"] = keep(primitive["indices"])
            primitives.append(copy)
        meshes.append({"name": mesh.get("name", ""), "primitives": primitives})
    result["meshes"] = meshes

    nodes = []
    for node in gltf["nodes"]:
        nodes.append({key: value for key, value in node.items() if key != "weights"})
    result["nodes"] = nodes

    result["skins"] = []
    for skin in gltf.get("skins", []):
        copy = dict(skin)
        if "inverseBindMatrices" in skin:
            copy["inverseBindMatrices"] = keep(skin["inverseBindMatrices"])
        result["skins"].append(copy)

    # Materials keep their names, which the patient builder uses to group surfaces.
    result["materials"] = [{"name": m["name"], "doubleSided": m.get("doubleSided", False)} for m in gltf["materials"]]

    output = bytearray()
    views = []
    accessors = []
    for index in used:
        source = gltf["accessors"][index]
        if "sparse" in source:
            raise ValueError(f"accessor {index} is sparse, which this tool does not handle")
        output += b"\x00" * (-len(output) % 4)
        data = accessor_bytes(gltf, binary, source)
        views.append({"buffer": 0, "byteOffset": len(output), "byteLength": len(data)})
        output += data
        copy = {key: value for key, value in source.items() if key != "byteOffset"}
        copy["bufferView"] = len(views) - 1
        accessors.append(copy)
    result["accessors"] = accessors
    result["bufferViews"] = views
    result["buffers"] = [{"byteLength": len(output)}]
    return result, bytes(output)


def prepare(source, output_dir):
    gltf, binary = read_glb(source)
    stripped, stripped_binary = strip(gltf, binary)
    output_dir = Path(output_dir)
    textures = output_dir / "Textures"
    textures.mkdir(parents=True, exist_ok=True)
    write_glb(output_dir / "PatientBody.glb", stripped, stripped_binary)
    files = extract_textures(gltf, binary)
    for name, data in sorted(files.items()):
        (textures / name).write_bytes(data)
    return sorted(files)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("source", type=Path)
    parser.add_argument("output_dir", type=Path)
    args = parser.parse_args()
    if not args.source.is_file():
        print(f"Missing source model: {args.source}", file=sys.stderr)
        return 1
    names = prepare(args.source, args.output_dir)
    print(f"Wrote PatientBody.glb and {len(names)} textures to {args.output_dir}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
