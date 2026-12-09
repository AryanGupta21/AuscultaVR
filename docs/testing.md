# Testing

## Environment

- macOS (Apple Silicon), Python 3.12.15 in `tools/.venv` (versions pinned in `tools/requirements.txt`).
- Unity 6000.6.6f1 with Test Framework 1.8.0.
- No VR headset, no Android SDK — desktop only for now.

## Python tools

```bash
tools/.venv/bin/python -m pytest -q tools/tests
```

All tests use synthetic fixtures generated in `tools/tests/conftest.py` (tones + noise, subject ids
9xx, never real ICBHI data). Coverage:

| File | What it checks |
|---|---|
| `test_icbhi.py` | label mapping (4 valid + invalid flags), file-name parsing and rejection, annotation rows: column count, non-numeric, invalid flags, end ≤ start, negative start, past audio end, overlap |
| `test_prepare_clips.py` | cycle windowing (target, label change, gaps, overlong cycles), selection result, per-subject cap, every exclusion reported, WAV format (mono, 16 kHz, PCM_16, duration, peak ceiling, label-free names), resampling record, stale-file removal, missing/empty source folder messages |
| `test_manifest.py` | valid manifest, byte-identical rebuild, each missing required field, wrong schema version, invalid label/position, duplicate id, label in id, path in file name, invalid boundaries, cycle-label mismatch, untraceable source, subject mismatch, duration mismatch, unknown position entry, overlapping windows, missing WAV, build refuses to write on errors, missing `selection.json` message |
| `test_study_tools.py` | split keeps subjects whole, reproducible, rejects thin groups; session validator catches bad labels, duplicates, missing end rows, subjects outside the pool, invalid codes |
| `test_validate_raw.py` | raw-folder problems reported, non-zero exit, missing folder / manifest messages |

## Phase 0 acceptance results (2026-10-28)

| Check | Status | Evidence |
|---|---|---|
| Syntax / imports | PASS | all modules import and run under pytest |
| Automated tests | PASS | `pytest -q tools/tests` → 67 passed |
| Synthetic fixtures → manifest | PASS | `test_manifest_is_valid`, `test_manifest_is_reproducible` |
| Real dataset → manifest | PASS | 55 clips; `validate_dataset.py --manifest` → OK |
| Raw dataset check | PASS | 920 / 6,898 match published; `--raw --meta` → OK (one split-file name note) |
| Reproducibility (real data) | PASS | second full run into a scratch folder: manifest and all 55 WAVs byte-identical |
| Raw data unchanged | PASS | SHA-256 of all 1,843 raw files identical before and after |
| Listening check of clips | NOT VERIFIED | needs a person |

## Unity

Test assemblies live in `unity/AuscultaVR/Assets/Tests/EditMode` and `.../PlayMode` (Unity only
compiles tests under `Assets/`). Run from Window → General → Test Runner, or with the Editor
closed: `unity test unity/AuscultaVR --mode EditMode` (and `--mode PlayMode`).

