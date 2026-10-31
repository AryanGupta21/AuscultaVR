# Dataset and audio

## 1. Provenance and access

- **Dataset:** ICBHI 2017 Respiratory Sound Database (current version, public + private challenge sets).
- **Source:** <https://bhichallenge.med.auth.gr/ICBHI_2017_Challenge> — "freely available for
  research". The site's TLS certificate expired in Nov 2022; downloads were made with certificate
  checking disabled, with the user's approval.
- **Citation (required):** Rocha B.M. et al. (2019) "An open access database for the evaluation of
  respiratory sound classification algorithms", *Physiological Measurement* 40 035001.
- **Not redistributed:** `data/raw/` and `data/processed/` are git-ignored.

Local copy:

| Path | Content |
|---|---|
| `data/raw/ICBHI_final_database/` | 920 `.wav` + 920 `.txt`, plus `filename_format.txt`, `filename_differences.txt`, `script.sh` (not run) |
| `data/raw/icbhi_metadata/` | `ICBHI_challenge_train_test.txt` (official split, per recording), `ICBHI_Challenge_diagnosis.txt` (per subject) |

Verified by `validate_dataset.py --raw`: 920 recordings, 6,898 cycles (both match the published
figures); all mono; 824 at 44.1 kHz, 90 at 4 kHz, 6 at 10 kHz. Every annotation row has 4 columns
with 0/1 flags; no invalid, overlapping, or out-of-range cycle boundaries. This copy is the
corrected-filename version (none of the 91 old names in `filename_differences.txt` exist).

## 2. Annotation interpretation

Documented on the official page and in `filename_format.txt`:

- **File name:** `<patient>_<recording index>_<chest location>_<acquisition mode>_<equipment>`,
  e.g. `154_2b4_Pl_mc_AKGC417L`.
- **Annotation file:** one row per respiratory cycle — start (s), end (s), crackles (1/0),
  wheezes (1/0).

Labels are per **cycle**, not per recording; a recording usually mixes labels.

## 3. Label mapping

| crackles | wheezes | canonical label |
|---|---|---|
| 0 | 0 | `normal` |
| 1 | 0 | `crackle` |
| 0 | 1 | `wheeze` |
| 1 | 1 | `both` |

Any other value, a non-numeric field or a wrong column count rejects that row (listed in
`exclusions.csv`); nothing is repaired or guessed. A clip only contains consecutive cycles that
share one label, so the clip label is that label. The raw flags of every cycle are kept in the
manifest (`source.cycles`), and the validator re-derives the label from them. "normal" means "no
adventitious sound annotated", not a clinical diagnosis.

## 4. Position mapping

| ICBHI code | Canonical id | Name |
|---|---|---|
| `Tc` | `trachea` | Trachea |
| `Al` | `anterior-left` | Anterior chest, left |
| `Ar` | `anterior-right` | Anterior chest, right |
| `Pl` | `posterior-left` | Posterior chest, left |
| `Pr` | `posterior-right` | Posterior chest, right |
| `Ll` | `lateral-left` | Lateral chest, left |
| `Lr` | `lateral-right` | Lateral chest, right |

**Simplification:** ICBHI records only side and surface, not upper/middle/lower lung fields. Each
canonical position is therefore one zone, placed at a conventional auscultation point for that
area. Unknown codes reject the recording.

| Canonical id | Zone on the 3D patient (Phase 3) |
|---|---|
| `trachea` | front of the neck, just above the breastbone |
| `anterior-left` / `-right` | upper front chest, below the middle of the collarbone |
| `posterior-left` / `-right` | upper back, between the shoulder blade and the spine |
| `lateral-left` / `-right` | side of the chest below the armpit, placed slightly back so the arm does not cover it |

Current coordinates, after the patient was replaced: `docs/visual-transformation-plan.md`.

These points are a modelling choice, not recording sites: a clip from `Al` may have been recorded
anywhere on the left front chest.

The mapping lives in one place, `tools/icbhi.py`; Unity zone configuration (Phase 2/3) will refer
to the canonical ids.

## 5. Pipeline

