"""Build the versioned clips manifest from prepare_clips.py output.

Reads <processed>/selection.json, measures every processed WAV on disk, assembles
clips_manifest.json (schema version 1, see docs/dataset-and-audio.md) and validates it. The
manifest is written only if validation passes, and its content is deterministic: no timestamps
or absolute paths, clips sorted by id.

Usage (from the repo root):
  tools/.venv/bin/python tools/build_manifest.py --processed data/processed
"""

import argparse
import json
import os
import sys

import soundfile as sf

from icbhi import LABELS, POSITIONS
from validate_dataset import SCHEMA_VERSION, manifest_report, validate_manifest

AUDIO_ROOT = "clips"
DATASET = {
    "name": "ICBHI 2017 Respiratory Sound Database",
    "url": "https://bhichallenge.med.auth.gr/ICBHI_2017_Challenge",
    "citation": "Rocha B.M. et al. (2019) Physiological Measurement 40 035001",
}


def build(selection, audio_dir):
    """Return (manifest, problems). Problems are files that could not be measured."""
    problems, clips = [], []
    for rec in selection["clips"]:
        path = os.path.join(audio_dir, rec["file"])
        if not os.path.exists(path):
            problems.append(f"{rec['id']}: processed audio missing: {path}"); continue
        try:
            info = sf.info(path)
        except Exception as e:  # noqa: BLE001
            problems.append(f"{rec['id']}: processed audio unreadable: {e}"); continue
        clips.append({
            "id": rec["id"],
            "file": rec["file"],
            "label": rec["label"],
            "position": rec["position"],
            "subject_id": rec["subject_id"],
            "source_recording_id": rec["source_recording_id"],
            "source": rec["source"],
            "audio": {
                "sample_rate": info.samplerate,
                "channels": info.channels,
                "duration_s": round(info.frames / info.samplerate, 4),
                "source_sample_rate": rec.get("source_sample_rate"),
            },
            "processing": rec.get("processing"),
            "quality": rec.get("quality"),
        })
    clips.sort(key=lambda c: c["id"])
    manifest = {
        "schema_version": SCHEMA_VERSION,
        "dataset": DATASET,
        "pipeline": selection.get("pipeline"),
        "audio_root": AUDIO_ROOT,
        "labels": list(LABELS),
        "positions": [{"id": pid, "icbhi_code": code, "name": name} for code, (pid, name) in POSITIONS.items()],
        "clips": clips,
    }
    return manifest, problems


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--processed", default="data/processed", help="prepare_clips.py output folder")
    ap.add_argument("--out", help="manifest path (default: <processed>/clips_manifest.json)")
    args = ap.parse_args(argv)

    sel_path = os.path.join(args.processed, "selection.json")
    if not os.path.exists(sel_path):
        sys.exit(f"error: {sel_path} not found. Run prepare_clips.py first.")
    with open(sel_path) as f:
        selection = json.load(f)

    audio_dir = os.path.join(args.processed, AUDIO_ROOT)
    manifest, problems = build(selection, audio_dir)
    errors, warnings = validate_manifest(manifest, audio_dir)
    for w in warnings:
        print("warning: " + w)
    if problems or errors:
        print(f"{len(problems) + len(errors)} ERROR(S) - manifest not written:")
        for e in (problems + errors)[:50]:
            print("  " + e)
        sys.exit(1)

    out = args.out or os.path.join(args.processed, "clips_manifest.json")
    with open(out, "w") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")
    print(manifest_report(manifest))
    print(f"\nwrote {out}")


if __name__ == "__main__":
    main()