| Assembly | Tests |
|---|---|
| EditMode (165) | `AppStateTests` — start state, valid path, rejected transitions, event only on success, asset reset; `OrbitCameraMathTests` — offsets for yaw 0/90/180 and pitch 90, offset length, clamps, yaw wrap, preset yaws; `SceneCatalogTests` — catalog scenes in build settings, Bootstrap first; `ClipLabelTests` — round trip, manifest order, unknown strings rejected; `ManifestValidatorTests` — valid manifest, null, schema version, label list, unknown label/position, duplicate id, non-bare file names, `audio_root` with a path, label word in id, stereo / missing audio block, bad source window, missing WAV, position without clips (warning), parsing manifest-shaped JSON with extra fields; `ManifestImporterTests` — runs the real importer on synthetic WAVs in `Temp/` and a temporary `Assets/_ImporterTestTemp` folder (both removed): creates clips/zones/library and saves them to disk, re-import creates nothing, authored fields survive an update, dropped clip becomes stale and recovers, invalid manifest or missing WAV writes nothing, missing manifest message, duration mismatch reported, audio import settings, duplicate ids abort; `ClipLibraryTests` — zone/label queries, excluded and stale clips unusable, missing audio invalid, lookups, `SessionConfig` validation; `ZoneContactTrackerTests` — settle, sweep, exit, A→B, re-entry grace, overlap; `SeededClipSelectorTests` — reproducible order, shuffled coverage, no immediate repeat, per-zone independence, empty and shrinking pools; `TrainerContentTests` — layer matrix, one trigger per zone asset, no overlapping zones, tip is a kinematic trigger child; `QuizLogicTests` — per-label scoring, answering without listening, repeated submit and next, finishing, play limit, label balance, seed, no repeated clips or subjects, position spread, short and empty pools; `StudyLoggingTests` — code format, CSV escaping, file contents, no overwriting, rows flushed, unwritable folder; `StudyContentTests` — real pools share no subject, each session's pool and feedback rule, pools can fill a balanced round, tests audio-only, training conditions differ only in presentation; importer pool tests; `StudyRunTests` — stages only in order, no skipping or retaking, stopped stage counted and retaken, ended run starts nothing until resumed, demo run, restore and gaps, the session for every condition and order, only 3D training uses the Trainer scene, plan asset matches its slots and reports a wrong session, run file round trip, resume and open stage, newest run per code, other files rejected, CSV read undoes write, level-check tone at −24 dBFS |
| PlayMode (61) | `BootstrapFlowTests` — Bootstrap loads the Menu and state reaches Ready; Trainer has exactly one AudioListener, on the orbit camera; `TrainerRigTests` — real physics with synthetic clips: settle, 3D settings and position, fade-out, zone switch, rapid transitions, empty zone, sticky clip and new patient, excluded/stale clips, one feedback pulse per contact, disabling the tip; `TrainerSceneTests` — real scene and clips: every zone reachable from its preset view, every zone plays its own clip, simulated mouse places and lifts the chest-piece, tubing follows it and returns to rest, a press over the panel does not place it, panel drives a round and hides the answer; `QuizFlowTests` — full scored round, only the target zone sounds, single play without loop, replay limit, lifting early still counts, answering without listening, one play when starting on the target, submit stops playback, cancel and disable clean up; `SessionFlowTests` — both conditions write comparable files, flat audio with the same limit, cancelled sessions, practice saves nothing, bad code refused, pool respected, audio-only scene hides position; stethoscope works after visiting the audio-only scene; `AnatomyVisibilityTests` — internals hidden at start, open only in free listening, close when a session starts, cannot open during one, contact highlights only the mapped lobe and clears, waveform hidden for unanswered questions, audio-only scene has neither; a looping clip keeps playing; `StudyRunFlowTests` — saved audio-only and 3D runs through the real Menu, Trainer and audio-only scenes, with run file, session files and results screen agreeing; demo run trains in the Trainer scene with no free listening and saves nothing; End run from the pause menu, then resume at the stopped part; an interrupted part marked on resume; the Trainer scene refuses a part that belongs elsewhere; pause outside a run returns to the menu |

## Phase 1 acceptance results (2026-10-28)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | Unity 6000.6.6f1: no errors or warnings in the console after refresh |
| EditMode tests | PASS | 22/22 (run through the Unity MCP test runner) |
| PlayMode tests | PASS | 2/2 — first run failed (Bootstrap references not saved), fixed, re-run passed |
| Play from Bootstrap (Editor) | PASS | entered Play mode via MCP: active scene became `Trainer`, no console messages, camera screenshot shows the placeholder |
| View preset logic | PASS | `SetPreset(Back)` moved the camera behind the target (0, 2.02, −1.43); camera stayed still for 9 s with no input |
| Mouse / keyboard controls | NOT VERIFIED | real input needs a person — see the manual checklist |
| No XR / network packages | PASS | `Packages/manifest.json` has no XR or OpenXR packages |
| Hardware | NOT APPLICABLE | desktop only |