```
data/raw  --prepare_clips.py-->  data/processed/{clips/, selection.json, candidates.csv, exclusions.csv}
          --build_manifest.py--> data/processed/clips_manifest.json  (validated before writing)
          --validate_dataset.py --manifest / --raw--> report
Unity (Phase 2): ManifestImporter reads clips_manifest.json and imports the clips.
```

### Selection (`prepare_clips.py`)

1. Group consecutive same-label cycles (gap ≤ 0.5 s) into windows of 3–10 s, closing at ~6 s.
2. Score each window (heuristic: share of 0–2 kHz energy in 100–2000 Hz, spike ratio, spectral
   flatness). **Heuristic only — clips still need a listening check.**
3. **Exclude** windows where more than 0.1 % of samples are clipped (clipping produces clicks
   that sound like crackles). Single cycles longer than 10 s are excluded. Every exclusion is
   listed with its reason. Noisy but unclipped audio is kept.
4. Pick 2 clips per position × label: scarcest cells first; AKG C417L preferred (one consistent
   timbre); distinct subjects within a cell; soft cap of 3 clips per subject overall; ties broken
   by recording name and start time (deterministic).

### Processing (each step recorded per clip in `processing`)

| Step | Default | Why |
|---|---|---|
| DC offset removal | on | Removes constant offset; no audible content change |
| Band-pass | **off** (`--band-pass LOW HIGH` to enable) | Fixed filtering could remove crackle/wheeze content |
| Resample | 16 kHz (soxr high quality via librosa) | One rate for Unity; above the 2 kHz band that matters |
| Loudness | RMS to −24 dBFS, gain capped at +20 dB, peak ceiling −1 dBFS | Even playback level without boosting noise without limit |
| Fades | 30 ms in/out | Avoid clicks at cut points |
| Format | mono, 16-bit PCM WAV | |

No denoising, smoothing or compression is applied.

## 6. Manifest schema (version 1) — `clips_manifest.json`

Top level:

| Field | Required | Description |
|---|---|---|
| `schema_version` | yes | `1` |
| `labels` | yes | exactly `["normal","crackle","wheeze","both"]` |
| `positions` | yes | list of `{id, icbhi_code, name}` — must match the table above |
| `clips` | yes | list of clip entries, sorted by `id` |
| `dataset` | no | name, url, citation |
| `pipeline` | no | tool name and every parameter used |
| `audio_root` | no | folder of the WAVs relative to the manifest (default `clips`) |

Clip entry:

| Field | Required | Description |
|---|---|---|
| `id` | yes | `icbhi-<subject>-<recording index>-<location>-<start ms>`; label-free so names never reveal the answer |
| `file` | yes | bare file name under `audio_root` |
| `label` | yes | canonical label |
| `position` | yes | canonical position id |
| `subject_id` | yes | ICBHI patient number |
| `source_recording_id` | yes | original recording stem (traceability) |
| `source.start_s`, `source.end_s` | yes | window boundaries in the original recording |
| `source.cycles[]` | yes | original rows: `start_s`, `end_s`, `crackles`, `wheezes` |
| `audio.sample_rate`, `audio.duration_s` | yes | measured from the processed WAV |
| `source.icbhi_location`, `source.device`, `source.acquisition_mode` | no | from the file name |
| `audio.channels`, `audio.source_sample_rate` | no | |
| `processing` | no | per-step record (see above) |
| `quality` | no | heuristic score and its metrics |

The manifest has no timestamps or absolute paths; two runs on the same input produce
byte-identical files.

## 7. Current output (real dataset)

- 2,692 candidate windows; 895 excluded for clipping, 2 overlong cycles excluded; 1,797 eligible.
- **55 clips**: 2 per position × label, except trachea × both (1 — only one subject has a usable
  window). All AKG C417L, 22 subjects, all resampled from 44.1 kHz.
- 2 clips hit the +20 dB gain cap; 3 were peak-limited (so they play quieter than −24 dBFS).
- Coverage: 5,920 of 6,898 cycles fall inside some candidate window; the rest are in runs
  shorter than 3 s or broken by label changes or gaps.

## 8. Known limitations

