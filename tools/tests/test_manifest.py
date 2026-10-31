import copy
import json
import shutil

import pytest

import build_manifest
import prepare_clips
from validate_dataset import validate_manifest


@pytest.fixture
def processed(synthetic_dataset, tmp_path):
    out = tmp_path / "out"
    prepare_clips.main(["--src", str(synthetic_dataset), "--out", str(out), "--per-cell", "1"])
    build_manifest.main(["--processed", str(out)])
    return out


def load(out):
    with open(out / "clips_manifest.json") as f:
        return json.load(f)


def test_manifest_is_valid(processed):
    manifest = load(processed)
    errors, _ = validate_manifest(manifest, processed / "clips")
    assert errors == []
    assert manifest["schema_version"] == 1
    assert [p["id"] for p in manifest["positions"]][:2] == ["trachea", "anterior-left"]
    assert [c["id"] for c in manifest["clips"]] == sorted(c["id"] for c in manifest["clips"])


def test_manifest_is_reproducible(synthetic_dataset, tmp_path):
    outs = []
    for name in ("a", "b"):
        out = tmp_path / name
        prepare_clips.main(["--src", str(synthetic_dataset), "--out", str(out), "--per-cell", "1"])
        build_manifest.main(["--processed", str(out)])
        outs.append(out)
    a, b = outs
    assert (a / "clips_manifest.json").read_bytes() == (b / "clips_manifest.json").read_bytes()
    for wav in (a / "clips").iterdir():
        assert wav.read_bytes() == (b / "clips" / wav.name).read_bytes()


def broken(manifest, mutate):
    m = copy.deepcopy(manifest)
    mutate(m)
    return m


@pytest.mark.parametrize("field", ["id", "file", "label", "position", "subject_id", "source_recording_id", "source", "audio"])
def test_missing_required_clip_field(processed, field):
    m = broken(load(processed), lambda m: m["clips"][0].pop(field))
    errors, _ = validate_manifest(m)
    assert any("missing required field" in e and field in e for e in errors)


@pytest.mark.parametrize("field", ["start_s", "end_s", "cycles"])
def test_missing_required_source_field(processed, field):
    m = broken(load(processed), lambda m: m["clips"][0]["source"].pop(field))
    errors, _ = validate_manifest(m)
    assert any(f"source.{field}" in e for e in errors)


CASES = {
    "wrong schema version": (lambda m: m.update(schema_version=2), "schema_version"),
    "invalid label": (lambda m: m["clips"][0].update(label="rhonchi"), "invalid label"),
    "invalid position": (lambda m: m["clips"][0].update(position="posterior-lower-left"), "invalid position"),
    "duplicate id": (lambda m: m["clips"][1].update(id=m["clips"][0]["id"]), "duplicate id"),
    "label in id": (lambda m: m["clips"][0].update(id="clip-crackle-1"), "reveal the answer"),
    "path in file": (lambda m: m["clips"][0].update(file="../x.wav"), "bare .wav"),
    "invalid boundaries": (lambda m: m["clips"][0]["source"].update(end_s=-1), "invalid source boundaries"),
    "cycle label mismatch": (lambda m: m["clips"][0]["source"]["cycles"][0].update(
        crackles=1 - m["clips"][0]["source"]["cycles"][0]["crackles"]), "annotated"),
    "untraceable source": (lambda m: m["clips"][0].update(source_recording_id="nonsense"), "not traceable"),
    "subject mismatch": (lambda m: m["clips"][0].update(subject_id="999"), "does not match source"),
    "duration mismatch": (lambda m: m["clips"][0]["audio"].update(duration_s=99.0), "does not match source window"),
    "unknown position table entry": (lambda m: m["positions"].append({"id": "apex", "icbhi_code": "Ap", "name": "x"}),
                                     "unknown position id"),
}


@pytest.mark.parametrize("case", CASES)
def test_validation_catches(processed, case):
    mutate, fragment = CASES[case]
    errors, _ = validate_manifest(broken(load(processed), mutate))
    assert any(fragment in e for e in errors), errors


def test_overlapping_windows_are_flagged(processed):
    def dup(m):
        clone = copy.deepcopy(m["clips"][0])
        clone["id"] = clone["id"] + "-dup"
        clone["file"] = clone["id"] + ".wav"
        m["clips"].append(clone)
    errors, _ = validate_manifest(broken(load(processed), dup))
    assert any("overlap in source recording" in e for e in errors)


def test_missing_audio_file_is_reported(processed):
    first = load(processed)["clips"][0]["file"]
    (processed / "clips" / first).unlink()
    errors, _ = validate_manifest(load(processed), processed / "clips")
    assert any("audio file not found" in e for e in errors)


def test_build_refuses_to_write_when_audio_missing(processed):
    (processed / "clips_manifest.json").unlink()
    first = json.loads((processed / "selection.json").read_text())["clips"][0]["file"]
    (processed / "clips" / first).unlink()
    with pytest.raises(SystemExit):
        build_manifest.main(["--processed", str(processed)])
    assert not (processed / "clips_manifest.json").exists()


def test_build_without_selection_explains(tmp_path):
    with pytest.raises(SystemExit) as e:
        build_manifest.main(["--processed", str(tmp_path)])
    assert "Run prepare_clips.py first" in str(e.value)


def test_empty_position_cells_are_warnings_not_errors(processed):
    errors, warnings = validate_manifest(load(processed))
    assert errors == []
    assert any("trachea x normal" in w for w in warnings)