## Phase 2 acceptance results (2026-10-29)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | no console errors or warnings after refresh |
| EditMode tests | PASS | 63/63 (first run 59/63: new zone assets lost their data — fixed, see below) |
| PlayMode tests | PASS | 2/2 |
| Python tests | PASS | 67 passed (no Python changes) |
| Real import | PASS | 55 `ClipEntry`, 7 zones, library of 55; all valid and usable; every AudioClip mono, 16 kHz, duration within ±0.002 s |
| Re-import, no duplicates | PASS | second import: 0 created, 55 + 7 unchanged, 0 audio copied |
| Assets match manifest (independent) | PASS | Python read the saved `.asset`/`.meta` files: label, zone, audio file and subject match for 55/55; all 55 WAV copies byte-identical to `data/processed/clips` |
| Invalid metadata diagnostics | PASS (automated) | validator and importer tests; manual check is in the acceptance checklist |
| Menu items / Inspector view | NOT VERIFIED | needs a person |

Bug found by the tests: a new asset was created on disk empty and filled afterwards; a reimport
before `SaveAssets` reloaded it from the empty file, so zones were saved with blank ids and a
re-import duplicated one. New assets are now filled before `CreateAsset`, and the tests read the
saved files.

## Phase 3 acceptance results (2026-10-31)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | no console errors after refresh |
| EditMode tests | PASS | 88/88 (one test used a time exactly on a float boundary; the test was corrected) |
| PlayMode tests | PASS | 15/15 |
| Python tests | PASS | 67 passed (no Python changes) |
| Play from Bootstrap (Editor) | PASS | entered Play mode via MCP with the mouse driver disabled and the stethoscope placed by script on `anterior-right`: label "Anterior chest, right", one source playing an `Ar` clip at the zone, volume 1, no console messages |
| Mouse placement | PASS (synthetic) | `MouseDriverPlacesTheChestPieceOnTheBody` uses an Input System mouse device, not a real mouse |
| Builder can be re-run | PASS | two runs in a row leave 7 zones and one patient (first version duplicated the patient; fixed) |
| Real mouse, what it sounds like, gamepad rumble | NOT VERIFIED | needs a person |
| Hardware | NOT APPLICABLE | desktop only |

## Phase 4 acceptance results (2026-10-31)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | no console errors after refresh |
| EditMode tests | PASS | 103/103 |
| PlayMode tests | PASS | 27/27 (after the play-count change) |
| Python tests | PASS | 67 passed (no Python changes) |
| Live question (Editor) | PASS, before the play-count change | Play from Bootstrap via MCP, stethoscope placed by script: one 3.2 s clip played once, one ring shown. The new rule is covered by PlayMode tests only |
| Live full round (Editor) | PARTIAL, before the play-count change | real panel buttons via `onClick.Invoke`; the other 11 plays were injected to save time. 8 of 12 as expected, 3 per label, repeated submits ignored |
| Real clicks, listening, usability | NOT VERIFIED | needs a person |
| Hardware | NOT APPLICABLE | desktop only |

Mouse tests use their own device and ignore Editor focus, because the Editor drops device input
while unfocused; they assert the press arrived so they cannot pass without testing anything. Real
pointers are disabled during those tests: a moved mouse would otherwise take over the pointer action.