- **Device confound:** AKG C417L made 646/920 recordings and 83 % of crackle cycles; other devices
  are mostly normal. Restricting to one device avoids timbre giving away the label, but limits
  variety.
- **Subject concentration:** the top 5 subjects hold 41 % of crackle and 54 % of "both" cycles.
- **Diagnoses:** 64 of 126 subjects have COPD.
- **Official split:** per recording, and *not* fully subject-disjoint — subjects 156 and 218
  appear in both train and test. The split file also lists one recording under its pre-fix name
  (`226_1b1_Pl_sc_Meditron`, file is `…_LittC2SE`). Any study split must be made per subject.
- **Quality score** is a heuristic; a listening check of every selected clip is still required.
- Labels are taken as the published expert annotation; they are not re-verified here.

## 9. Reproduce

```bash
tools/.venv/bin/python tools/validate_dataset.py --raw data/raw/ICBHI_final_database --meta data/raw/icbhi_metadata
tools/.venv/bin/python tools/prepare_clips.py --src data/raw/ICBHI_final_database --out data/processed
tools/.venv/bin/python tools/build_manifest.py --processed data/processed
tools/.venv/bin/python tools/validate_dataset.py --manifest data/processed/clips_manifest.json
```

Then in Unity: **AuscultaVR → Import Clips from Manifest** (see §10).

## Study groups

`tools/build_split.py` writes `data/processed/study_split.json`, assigning each subject to
`training`, `test_a` or `test_b`. It reads only the manifest, and the same manifest and seed give
the same split. It refuses to write if any group has fewer than 3 clips of a label. The official
ICBHI split is not used, because it is not subject-disjoint. Details: `docs/study-protocol.md`.

## 10. Unity import (Phase 2)

`ManifestImporter` (Editor only) reads `data/processed/clips_manifest.json` (path set in
`Assets/_Project/Editor/ManifestImportSettings.asset`, relative to the Unity project). It:

1. Validates the manifest first: schema version 1, the four labels in order, unique position and
   clip ids, bare `.wav` file names that resolve inside `audio_root`, known label and position for
   every clip, no label word in an id or file name, mono, positive sample rate and duration, valid
   source window, and each WAV present. Any error aborts the import and **nothing is written**.
2. Copies changed WAVs to `Assets/_Project/Audio/Clips/` (byte comparison) and sets their import
   settings: force mono, PCM, preserve sample rate (16 kHz), decompress on load, preload.
3. Checks each imported `AudioClip` against the manifest: 1 channel, sample rate, duration
   within ±0.002 s. Mismatches are reported as errors (the entry is still written so it can be
   inspected).
4. Creates or updates one `AuscultationZoneSO` per position (`ScriptableObjects/Zones/Zone_<id>`),
   one `ClipEntry` per clip (`ScriptableObjects/Clips/<clip id>`) and `ScriptableObjects/ClipLibrary`.
   Assets are matched by their id field inside those folders, so re-importing never duplicates.
5. Marks entries whose clip left the manifest as **stale** (kept, excluded from the library) and
   lists WAVs in the clips folder that the manifest no longer names. Nothing is deleted.
6. Prints a summary (created / updated / unchanged / stale, audio copied, every problem with its
   clip id) to a dialog and the Console. **AuscultaVR → Validate Clip Manifest** runs step 1 only.

Batch mode: `unity run unity/AuscultaVR -- -executeMethod AuscultaVR.Editor.ManifestImporter.ImportFromCommandLine`
(exit code 1 on any problem).

Field ownership: see `docs/architecture.md` → Data model. Clip ids are label-free, so asset and
AudioClip names do not reveal the answer.

Git: the imported WAVs and `ClipEntry` assets are derived from ICBHI and are git-ignored; a fresh
clone re-creates them by running the Python pipeline and then the import. Zones, `ClipLibrary`,
session configs and the import settings are committed (they hold authored values or are referenced
by other assets). Until the import is run, the library's clip references are missing.

Current result (2026-10-29): 55 `ClipEntry`, 7 zones, library of 55; every clip mono, 16 kHz,
duration matches; second import: 55 unchanged, 0 copied. 11 MB of PCM audio.
