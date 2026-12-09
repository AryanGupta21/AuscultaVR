# AuscultaVR

A respiratory auscultation trainer: real ICBHI 2017 lung-sound recordings played at the chest
position they were recorded from, on a 3D patient. CGVR semester project, RVCE CSE
(Aryan Gupta, Anish, Aryaki). Research and educational prototype — not a diagnostic device.

## Status

| Phase | State |
|---|---|
| 0 — Repository and data pipeline | approved |
| 1 — Desktop foundation (scenes, app state, orbit camera) | approved |
| 2 — Data layer and ManifestImporter | approved |
| 3 — Patient, stethoscope, zones, spatial audio | approved |
| 4 — Quiz mode and feedback | approved |
| 5 — Session logging and audio-only baseline | approved |
| 6 — End-to-end study flow | done, awaiting approval |

Current platform: **desktop simulation, no VR headset.**

## Requirements

- macOS or Windows; Python 3.12 and [uv](https://docs.astral.sh/uv/) for the tools.
- Unity 6000.6.6f1 (URP).
- The ICBHI 2017 dataset (not included).

## Repository layout

See `docs/architecture.md`. In short: `tools/` (Python pipeline), `data/` (dataset and outputs,
git-ignored), `unity/AuscultaVR/` (Unity project), `docs/`.

## Setup

```bash
cd tools
uv venv --python 3.12 .venv
uv pip install --python .venv/bin/python -r requirements.txt
```

## Data preparation

1. Download `ICBHI_final_database.zip` from the
   [ICBHI 2017 Challenge](https://bhichallenge.med.auth.gr/ICBHI_2017_Challenge) page and unzip it
   to `data/raw/ICBHI_final_database/`. Optionally put `ICBHI_challenge_train_test.txt` and
   `ICBHI_Challenge_diagnosis.txt` in `data/raw/icbhi_metadata/`.
2. From the repository root:
   ```bash
   tools/.venv/bin/python tools/validate_dataset.py --raw data/raw/ICBHI_final_database --meta data/raw/icbhi_metadata
   tools/.venv/bin/python tools/prepare_clips.py --src data/raw/ICBHI_final_database --out data/processed
   tools/.venv/bin/python tools/build_manifest.py --processed data/processed
   tools/.venv/bin/python tools/validate_dataset.py --manifest data/processed/clips_manifest.json
   tools/.venv/bin/python tools/build_split.py --processed data/processed
   ```
3. Review `data/processed/exclusions.csv` and listen to the clips in `data/processed/clips/`.
4. In Unity: **AuscultaVR → Import Clips from Manifest**. Imported WAVs and clip assets are
   git-ignored; re-run the import after cloning.

Details, mappings and the manifest schema: `docs/dataset-and-audio.md`.

## Unity

1. Open `unity/AuscultaVR` with Unity 6000.6.6f1.
2. Open `Assets/_Project/Scenes/Bootstrap.unity` and press Play. It opens the menu: **Start study
   run** (setup, then pre-test → training → post-test → results), **Free listening (3D trainer)**
   or **Audio-only practice**. Esc pauses; in a run it also offers End run.
3. Controls: hold left mouse on the body to listen, right-drag to orbit, scroll to zoom,
   1/2/3/4 for front/back/patient-left/patient-right, R to reset the view, Z to show or hide zones,
   N for a new patient. Press **A** in free listening to cycle the anatomy views. Use headphones. The side panel starts a session; **Audio-only sessions**
   opens the baseline and the pre-tests and post-tests.
4. Type a participant code such as `P001` to save a session or run, or leave it blank to practise
   (a blank-code study run is a demo run). Session and run files and their format:
   `docs/study-protocol.md`. Check them with:
   ```bash
   tools/.venv/bin/python tools/validate_sessions.py --sessions "$HOME/Library/Application Support/DefaultCompany/AuscultaVR/sessions" --runs "$HOME/Library/Application Support/DefaultCompany/AuscultaVR/runs" --split data/processed/study_split.json
   ```

After a fresh clone, run **AuscultaVR → Import Clips from Manifest**. **AuscultaVR → Build Trainer
Content** regenerates the patient, couch, stethoscope and scene content, then runs **AuscultaVR → Build
Study Flow** (Menu scene, stage runner, pause menu), which can also be run on its own.

## Testing

```bash
tools/.venv/bin/python -m pytest -q tools/tests
```

Unity tests: Window → General → Test Runner (EditMode and PlayMode).

See `docs/testing.md`.

## Limitations

See `docs/dataset-and-audio.md` §8 and `docs/study-protocol.md`.

## Dataset citation

Rocha B.M. et al. (2019) "An open access database for the evaluation of respiratory sound
classification algorithms", *Physiological Measurement* 40 035001.