## Phase 5 acceptance results (2026-10-31)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | no console errors after refresh |
| EditMode tests | PASS | 142/142 |
| PlayMode tests | PASS | 34/34, three runs in a row. An earlier run failed once on mouse placement (see below) |
| Python tests | PASS | 94 passed |
| Real split | PASS | 22 subjects, no overlap, at least 4 clips per label and all 7 positions in each group |
| Live sessions (Editor) | PASS | via MCP, real panels with clicks by script, code P900: 3D training 16 answers, then the switch button, then audio-only pre-test 12 answers; all-Crackle scored 4 of 16 as expected; no feedback or score in the pre-test |
| Files validated | PASS | `validate_sessions.py` on both real files: 0 problems; subjects inside their pools, positions blank only in audio-only |
| Real clicks, typing the code, listening | NOT VERIFIED | needs a person |
| Hardware | NOT APPLICABLE | desktop only |

The intermittent failure did not recur after real pointers were disabled during the tests, and the
real mouse is the likely cause but was not proven. A new test covers returning from the audio-only
scene, which was the other suspect.

**Resolved 2026-11-01.** The failure came back, and diagnostics showed the `Point` action reading the
real mouse: a Vector2 action follows the largest value among its bound devices, and a disabled mouse
keeps its last position. Results therefore depended on where the cursor was. It is a test fault: the
app has one mouse. Clearing the position and limiting the input asset's devices did not work; scene
tests now remove real pointers for each test and add them back afterwards. `AnatomyVisibilityTests`
needed the same, because a real cursor resting over a zone counted as hovering it.

## Visual transformation results (2026-10-31)

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | no compile errors |
| EditMode tests | PASS | 142/142 |
| PlayMode tests | PASS | 43/43, final run |
| Python tests | PASS | 94 passed |
| Dataset unchanged | PASS | SHA-256 of manifest, split and all 55 WAVs match the baseline |
| Research code unchanged | PASS | no git differences in `tools/`, Quiz, Study, pools, session configs or zone assets since `99c60d6` |
| Live scene (Editor) | PASS | Play from Bootstrap via MCP, stethoscope placed by script: reveal, highlight, caption and waveform seen in screenshots from front and back |
| No network code | PASS | no web classes or URLs in runtime scripts |
| Real mouse and hearing | NOT VERIFIED | needs a person |
| Each zone on the new body | NOT VERIFIED | needs a person; automated reach and clip checks pass |
| Medical review of anatomy | NOT DONE | needs a clinician or the guide |
| Frame rate | NOT VERIFIED | the Editor throttled while unfocused |

Live checks found three bugs the tests had missed: a clip could end on its first frame, the lung
material lost its emission keyword, and a highlight threw errors when the scene unloaded. All are
fixed; the first and third have tests, and the second was removed in favour of a colour tint.

## Visual refinement results (2026-10-31)

| Check | Status | Evidence |
|---|---|---|
| EditMode tests | PASS | 142/142 |
| PlayMode tests | PASS | 49/49; new: control guide hides anatomy in sessions, plain markers in sessions, completed state, panel inside the window, patient centred left of the panel, every zone reachable through the real camera |
| Python tests and manifest validator | PASS | 94 passed; `validate_dataset.py` OK |
| Dataset unchanged | PASS | SHA-256 matches the baseline |
| Research code unchanged | PASS | no git differences in `tools/`, Quiz, Study, pools, session configs or zone assets since `99c60d6` |
| Patient on couch | PASS | lowest seat point 6 mm into the cushion |
| Skeleton inside body | PASS | shoulder blade 2 cm inside the back skin, after a poke-through was seen and fixed |
| Framing | PASS | head to seat about 70% of viewport height at the start view (screenshots) |
| Panel at other sizes | PASS | seen at 800x600 and 1920x1080 in Play mode; other sizes rely on Expand scaling |
| Reveal off in sessions | PASS | automated, and A pressed by script mid-session had no effect |
| Audio-only scene | PASS | no patient, reveal 0, panel inside the window |
| Real mouse, hearing, each zone | NOT VERIFIED | needs a person |
| Medical review | NOT DONE | |
| Frame rate | NOT VERIFIED | |

## Milestone 9 validation (2026-11-06)

See `docs/validation-report.md`: EditMode 146/146, PlayMode 54/54 twice, Python 97/97, data hashes unchanged, restrictions checked live in Play mode. Real mouse, listening, medical review and a built player are not verified.

