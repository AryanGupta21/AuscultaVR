"""Cut, select and process ICBHI 2017 lung-sound clips for AuscultaVR.

Pipeline (offline, deterministic):
  1. Parse every recording name and annotation file (see icbhi.py). Anything that cannot be
     interpreted is excluded and listed in exclusions.csv with its reason - never guessed.
  2. Group consecutive cycles with the same label into candidate windows (3-10 s by default).
  3. Score each window with a heuristic quality measure; windows with clipped samples are
     excluded (clipping sounds like crackles) and listed in exclusions.csv.
  4. Select N clips per (position x label) with distinct subjects per cell, preferring one
     recording device so every clip shares the same timbre.
  5. Process the selected windows - DC removal, optional band-pass (off by default), resample,
     loudness normalisation with a gain cap and peak ceiling, short fades - and write 16-bit WAV.

Outputs in --out:
  clips/<id>.wav    processed audio (stale .wav files from earlier runs are removed)
  selection.json    selected clips with provenance and processing record (input to build_manifest.py)
  candidates.csv    every candidate window with its scores and eligibility
  exclusions.csv    every recording, annotation row, cycle or window that was rejected, and why

Usage (from the repo root):
  tools/.venv/bin/python tools/prepare_clips.py --src data/raw/ICBHI_final_database --out data/processed
"""

import argparse
import csv
import json
import os
import sys
from collections import Counter, defaultdict

import librosa
import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfiltfilt

from icbhi import LABELS, POSITIONS, parse_filename, read_annotation

DOWNLOAD_HINT = ("Download ICBHI_final_database.zip from "
                 "https://bhichallenge.med.auth.gr/ICBHI_2017_Challenge and unzip it so the folder "
                 "contains <patient>_<index>_<location>_<mode>_<device>.wav/.txt pairs.")
CLIP_LEVEL = 0.999  # raw samples at or above this magnitude count as clipped
MAX_GAP_S = 0.5     # cycles further apart than this are not joined into one window


def build_windows(cycles, min_dur, target_dur, max_dur, max_gap=MAX_GAP_S):
    """Group consecutive same-label cycles into non-overlapping windows.

    Returns (windows, too_long): windows are lists of cycles lasting at least min_dur; a window
    closes once it reaches target_dur. too_long lists single cycles longer than max_dur.
    """
    windows, too_long, cur = [], [], []

    def flush():
        if cur and cur[-1].end_s - cur[0].start_s >= min_dur:
            windows.append(list(cur))

    for c in cycles:
        if c.end_s - c.start_s > max_dur:
            flush(); cur = []
            too_long.append(c)
            continue
        joinable = (cur and c.label == cur[-1].label and c.start_s - cur[-1].end_s <= max_gap
                    and c.end_s - cur[0].start_s <= max_dur)
        if joinable:
            cur.append(c)
        else:
            flush(); cur = [c]
        if cur[-1].end_s - cur[0].start_s >= target_dur:
            flush(); cur = []
    flush()
    return windows, too_long


def band_pass(y, sr, band):
    lo, hi = band
    sos = butter(4, [lo, min(hi, 0.95 * sr / 2)], btype="bandpass", fs=sr, output="sos")
    return sosfiltfilt(sos, y)


