import struct

import pytest

from prepare_patient_model import prepare, read_glb, write_glb


def source_glb(path):
    positions = struct.pack("<9f", 0, 0, 0, 1, 0, 0, 0, 1, 0)
    morph = struct.pack("<9f", *([0.5] * 9))
    indices = struct.pack("<3H", 0, 1, 2) + b"\x00\x00"
    image = b"\x89PNG-test"
    binary = positions + morph + indices + image + b"\x00" * (-len(image) % 4)
    gltf = {
        "asset": {"version": "2.0"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": "body", "mesh": 0, "weights": [0.0]}],
        "meshes": [{"name": "m", "primitives": [{
            "attributes": {"POSITION": 0}, "indices": 2, "material": 0,
            "targets": [{"POSITION": 1}],
        }]}],
        "materials": [{"name": "Skin", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}],
        "textures": [{"source": 0}],
        "images": [{"bufferView": 3, "mimeType": "image/png"}],
        "animations": [{"name": "motion", "channels": [], "samplers": []}],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3"},
            {"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3"},
            {"bufferView": 2, "componentType": 5123, "count": 3, "type": "SCALAR"},
        ],
        "bufferViews": [
            {"buffer": 0, "byteOffset": 0, "byteLength": 36},
            {"buffer": 0, "byteOffset": 36, "byteLength": 36},
            {"buffer": 0, "byteOffset": 72, "byteLength": 6},
            {"buffer": 0, "byteOffset": 80, "byteLength": len(image)},
        ],
        "buffers": [{"byteLength": len(binary)}],
    }
    write_glb(path, gltf, binary)
    return binary, positions, image


def test_strips_blend_shapes_and_animation_but_keeps_geometry(tmp_path):
    source = tmp_path / "source.glb"
    _, positions, _ = source_glb(source)
    prepare(source, tmp_path / "out")

    gltf, binary = read_glb(tmp_path / "out" / "PatientBody.glb")
    primitive = gltf["meshes"][0]["primitives"][0]
    assert "targets" not in primitive
    assert "animations" not in gltf
    assert "images" not in gltf
    assert "weights" not in gltf["nodes"][0]
    assert gltf["materials"][0]["name"] == "Skin"
    view = gltf["bufferViews"][gltf["accessors"][primitive["attributes"]["POSITION"]]["bufferView"]]
    assert binary[view["byteOffset"]:view["byteOffset"] + view["byteLength"]] == positions


def test_names_textures_by_material_and_leaves_source_unchanged(tmp_path):
    source = tmp_path / "source.glb"
    _, _, image = source_glb(source)
    before = source.read_bytes()

    assert prepare(source, tmp_path / "out") == ["Skin_color.png"]

    assert (tmp_path / "out" / "Textures" / "Skin_color.png").read_bytes() == image
    assert source.read_bytes() == before


def test_rejects_a_file_that_is_not_a_glb(tmp_path):
    bad = tmp_path / "bad.glb"
    bad.write_bytes(b"not a model")
    with pytest.raises(ValueError):
        read_glb(bad)