## Phase 6 acceptance results (2026-11-30 to 2026-12-10)

Approved by the user on 2026-12-10. The manual check below had not been done by hand at approval.

| Check | Status | Evidence |
|---|---|---|
| Compilation | PASS | headless batch build and the open Editor: no errors, no warnings from project code |
| EditMode tests | PASS | 165/165, headless and in the Editor (19 new in `StudyRunTests`) |
| PlayMode tests | PASS | 61/61 headless twice and in the Editor (7 new in `StudyRunFlowTests`) |
| Python tests | PASS | 112/112 (`--runs` checks added to `validate_sessions.py`, 15 new tests) |
| Real run files validated | PASS | `StudyRunFlowTests` run in the Editor with `AUSCULTAVR_KEEP_RUN_FILES` set; `validate_sessions.py --runs` on the saved audio-only run, saved 3D run and the ended-then-resumed run: 0 problems each. Files were in a scratch folder, not the app's data folder |
| Scene changes | PASS | `StudyFlowBuilder` only added `StudyFlow` objects to Trainer and AudioOnlyBaseline: object names before and after compared, none removed, prefab overrides unchanged |
| Live Play mode (via MCP) | PASS | a demo run from Bootstrap: home, setup, Part 1, pre-test without a cancel button, pause (audio paused, stethoscope and camera disabled, restored on resume), training in the 3D scene with only the target ring and no anatomy or dashboard, Part 3 with the training score, results. No console errors. Screenshots in `docs/screenshots/phase6/` |
| Data folder | PASS | no session or run files written on this Mac by these checks |
| Real mouse and keyboard, listening, tone level | NOT VERIFIED | needs a person (checklist below) |
| Built player, offline | NOT VERIFIED | no player built |
| Hardware | NOT APPLICABLE | desktop only (D1) |

Not changed: scoring, the three-play limit, the session CSV columns, clip groups, labels, anatomy
rules (D12). `QuizController` gained `StartSession(SessionConfig, code)` and `SessionEnded`;
`QuizPanel` gained `CancelAllowed`; the controls list shows Esc.

### Manual check for Phase 6

Use a dummy code such as `P900` and delete its files afterwards: no participant data before ethics
approval. Files: `~/Library/Application Support/DefaultCompany/AuscultaVR/sessions` and `.../runs`.

1. Open `Bootstrap.unity`, press Play. The home screen shows four buttons.
2. **Start study run**. With no condition or order chosen, Start run is dim. Type `P900`, choose
   **3D trainer** and **Set A, then set B**. Press **Play level-check tone**, set a comfortable
   volume, press it again to stop.
3. **Start run** → Part 1. **Begin**: 12 questions, a Play button, no cancel button, no feedback.
   Press Play and listen; answer all.
4. Part 2 shows "Listening test complete" and the 3D instructions. **Begin**: the 3D patient with
   only the asked ring. Hold the left mouse button on the ring: the sound plays. Press **Esc**: the
   sound stops and the stethoscope and camera do not respond; **Resume** carries on.
5. Midway, Esc → **End run** → confirm. The home screen says how to resume.
6. **Start study run**, type `P900`: it offers **Resume at Training**. Resume; Part 2 says it starts
   again. Finish training: Part 3 shows the training score by label. Finish the post-test.
7. Results show both test scores and the training score.
8. Run the validator from the repo root:
   `tools/.venv/bin/python tools/validate_sessions.py --sessions "$HOME/Library/Application Support/DefaultCompany/AuscultaVR/sessions" --runs "$HOME/Library/Application Support/DefaultCompany/AuscultaVR/runs" --split data/processed/study_split.json`
   Expect 0 problems. Then delete the `P900` files.
9. From the home screen, **Free listening** and **Audio-only practice** work as before; Esc →
   **Back to menu** returns home.