def quality(seg, sr):
    """Heuristic quality score (higher = cleaner) plus the metrics behind it."""
    clipped = float(np.mean(np.abs(seg) >= CLIP_LEVEL))
    y = seg - np.mean(seg)
    spec = np.abs(np.fft.rfft(y)) ** 2
    freqs = np.fft.rfftfreq(len(y), 1 / sr)
    low = spec[freqs <= 2000].sum() + 1e-12
    band_ratio = float(spec[(freqs >= 100) & (freqs <= 2000)].sum() / low)  # low-frequency rumble lowers this

    yb = band_pass(y, sr, (80.0, 1900.0))  # analysis only; output audio is not filtered by default
    frame = max(int(0.05 * sr), 16)
    rms = librosa.feature.rms(y=yb, frame_length=frame, hop_length=frame // 2)[0] + 1e-9
    spike_ratio = float(rms.max() / np.median(rms))  # knocks and bumps raise this
    flatness = float(np.median(librosa.feature.spectral_flatness(y=yb, n_fft=min(1024, len(yb)))))

    score = band_ratio * (1 - flatness) / (1 + np.log(max(spike_ratio, 1.0)))
    return dict(score=round(float(score), 4), clipped_fraction=round(clipped, 5),
                band_ratio=round(band_ratio, 4), spike_ratio=round(spike_ratio, 2),
                flatness=round(flatness, 4))


def clip_id(rec, start_s):
    """Stable, label-free identifier, so file names never reveal the answer."""
    return f"icbhi-{rec.subject_id}-{rec.recording_index}-{rec.location}-{int(round(start_s * 1000)):06d}"


def collect_candidates(src, p):
    cands, exclusions = [], []
    stats = Counter()

    def exclude(level, stem, reason, start=None, end=None):
        exclusions.append(dict(level=level, recording=stem, start_s=start, end_s=end, reason=reason))

    stems = sorted(f[:-4] for f in os.listdir(src) if f.endswith(".wav"))
    for i, stem in enumerate(stems, 1):
        stats["recordings"] += 1
        try:
            rec = parse_filename(stem)
        except ValueError as e:
            exclude("recording", stem, str(e)); continue
        txt = os.path.join(src, stem + ".txt")
        if not os.path.exists(txt):
            exclude("recording", stem, "missing annotation file"); continue
        try:
            audio, sr = sf.read(os.path.join(src, stem + ".wav"), dtype="float64", always_2d=True)
        except Exception as e:  # noqa: BLE001 - any read failure is reported, not fatal
            exclude("recording", stem, f"unreadable audio: {e}"); continue
        if audio.shape[1] != 1:
            exclude("recording", stem, f"expected mono audio, got {audio.shape[1]} channels"); continue
        audio = audio[:, 0]
        cycles, issues = read_annotation(txt, len(audio) / sr)
        for issue in issues:
            exclude("annotation", stem, issue)
        stats["cycles"] += len(cycles)

        windows, too_long = build_windows(cycles, p["min_dur"], p["target_dur"], p["max_dur"])
        for c in too_long:
            exclude("cycle", stem, f"single cycle longer than {p['max_dur']} s", c.start_s, c.end_s)
        for w in windows:
            label = w[0].label
            if label not in p["labels"]:
                continue
            start, end = w[0].start_s, w[-1].end_s
            seg = audio[int(round(start * sr)):int(round(end * sr))]
            q = quality(seg, sr)
            reason = ""
            if q["clipped_fraction"] > p["max_clipped"]:
                reason = f"clipped samples {q['clipped_fraction']:.2%} > {p['max_clipped']:.2%}"
                exclude("window", stem, reason, start, end)
            stats["cycles_in_windows"] += len(w)
            cands.append(dict(rec=rec, label=label, cycles=w, start_s=start, end_s=end,
                              source_sample_rate=sr, eligible=not reason, reason=reason, **q))
        if i % 100 == 0:
            print(f"  scanned {i}/{len(stems)} recordings")
    return cands, exclusions, stats


def select(cands, p):
    """Greedy balanced pick: scarcest cells first; preferred device, then score, then a stable tie-break."""
    cells = defaultdict(list)
    for c in cands:
        if c["eligible"]:
            cells[(c["rec"].position, c["label"])].append(c)
    subject_use = Counter()
    chosen, short = [], []
    for key in sorted(cells, key=lambda k: (len(cells[k]), k)):
        pool = sorted(cells[key], key=lambda c: (c["rec"].device != p["prefer_device"], -c["score"],
                                                 c["rec"].stem, c["start_s"]))
        picked, seen = [], set()
        for relax in (False, True):  # second pass lifts the per-subject cap if a cell runs short
            for c in pool:
                if len(picked) >= p["per_cell"]:
                    break
                if any(c is x for x in picked) or c["rec"].subject_id in seen:
                    continue
                if not relax and subject_use[c["rec"].subject_id] >= p["max_per_subject"]:
                    continue
                picked.append(c); seen.add(c["rec"].subject_id); subject_use[c["rec"].subject_id] += 1
        if len(picked) < p["per_cell"]:
            short.append((key, len(picked)))
        chosen.extend(picked)
    return chosen, short


def render(c, src, out_path, p):
    """Process one window and write it. Returns the processing record stored in the manifest."""
    sr = c["source_sample_rate"]
    with sf.SoundFile(os.path.join(src, c["rec"].stem + ".wav")) as f:
        f.seek(int(round(c["start_s"] * sr)))
        y = f.read(int(round(c["end_s"] * sr)) - int(round(c["start_s"] * sr)), dtype="float64")
    y = y - np.mean(y)
    if p["band_pass"]:
        y = band_pass(y, sr, p["band_pass"])
    if sr != p["sample_rate"]:
        y = librosa.resample(y, orig_sr=sr, target_sr=p["sample_rate"])

    rms = float(np.sqrt(np.mean(y ** 2))) + 1e-12
    wanted_gain_db = p["target_rms_dbfs"] - 20 * np.log10(rms)
    gain_capped = wanted_gain_db > p["max_gain_db"]
    gain_db = min(wanted_gain_db, p["max_gain_db"])
    y = y * 10 ** (gain_db / 20)
    ceil = 10 ** (p["peak_ceiling_dbfs"] / 20)
    peak = float(np.max(np.abs(y)))
    peak_limited = peak > ceil
    if peak_limited:
        y *= ceil / peak
        gain_db += 20 * np.log10(ceil / peak)

    n = min(int(p["fade_s"] * p["sample_rate"]), len(y) // 2)
    if n:
        ramp = np.linspace(0.0, 1.0, n)
        y[:n] *= ramp
        y[-n:] *= ramp[::-1]
    sf.write(out_path, y.astype(np.float32), p["sample_rate"], subtype="PCM_16")
    return dict(dc_removed=True, band_pass_hz=list(p["band_pass"]) if p["band_pass"] else None,
                resampled_from=sr if sr != p["sample_rate"] else None, gain_db=round(float(gain_db), 2),
                gain_capped=bool(gain_capped), peak_limited=bool(peak_limited),
                fade_s=p["fade_s"])


def parse_args(argv):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--src", required=True, help="folder with ICBHI .wav/.txt pairs")
    ap.add_argument("--out", required=True, help="output folder")
    ap.add_argument("--per-cell", type=int, default=2, help="clips per position x label")
    ap.add_argument("--labels", nargs="+", default=list(LABELS), choices=LABELS)
    ap.add_argument("--prefer-device", default="AKGC417L", help="device picked first in every cell")
    ap.add_argument("--max-per-subject", type=int, default=3, help="soft cap on clips from one subject")
    ap.add_argument("--max-clipped", type=float, default=0.001, help="max fraction of clipped samples")
    ap.add_argument("--min-dur", type=float, default=3.0)
    ap.add_argument("--target-dur", type=float, default=6.0)
    ap.add_argument("--max-dur", type=float, default=10.0)
    ap.add_argument("--sample-rate", type=int, default=16000)
    ap.add_argument("--target-rms-dbfs", type=float, default=-24.0)
    ap.add_argument("--max-gain-db", type=float, default=20.0, help="cap so quiet clips' noise is not boosted without limit")
    ap.add_argument("--peak-ceiling-dbfs", type=float, default=-1.0)
    ap.add_argument("--fade-s", type=float, default=0.03)
    ap.add_argument("--band-pass", type=float, nargs=2, metavar=("LOW_HZ", "HIGH_HZ"), default=None,
                    help="optional band-pass on the output audio (off by default)")
    return ap.parse_args(argv)


def main(argv=None):
    args = parse_args(argv)
    if not os.path.isdir(args.src):
        sys.exit(f"error: source folder not found: {args.src}\n{DOWNLOAD_HINT}")
    if not any(f.endswith(".wav") for f in os.listdir(args.src)):
        sys.exit(f"error: no .wav files in {args.src}\n{DOWNLOAD_HINT}")

    p = dict(per_cell=args.per_cell, labels=list(args.labels), prefer_device=args.prefer_device,
             max_per_subject=args.max_per_subject, max_clipped=args.max_clipped, min_dur=args.min_dur,
             target_dur=args.target_dur, max_dur=args.max_dur, sample_rate=args.sample_rate,
             target_rms_dbfs=args.target_rms_dbfs, max_gain_db=args.max_gain_db,
             peak_ceiling_dbfs=args.peak_ceiling_dbfs, fade_s=args.fade_s,
             band_pass=tuple(args.band_pass) if args.band_pass else None)

    print("Scanning recordings...")
    cands, exclusions, stats = collect_candidates(args.src, p)
    chosen, short = select(cands, p)

    clip_dir = os.path.join(args.out, "clips")
    os.makedirs(clip_dir, exist_ok=True)
    records = []
    for c in chosen:
        rec = c["rec"]
        cid = clip_id(rec, c["start_s"])
        processing = render(c, args.src, os.path.join(clip_dir, cid + ".wav"), p)
        records.append(dict(
            id=cid, file=cid + ".wav", label=c["label"], position=rec.position,
            subject_id=rec.subject_id, source_recording_id=rec.stem,
            source=dict(icbhi_location=rec.location, device=rec.device, acquisition_mode=rec.acquisition_mode,
                        start_s=round(c["start_s"], 3), end_s=round(c["end_s"], 3),
                        cycles=[dict(start_s=x.start_s, end_s=x.end_s, crackles=x.crackles, wheezes=x.wheezes)
                                for x in c["cycles"]]),
            source_sample_rate=c["source_sample_rate"], processing=processing,
            quality={k: c[k] for k in ("score", "clipped_fraction", "band_ratio", "spike_ratio", "flatness")}))
    records.sort(key=lambda r: r["id"])

    wanted = {r["file"] for r in records}
    stale = [f for f in os.listdir(clip_dir) if f.endswith(".wav") and f not in wanted]
    for f in stale:
        os.remove(os.path.join(clip_dir, f))

    params = {k: (list(v) if isinstance(v, tuple) else v) for k, v in p.items()}
    with open(os.path.join(args.out, "selection.json"), "w") as f:
        json.dump(dict(pipeline=dict(tool="prepare_clips.py", params=params), clips=records), f, indent=2)
        f.write("\n")

    with open(os.path.join(args.out, "exclusions.csv"), "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=["level", "recording", "start_s", "end_s", "reason"])
        w.writeheader(); w.writerows(exclusions)

    chosen_ids = {id(c) for c in chosen}
    fields = ["selected", "eligible", "recording", "subject_id", "position", "label", "device", "start_s",
              "end_s", "cycles", "source_sample_rate", "score", "clipped_fraction", "band_ratio",
              "spike_ratio", "flatness", "reason"]
    with open(os.path.join(args.out, "candidates.csv"), "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=fields)
        w.writeheader()
        for c in sorted(cands, key=lambda c: (c["rec"].position, c["label"], -c["score"], c["rec"].stem, c["start_s"])):
            w.writerow(dict(selected=int(id(c) in chosen_ids), eligible=int(c["eligible"]), recording=c["rec"].stem,
                            subject_id=c["rec"].subject_id, position=c["rec"].position, label=c["label"],
                            device=c["rec"].device, start_s=c["start_s"], end_s=c["end_s"], cycles=len(c["cycles"]),
                            source_sample_rate=c["source_sample_rate"], score=c["score"],
                            clipped_fraction=c["clipped_fraction"], band_ratio=c["band_ratio"],
                            spike_ratio=c["spike_ratio"], flatness=c["flatness"], reason=c["reason"]))

    by_level = Counter(e["level"] for e in exclusions)
    print(f"\nrecordings scanned: {stats['recordings']}, valid cycles: {stats['cycles']}, "
          f"cycles inside candidate windows: {stats['cycles_in_windows']}")
    print(f"candidate windows: {len(cands)}, eligible: {sum(c['eligible'] for c in cands)}")
    print("exclusions:", dict(by_level) or "none", "(see exclusions.csv)")
    for key, n in short:
        print(f"  warning: {key[0]} x {key[1]} has only {n} usable clip(s)")
    if stale:
        print(f"removed {len(stale)} stale clip(s) from {clip_dir}")
    table = Counter((r["position"], r["label"]) for r in records)
    print(f"\nselected {len(records)} clips (position x label):")
    print(f"{'':16}" + "".join(f"{k:>9}" for k in p["labels"]))
    for pid, _ in POSITIONS.values():
        print(f"{pid:16}" + "".join(f"{table[(pid, k)]:>9}" for k in p["labels"]))
    print("devices:", dict(Counter(r["source"]["device"] for r in records)),
          "| subjects:", len({r["subject_id"] for r in records}))
    print("\nNext: tools/.venv/bin/python tools/build_manifest.py")


if __name__ == "__main__":
    main()
