"""Validate the raw ICBHI download or a generated clips manifest.

  --raw SRC        check the downloaded dataset: names, annotations, audio, published counts,
                   and (with --meta) the official train/test split and diagnosis files
  --manifest PATH  check a clips_manifest.json: schema, IDs, labels, positions, traceability,
                   boundaries, audio files and distributions

Usage (from the repo root):
  tools/.venv/bin/python tools/validate_dataset.py --raw data/raw/ICBHI_final_database --meta data/raw/icbhi_metadata
  tools/.venv/bin/python tools/validate_dataset.py --manifest data/processed/clips_manifest.json
"""

import argparse
import json
import os
import re
import sys
from collections import Counter, defaultdict

import soundfile as sf

from icbhi import LABELS, POSITIONS, parse_filename, read_annotation, read_diagnosis, read_split

SCHEMA_VERSION = 1
PUBLISHED_RECORDINGS = 920
PUBLISHED_CYCLES = 6898
ID_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]*$")
DURATION_TOLERANCE_S = 0.05   # processed length vs. source boundaries (resampling rounding)
FILE_TOLERANCE_S = 0.002      # manifest duration vs. the WAV on disk
BOUNDARY_TOLERANCE_S = 1e-3

REQUIRED_CLIP_FIELDS = ("id", "file", "label", "position", "subject_id", "source_recording_id", "source", "audio")
REQUIRED_SOURCE_FIELDS = ("start_s", "end_s", "cycles")
REQUIRED_AUDIO_FIELDS = ("sample_rate", "duration_s")
REQUIRED_CYCLE_FIELDS = ("start_s", "end_s", "crackles", "wheezes")


