# Milestone 9 validation report

Date: 2026-11-06. Branch `visual-transformation` at `79334e3` (final polish), Unity 6000.6.6f1 Editor on macOS.
Everything below was run in the Editor through the MCP bridge or in a shell. Nothing here was checked by
a person with a real mouse, by listening, or on a built player.

## Automated tests

| Check | Result | Evidence |
|---|---|---|
| Unity EditMode | PASS, 146 of 146 | Test Runner via MCP |
| Unity PlayMode | PASS, 54 of 54, twice in a row | Test Runner via MCP |
| Python | PASS, 97 of 97 | `tools/.venv/bin/python -m pytest -q tools/tests` |
| Console during the live checks below | No errors or warnings | `read_console` |

## Data and research files

| Check | Result | Evidence |
|---|---|---|
| 55 processed clips | Unchanged | Aggregate SHA-256 of all WAVs `f909135a4eca0e0a…`, same as the baseline recorded before the visual work |
| `clips_manifest.json` | Unchanged | `eb9402ae722724b2…` |
| `study_split.json` | Unchanged and reproducible | `5cdf8184b6c95219…`; rebuilt from the manifest into a scratch folder with `build_split.py`, same hash |
| Manifest validator | PASS | `validate_dataset.py --manifest`: 55 clips, 22 subjects, 2 per position and label (trachea × both 1), all AKG C417L |
| Raw ICBHI files | Not modified | Newest files are the downloads of 2026-10-28 |
| Zone, pool, session and clip-library assets | Unchanged since `main` | `git diff 99c60d6` empty for `ScriptableObjects/Zones`, `Pools`, `SessionConfigs`, `ClipLibrary.asset` |
| Study, quiz and data scripts; validators and pipeline tools | Unchanged since `main` | `git diff 99c60d6` empty, except the new `AnatomyMappingSO` |
| `ZoneAudioPlayer` | One fix since `main` | Clip-end detection (`e38e3b5`, already pushed); playback settings otherwise unchanged |
| Session logs on this Mac | None | `sessions` folder empty; the live check used a practice session, which saves nothing |

## Seven zones

All seven zone triggers are in the Trainer scene on the `AuscultationZone` layer, each linked to its
original zone asset with the original id and name: `trachea`, `anterior-left`, `anterior-right`,
`posterior-left`, `posterior-right`, `lateral-left`, `lateral-right`. Only their positions moved, to
fit the new patient. PlayMode tests reach every zone from its preset view and play each zone's own
clip.

## Study restrictions (D12), checked live in Play mode

| Check | Result |
|---|---|
| Free listening: anatomy allowed | Rib-cage view opened (screenshot `final-anatomy.png`) |
| Training (3D) started from the panel | Anatomy closed (`View=Body`, `Allowed=False`), pressing A did nothing, waveform hidden, dashboard panels and feature bar hidden, only the target landmark shown, instructions list without A, Z and N (`final-training.png`) |
| Audio-only scene | No 3D objects, two flat voices (`spatialBlend 0`), one listener (`final-audio-only.png`) |
| Pre-tests and post-tests | Audio-only only; covered by `SessionFlowTests` and `AnatomyVisibilityTests` |

## Audio-only baseline scene

The audio settings match `main`. Its panel was restyled on 2026-10-31 in `cfc3cd6` (first visual
milestone: navy buttons, font and button sizes). Since then the scene has changed only in internal
ids, plus a `minDistance` value that went to 1.25 and back to 1 (it has no effect on 2D audio).

## Offline

- No network calls in project code: no `UnityWebRequest`, `System.Net`, sockets or URLs in `Assets/_Project/Scripts`.
- Unity services and analytics are disabled in `UnityConnectSettings`.
- Packages with runtime code: glTFast (used only by Editor import here, but its runtime assembly would
  ship and contains download code that the app never calls) and MCP for Unity's small runtime assembly
  (no networking code found). The Editor-only bridge does not ship.
- Not tested: running a built player with the network off. No player build was made.

## Project settings changed during the visual work

`QualitySettings.antiAliasing` 0 → 4, a URP settings folder path, and the glTFast package (approved
for the patient import). No input, physics-layer, audio or build-scene changes since Phase 5.

## Not verified (needs a person)

1. Real mouse and keyboard: place, drag, hover, orbit, zoom, keys 1-5, R, A, Z, N.
2. Hearing: each zone's clip, the spatial change while orbiting, the three-play limit, fades.
3. Live hand, sleeve and tubing while dragging across the chest.
4. A full Training (3D) round and an audio-only test round with a participant code, then
   `tools/validate_sessions.py` on the files. Use a dummy code and delete the files afterwards, since
   no participant data may be collected before ethics approval.
5. Medical review of the anatomy, zone positions and patient presentation (Dr Soumya).
6. A built player, offline.

## Known visual limitations

Coat sleeve has no folds and covers part of the chest; a small hand edge shows beside the cuff from
some angles; gown waist and trimmed edge are serrated close up; the feature bar covers the patient's
hands in the default view; Common Lung Sounds has no licensed clips; anatomy is an educational
approximation and a highlight is not the proven origin of a recorded sound.

## Screenshots

`docs/screenshots/polish-final.png` (default view), `final-back.png`, `final-anatomy.png`,
`final-training.png`, `final-audio-only.png`, `polish-hand.png`, `polish-gown-back.png`.

## Re-check after production lighting and textures (2026-11-07)

EditMode 146/146, PlayMode 54/54, Python 97/97; clips `f909135a…`, manifest `eb9402ae…`, split `5cdf8184…` unchanged; tubing clears body, gown and couch at all seven zones from three angles; audio-only scene restored to its committed file; no console errors in Play mode. Render settings changed in `PC_RPAsset` and `PC_Renderer` (shadow atlas, HDR grading, AO); these do not touch audio, input or the study.