def validate_manifest(manifest, audio_dir=None):
    """Return (errors, warnings). audio_dir enables checks against the WAV files on disk."""
    errors, warnings = [], []
    if not isinstance(manifest, dict):
        return ["manifest must be a JSON object"], warnings
    for key in ("schema_version", "labels", "positions", "clips"):
        if key not in manifest:
            errors.append(f"missing top-level field '{key}'")
    if errors:
        return errors, warnings
    if manifest["schema_version"] != SCHEMA_VERSION:
        errors.append(f"schema_version {manifest['schema_version']!r} is not supported (expected {SCHEMA_VERSION})")
    if list(manifest["labels"]) != list(LABELS):
        errors.append(f"labels must be exactly {list(LABELS)}, got {manifest['labels']}")

    position_ids = set()
    canonical = {pid: (code, name) for code, (pid, name) in POSITIONS.items()}
    for pos in manifest["positions"]:
        missing = [k for k in ("id", "icbhi_code", "name") if k not in pos]
        if missing:
            errors.append(f"position entry {pos} is missing {missing}"); continue
        if pos["id"] not in canonical:
            errors.append(f"unknown position id {pos['id']!r}")
        elif canonical[pos["id"]][0] != pos["icbhi_code"]:
            errors.append(f"position {pos['id']!r} must map to ICBHI code {canonical[pos['id']][0]!r}, got {pos['icbhi_code']!r}")
        if pos["id"] in position_ids:
            errors.append(f"duplicate position id {pos['id']!r}")
        position_ids.add(pos["id"])

    seen_ids, seen_files = set(), set()
    windows_by_recording = defaultdict(list)
    for i, clip in enumerate(manifest["clips"]):
        where = f"clip[{i}] {clip.get('id', '?')}"
        missing = [k for k in REQUIRED_CLIP_FIELDS if k not in clip]
        if missing:
            errors.append(f"{where}: missing required field(s) {missing}"); continue
        src, audio = clip["source"], clip["audio"]
        missing = ([f"source.{k}" for k in REQUIRED_SOURCE_FIELDS if k not in src]
                   + [f"audio.{k}" for k in REQUIRED_AUDIO_FIELDS if k not in audio])
        if missing:
            errors.append(f"{where}: missing required field(s) {missing}"); continue

        cid, fname, label = clip["id"], clip["file"], clip["label"]
        if not isinstance(cid, str) or not ID_RE.match(cid):
            errors.append(f"{where}: id must match {ID_RE.pattern}")
        if cid in seen_ids:
            errors.append(f"{where}: duplicate id")
        seen_ids.add(cid)
        if os.path.basename(fname) != fname or not fname.endswith(".wav"):
            errors.append(f"{where}: file must be a bare .wav file name, got {fname!r}")
        if fname in seen_files:
            errors.append(f"{where}: file {fname!r} is used by more than one clip")
        seen_files.add(fname)
        if label not in LABELS:
            errors.append(f"{where}: invalid label {label!r}")
        if clip["position"] not in position_ids:
            errors.append(f"{where}: invalid position {clip['position']!r}")
        for word in LABELS:
            if word in str(cid).lower() or word in str(fname).lower():
                errors.append(f"{where}: id/file contains the label word {word!r}, which would reveal the answer")

        try:
            rec = parse_filename(clip["source_recording_id"])
            if rec.subject_id != clip["subject_id"]:
                errors.append(f"{where}: subject_id {clip['subject_id']!r} does not match source recording {rec.stem}")
            if rec.position != clip["position"]:
                errors.append(f"{where}: position {clip['position']!r} does not match source recording location {rec.location}")
        except ValueError as e:
            errors.append(f"{where}: source_recording_id not traceable: {e}")

        start, end, cycles = src["start_s"], src["end_s"], src["cycles"]
        if not (isinstance(start, (int, float)) and isinstance(end, (int, float)) and 0 <= start < end):
            errors.append(f"{where}: invalid source boundaries start={start} end={end}"); continue
        if not cycles:
            errors.append(f"{where}: source.cycles is empty")
        prev_end = None
        for j, cyc in enumerate(cycles):
            if any(k not in cyc for k in REQUIRED_CYCLE_FIELDS):
                errors.append(f"{where}: cycle {j} is missing fields {REQUIRED_CYCLE_FIELDS}"); continue
            if cyc["crackles"] not in (0, 1) or cyc["wheezes"] not in (0, 1):
                errors.append(f"{where}: cycle {j} has invalid flags"); continue
            if not (start - BOUNDARY_TOLERANCE_S <= cyc["start_s"] < cyc["end_s"] <= end + BOUNDARY_TOLERANCE_S):
                errors.append(f"{where}: cycle {j} lies outside the clip boundaries")
            if prev_end is not None and cyc["start_s"] < prev_end - BOUNDARY_TOLERANCE_S:
                errors.append(f"{where}: cycle {j} overlaps the previous cycle")
            prev_end = cyc["end_s"]
            cyc_label = LABELS[cyc["crackles"] + 2 * cyc["wheezes"]]
            if label in LABELS and cyc_label != label:
                errors.append(f"{where}: cycle {j} is annotated {cyc_label!r} but the clip is labelled {label!r}")
        windows_by_recording[clip["source_recording_id"]].append((start, end, cid))

        sr, dur = audio["sample_rate"], audio["duration_s"]
        if not isinstance(sr, int) or sr <= 0:
            errors.append(f"{where}: audio.sample_rate must be a positive integer")
        if not isinstance(dur, (int, float)) or dur <= 0:
            errors.append(f"{where}: audio.duration_s must be positive")
        elif abs(dur - (end - start)) > DURATION_TOLERANCE_S:
            errors.append(f"{where}: audio duration {dur:.3f} s does not match source window {end - start:.3f} s")

        if audio_dir is not None:
            path = os.path.join(audio_dir, fname)
            if not os.path.exists(path):
                errors.append(f"{where}: audio file not found: {path}"); continue
            try:
                info = sf.info(path)
            except Exception as e:  # noqa: BLE001
                errors.append(f"{where}: audio file unreadable: {e}"); continue
            if info.channels != 1:
                errors.append(f"{where}: expected mono, file has {info.channels} channels")
            if info.samplerate != sr:
                errors.append(f"{where}: file sample rate {info.samplerate} != manifest {sr}")
            if isinstance(dur, (int, float)) and abs(info.frames / info.samplerate - dur) > FILE_TOLERANCE_S:
                errors.append(f"{where}: file duration {info.frames / info.samplerate:.3f} s != manifest {dur}")
            if info.subtype != "PCM_16":
                warnings.append(f"{where}: expected 16-bit PCM, file is {info.subtype}")

    for recording, wins in windows_by_recording.items():
        wins.sort()
        for (s1, e1, a), (s2, e2, b) in zip(wins, wins[1:]):
            if s2 < e1 - BOUNDARY_TOLERANCE_S:
                errors.append(f"clips {a} and {b} overlap in source recording {recording} (duplicate audio)")

    present = Counter((c.get("position"), c.get("label")) for c in manifest["clips"])
    for pid in sorted(position_ids):
        for label in LABELS:
            if not present[(pid, label)]:
                warnings.append(f"no clips for {pid} x {label}")
    return errors, warnings


def manifest_report(manifest):
    clips = manifest["clips"]
    table = Counter((c["position"], c["label"]) for c in clips)
    lines = [f"clips: {len(clips)}, subjects: {len({c['subject_id'] for c in clips})}",
             f"{'':16}" + "".join(f"{k:>9}" for k in LABELS)]
    for pos in manifest["positions"]:
        lines.append(f"{pos['id']:16}" + "".join(f"{table[(pos['id'], k)]:>9}" for k in LABELS))
    devices = Counter(c["source"].get("device") for c in clips)
    lines.append(f"devices: {dict(devices)}")
    return "\n".join(lines)


def validate_raw(src, meta=None):
    """Return (problems, report_lines) for a raw ICBHI folder."""
    problems, lines = [], []
    stems = sorted(f[:-4] for f in os.listdir(src) if f.endswith(".wav"))
    by_loc, by_dev, by_sr, by_ch = Counter(), Counter(), Counter(), Counter()
    loc_label = defaultdict(Counter)
    n_cycles = 0
    for stem in stems:
        try:
            rec = parse_filename(stem)
        except ValueError as e:
            problems.append(str(e)); continue
        txt = os.path.join(src, stem + ".txt")
        if not os.path.exists(txt):
            problems.append(f"missing annotation: {stem}"); continue
        try:
            info = sf.info(os.path.join(src, stem + ".wav"))
        except Exception as e:  # noqa: BLE001
            problems.append(f"unreadable audio {stem}: {e}"); continue
        cycles, issues = read_annotation(txt, info.frames / info.samplerate)
        problems.extend(f"{stem}: {x}" for x in issues)
        by_loc[rec.location] += 1; by_dev[rec.device] += 1
        by_sr[info.samplerate] += 1; by_ch[info.channels] += 1
        for c in cycles:
            loc_label[rec.position][c.label] += 1
        n_cycles += len(cycles)

    lines += [f"recordings: {len(stems)} (published {PUBLISHED_RECORDINGS})",
              f"valid cycles: {n_cycles} (published {PUBLISHED_CYCLES})",
              f"by location: {dict(by_loc)}", f"by device: {dict(by_dev)}",
              f"sample rates: {dict(by_sr)}", f"channels: {dict(by_ch)}",
              "", f"{'':16}" + "".join(f"{k:>9}" for k in LABELS)]
    for pid, _ in POSITIONS.values():
        lines.append(f"{pid:16}" + "".join(f"{loc_label[pid][k]:>9}" for k in LABELS))
    if len(stems) != PUBLISHED_RECORDINGS or n_cycles != PUBLISHED_CYCLES:
        problems.append("counts differ from the published dataset (incomplete or modified copy?)")

    if meta:
        split_path = os.path.join(meta, "ICBHI_challenge_train_test.txt")
        diag_path = os.path.join(meta, "ICBHI_Challenge_diagnosis.txt")
        if os.path.exists(split_path):
            split = read_split(split_path)
            # Match on patient_index_location: the device suffix is the part affected by the
            # dataset's documented file-renaming bug, and the split file predates one fix.
            key = lambda stem: "_".join(stem.split("_")[:3])  # noqa: E731
            by_key = {key(s): s for s in split}
            missing = [s for s in stems if key(s) not in by_key]
            renamed = [(by_key[key(s)], s) for s in stems if key(s) in by_key and by_key[key(s)] != s]
            subjects = defaultdict(set)
            for stem, part in split.items():
                subjects[stem.split("_")[0]].add(part)
            both = sorted(s for s, parts in subjects.items() if len(parts) > 1)
            lines += ["", f"official split: {dict(Counter(split.values()))}",
                      f"subjects in both train and test: {len(both)} {both}"]
            for old, new in renamed:
                lines.append(f"note: split file lists {old}; dataset file is {new} (device name differs)")
            if missing:
                problems.append(f"{len(missing)} recordings are not in the official split file")
        else:
            lines.append(f"(official split file not found in {meta})")
        if os.path.exists(diag_path):
            diag = read_diagnosis(diag_path)
            lines.append(f"diagnoses (subjects): {dict(Counter(diag.values()))}")
            unknown = {stem.split('_')[0] for stem in stems} - set(diag)
            if unknown:
                problems.append(f"{len(unknown)} subjects have no diagnosis entry")
        else:
            lines.append(f"(diagnosis file not found in {meta})")
    return problems, lines


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    mode = ap.add_mutually_exclusive_group(required=True)
    mode.add_argument("--raw", help="raw ICBHI folder")
    mode.add_argument("--manifest", help="clips_manifest.json")
    ap.add_argument("--meta", help="folder with the official split/diagnosis files (with --raw)")
    ap.add_argument("--audio-dir", help="processed clip folder (default: <manifest dir>/<audio_root>)")
    args = ap.parse_args(argv)

    if args.raw:
        if not os.path.isdir(args.raw):
            sys.exit(f"error: raw dataset folder not found: {args.raw}")
        problems, lines = validate_raw(args.raw, args.meta)
        print("\n".join(lines))
        if problems:
            print(f"\n{len(problems)} PROBLEM(S):")
            for p in problems[:30]:
                print("  " + p)
            sys.exit(1)
        print("\nOK")
        return

    if not os.path.exists(args.manifest):
        sys.exit(f"error: manifest not found: {args.manifest} (run build_manifest.py first)")
    with open(args.manifest) as f:
        try:
            manifest = json.load(f)
        except json.JSONDecodeError as e:
            sys.exit(f"error: manifest is not valid JSON: {e}")
    audio_dir = args.audio_dir or os.path.join(os.path.dirname(os.path.abspath(args.manifest)),
                                               manifest.get("audio_root", "clips"))
    errors, warnings = validate_manifest(manifest, audio_dir)
    for w in warnings:
        print("warning: " + w)
    if errors:
        print(f"\n{len(errors)} ERROR(S):")
        for e in errors[:50]:
            print("  " + e)
        sys.exit(1)
    print(manifest_report(manifest))
    print("\nOK")


if __name__ == "__main__":
    main()
