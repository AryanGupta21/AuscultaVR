# Architecture

> Phases 0 (data pipeline), 1 (desktop foundation), 2 (data layer, importer) and 3 (patient,
> stethoscope, zones, spatial audio), 4 (quiz) and 5 (session logging, audio-only baseline)
> approved; Phase 5 on 2026-11-30. Phase 6 (end-to-end study flow) implemented 2026-11-30, awaiting approval.
> Sections marked *planned* describe later phases.

## Platform (current decision)

**No VR for now.** The trainer runs as a desktop 3D simulation in the Unity Editor / macOS
(mouse and keyboard). The master plan's XR stack (XR Interaction Toolkit, OpenXR, Quest/Android)
is deferred. Input and feedback will sit behind small interfaces so an XR rig can be added later
without rewriting playback, quiz or logging.

## Repository layout

```
AuscultaVR/
├── CLAUDE.md, README.md, .gitignore
├── docs/          architecture, dataset-and-audio, study-protocol, testing
├── tools/         icbhi.py, prepare_clips.py, build_manifest.py, validate_dataset.py, tests/
├── data/          raw/ (ICBHI + official metadata), processed/ (clips + manifest)   [git-ignored]
└── unity/AuscultaVR/
    └── Assets/
        ├── _Project/{Scenes, Scripts/{Core,Data,Interaction,Audio,Quiz,Study,UI}, Editor,
        │             Prefabs, ScriptableObjects, Audio, Art, Settings}
        └── Tests/{EditMode, PlayMode}
```

Deviations from the master plan's layout:

| Planned | Actual | Reason |
|---|---|---|
| `unity/AuscultaVR/Tests/` | `unity/AuscultaVR/Assets/Tests/` | Unity only compiles test code under `Assets/` |
| — | `tools/icbhi.py` | single home for dataset parsing and label/position mappings, shared by all tools |
| Unity setup after Phase 0 | project already created (Unity 6000.6.6f1, URP, Test Framework, MCP for Unity) | created earlier at the user's request so the Unity MCP bridge could connect |
| `VRTrainer` scene | `Trainer` | no VR for now (decision P3) |
| XR rig + XR Device Simulator | `DesktopCameraRig` prefab (orbit camera) | no VR for now (D1); an XR rig would replace this prefab |

## Data flow

```
ICBHI wav + txt ─prepare_clips.py─► data/processed/clips/*.wav + selection.json
                ─build_manifest.py─► data/processed/clips_manifest.json  (single source of truth)
ManifestImporter (Editor) ─► Audio/Clips/*.wav + ClipEntry, AuscultationZoneSO, ClipLibrarySO assets
Runtime: SessionConfig → ClipLibrarySO ─► clip selection policy ─► AudioSource at zone ─► quiz / session log
```

Runtime code never reads the manifest or the Python tools; it uses imported assets.

## Scenes (Phase 1, Menu added in Phase 6)

| Build index | Scene | Contents |
|---|---|---|
| 0 | `Bootstrap` | `AppBootstrap` (refs: `AppState.asset`, `SceneCatalog.asset`) |
| 1 | `Menu` | `Main Camera`, `MenuContent` → LevelCheckTone (2D AudioSource), MenuHUD (one panel), EventSystem, `StudyMenu` (`StudyMenuController`). Built by `StudyFlowBuilder` |
| 2 | `Trainer` | `Directional Light`, `Environment/Floor`, `Patient` → `OrbitTarget` (chest height, faces +Z) + `PatientModel` (prefab: Body, Arms, Legs, Zones), `DesktopCameraRig` prefab → `Main Camera` (Camera, AudioListener, OrbitCameraController), `TrainerContent` → ExamCouch, StethoscopeRest, Stethoscope, ZoneAudioPlayer, TrainerHUD (contact label, hint, QuizPanel), EventSystem, TrainerController, QuizController |
| 3 | `AudioOnlyBaseline` | `Main Camera` (AudioListener), `TrainerContent` → ZoneAudioPlayer (2D), TrainerHUD (QuizPanel with Play), EventSystem, FlatListeningStage, QuizController. Reached with the panel's switch button; rebuilt by Build Trainer Content |

Since Phase 6 both `Trainer` and `AudioOnlyBaseline` also hold `TrainerContent/StudyFlow`
(`StudyStageRunner`, `PauseMenu` and its `PauseCanvas`), added by `StudyFlowBuilder`.

Start Play mode from `Bootstrap`. Playing `Trainer` directly works for the camera but leaves the
app state in `Boot`.

Boot flow: `AppBootstrap.Start` → `AppStateSO.ResetState()` → `SceneLoader.Load(Menu)` →
on load complete `AppState: Boot → Ready`.

## App state

```
Boot ──► Ready ──► Training ──► Assessment ──► Results
           ▲          │  └──────────┬──────────────┘│
           └──────────┴─────────────┴───────────────┘   (Training/Assessment/Results → Ready)
```

Allowed: Boot→Ready; Ready→Training|Assessment; Training→Ready|Assessment|Results;
Assessment→Ready|Results; Results→Ready. Anything else is rejected and logged. `AppState` is a
plain C# class; `AppStateSO` shares one instance between scenes (no singleton) and is reset at
boot so nothing carries over between Play sessions.

## Desktop camera (viewing pipeline)

`OrbitCameraController` keeps yaw, pitch and distance around `OrbitTarget`, in the target's local
frame. Each frame: offset = spherical→Cartesian(yaw, pitch, distance) (`OrbitCameraMath`), world
position = target position + target rotation × offset, then look at the target. Movement is
smoothed with `SmoothDamp` (0.12 s). Limits: pitch −10°…80°, distance 0.5–4 m; start 0°, 20°, 1.6 m.
The `AudioListener` is on this camera, so in Phase 3 spatial audio follows the view.

Controls (`Settings/AuscultaVRControls.inputactions`, map `Trainer`):

| Action | Binding |
|---|---|
| Orbit | right mouse button + mouse move (One Modifier composite) |
| Zoom | scroll wheel |
| ViewFront / ViewBack / ViewLeft / ViewRight | keys 1 / 2 / 3 / 4 (left/right = patient's) |
| ResetView | R |
| Place | hold left mouse button (stethoscope on the body) |
| Point | pointer position |
| ToggleZones | Z |
| NewPatient | N |
| Pause | Esc (no consumer yet) |

The template's project-wide input actions were removed; components bind through
`InputActionReference` fields. The `UI` map (Point, Click) drives the quiz panel through
`InputSystemUIInputModule`.

## Data model (Phase 2)

```
SessionConfig ──► ClipLibrarySO ──► ClipEntry ×55 ──► AudioClip (Audio/Clips/<id>.wav)
                        │                 └────────► AuscultationZoneSO
                        └──► AuscultationZoneSO ×7
```

- **`ClipEntry`** — one clip. Points to its zone (not the other way round), so the zone↔clip
  relation is stored once. `IsUsable` = has id, audio and zone, not stale, not excluded.
- **`AuscultationZoneSO`** — one position (`positionId`, display name, ICBHI code). Holds no clip
  list; ask `ClipLibrarySO.ClipsFor(zone)`.
- **`ClipLibrarySO`** — the only place runtime code gets clips: `Usable`, `ClipsFor(zone)`,
  `ClipsWith(label)`, `TryGet(id)`, `TryGetZone(positionId)`, `Zones`.
- **`ClipLabel`** — `Normal, Crackle, Wheeze, Both`; fixed table to the manifest strings,
  unknown strings rejected. Serialized as int, so the order must not change.
- **`SessionConfig`** — condition (`Positioned3D` | `AudioOnly`), session type
  (`Training` | `PreTest` | `PostTest`), config id, library, quiz settings (question count, balance
  by label, feedback, max replays), clip selection (`Random` | `ShuffledNoRepeat`, fixed seed,
  avoid immediate repeat), playback (volume, fades). `Validate()` lists problems. Example:
  `SessionConfigs/Training_Positioned3D.asset`. Consumers arrive in Phases 3–5.

Field ownership (importer-owned fields are drawn read-only via `[ImporterOwned]`):

| Asset | Importer-owned (overwritten from the manifest) | Authored (never touched by the importer) |
|---|---|---|
| `ClipEntry` | id, label, zone, AudioClip, subject, source recording, device, source start/end, duration, stale | excluded, exclusion reason, notes |
| `AuscultationZoneSO` | position id, display name, ICBHI code | description, volume trim |
| `ClipLibrarySO` | zones, clips | — |
| `SessionConfig` | — | everything |

When an import changes an importer-owned field of an existing asset, the summary lists it
("Changed fields"). Details of the import: `docs/dataset-and-audio.md` §10.

## Core interaction (Phase 3)

```
StethoscopeMouseDriver ─ moves ─► Stethoscope → Tip (StethoscopeTip, kinematic trigger)
                                                 │ OnTriggerEnter/Exit with ZoneTrigger
                                                 ▼
TrainerController ──► ZoneContactTracker ──► ContactStarted/Ended
       │                                          │
       ├─ ClipLibrarySO.ClipsFor(zone) → IClipSelector (SeededClipSelector)
       ├─ ZoneAudioPlayer.Play(clip, zone position, volume)
       ├─ IContactFeedback (VisualPulseFeedback, GamepadRumbleFeedback)
       └─ ContactLabel, events for the Phase 5 logger
```

**Patient.** `PatientBuilder` adds the separate gown mesh and poses the MakeHuman body seated on the couch edge and bakes it to a
static mesh, then fits rib cage and lungs inside. Sources: `third_party/SOURCES.md`. Details and
limits: `docs/visual-transformation-plan.md`. **AuscultaVR → Build Trainer Content**
(`TrainerContentBuilder`) regenerates meshes, materials, prefabs and the scene content, and can be
re-run; it replaces what it made. Zones are found by raycasting onto the body mesh; marker rings
are projected onto the skin.

**Separation for XR.** `StethoscopeTip` only reports contact and does not know how it is moved. A
grab interaction would replace `StethoscopeMouseDriver` only; controller haptics would be another
`IContactFeedback`.

**Layers.** `PatientBody` (mouse raycast), `AuscultationZone` (triggers), `StethoscopeTip`. In the
collision matrix the tip meets only zones, so body and furniture never count as contact.

**Contact rules** (`SessionConfig.contact`, tested in `ZoneContactTrackerTests`):

| Situation | Behaviour |
|---|---|
| Tip enters a zone | clip starts after 0.2 s, so a sweep across zones plays nothing |
| Tip leaves the active zone | contact ends at once, 0.2 s fade-out |
| Tip returns to that zone within 0.5 s | no settle wait |
| Tip moves directly from A to B | A ends on exit; B starts after its settle time; if they overlap A fades as B starts |
| Tip inside two zones | most recently entered wins; leaving it returns to the other |
| Zone has no usable clip | label says so, one warning per zone, nothing plays |

Each zone keeps its clip until **N** (new patient), so re-touching repeats the sound. With
`selection.useFixedSeed` each zone's order is reproducible and independent of visiting order.

**Spatial audio** (`ZoneAudioPlayer`):

| Setting | Value |
|---|---|
| Sources | two pooled AudioSources; the active one moves to the zone |
| Spatial blend | 1 (full 3D) |
| Rolloff | logarithmic, min 1 m, max 6 m |
| Doppler | 0 |
| Listener | `AudioListener` on the orbit camera |
| Volume | `playback.volume` × zone `volumeTrim`, clamped to 1 |
| Fades | 30 ms in, 200 ms out (`SessionConfig.playback`); a switch crossfades |
| Looping | yes, while in contact |
| Import | PCM, mono, 16 kHz, decompress on load (Phase 2) |

This is Unity's stereo panning and distance rolloff. It is not binaural rendering, and it does not
model how sound travels through a chest or a stethoscope.

## Quiz (Phase 4)

```
QuizPanel ─ clicks ─► QuizController ─► QuizRound ─► ScoreKeeper
                         │  │  └──────► SessionLogger (CSV, Phase 5)
              IQuizStage │  └──── QuizBuilder (draws the round from SessionConfig.Clips)
                         ▼
        TrainerController (3D)  or  FlatListeningStage (audio-only)
```

`QuizRound`, `ScoreKeeper` and `QuizBuilder` are plain C#. Both conditions run the same
`QuizController` and differ only in their `IQuizStage` and `SessionConfig`. While a round runs, the
stage asks the controller (as `IListeningOverride`) what may play.
`AppState` goes Ready → Assessment → Results → Ready, or Assessment → Ready on cancel.

| Rule | Behaviour |
|---|---|
| Question | names a position and shows only that ring; other zones are silent |
| Plays | once per contact, no loop, up to 1 + `quiz.maxReplaysPerQuestion`; lift and touch again to replay |
| What counts as a play | starting the clip. Lifting early still uses that play. |
| Answering | open from the start of the question, listening is not required; Submit needs a selection; a repeat click is ignored |
| Feedback | shown only after Submit. With `quiz.showFeedback` off it says "Answer recorded." |
| Pool | a session only uses clips from its `ClipPoolSO`, including free listening in the Trainer scene, so test clips are never heard early |
| Selection | labels balanced, then new subjects first, then least used position; shuffled; seed reproduces a round; a short pool gives a shorter round and a warning |
| During a round | N and Z do nothing |
| Cancel or leaving the scene | discards the round and returns to free listening |

The panel is screen-space for now (D1); `QuizPanel` holds no rules, so a world-space panel can
replace it. A press that starts over the panel does not place the stethoscope
(`StethoscopeMouseDriver.uiBlocker`).

A blank participant code is a practice round and saves nothing. Sessions and file format:
`docs/study-protocol.md`.

## Study run (Phase 6)

```
Menu: setup ──► Part 1 intro ──► AudioOnlyBaseline: pre-test ──┐
  ▲                                                            │ StudyStageRunner records the
  │   Part 2 intro ◄───────────────────────────────────────────┘ result and returns to the menu
  │      └──► Trainer (3D condition) or AudioOnlyBaseline: training ──► Part 3 intro
  │                                   └──► AudioOnlyBaseline: post-test ──► Results
  └──────────────────────────────── StudyRunSO carries the run between scenes
```

| Piece | Role |
|---|---|
| `StudyRun` (plain C#) | Stage order Pre-test → Training → Post-test. A stage starts only when it is next and nothing is running, so none can be skipped or retaken. Holds results, `Ended`, and how often the next stage was already started |
| `StudyRun.SlotFor` | Which session a stage uses: pre-test A or B by test order, post-test the other set, training 3D or audio-only by condition. Only 3D training uses the `Trainer` scene |
| `StudyRunPlanSO` (`StudyRunPlan.asset`) | Supplies the six `SessionConfig`s; `Validate` checks each slot's condition, type and shared pools |
| `StudyRunSO` (`StudyRun.asset`) | Holds the current run and its `RunLog` across scenes. Not serialized; cleared when Play starts, because Play mode does not reload the domain |
| `RunLog` | Appends `runs/<run id>.csv` and reads it back for resume. Format: `docs/study-protocol.md` |
| `StudyMenuController` | Home, setup (code, condition, test order, level-check tone, start or resume), part introductions, results |
| `StudyStageRunner` | In each stage scene: starts the run's next stage at once with the cancel button hidden, logs its end, returns to the menu; outside a run, only offers the pause menu's way back |
| `PauseMenu` | Esc: pauses audio and disables the stethoscope and camera. In a run it offers End run (confirmed); outside one, Back to menu. Also covers the scene while the menu loads |
| `LevelCheckTone` | 3 s, 500 Hz sine at RMS −24 dBFS (the clips' loudness target), generated in code |
| `QuizController` additions | `StartSession(SessionConfig, code)` and the `SessionEnded` event. Scoring, logging and the panel's rules are unchanged |

Free listening and practice remain on the home screen, outside runs. Ending a run, closing the app
during one, or a crash all leave it resumable from the setup screen with the same code: the
stopped stage starts again with a new session file.

## Assemblies

| Assembly | Folder | References |
|---|---|---|
| `AuscultaVR.Runtime` | `_Project/Scripts` | Unity.InputSystem, UnityEngine.UI |
| `AuscultaVR.Editor` | `_Project/Editor` (Editor only): ManifestImporter, validator, drawer, TrainerContentBuilder, StudyFlowBuilder, ProceduralMeshes | Runtime, Unity.InputSystem, UnityEngine.UI |
| `AuscultaVR.Tests.EditMode` | `Assets/Tests/EditMode` | Runtime, Editor, test runner |
| `AuscultaVR.Tests.PlayMode` | `Assets/Tests/PlayMode` | Runtime, Unity.InputSystem, test runner |

## Script modules (`Assets/_Project/Scripts/`, namespaces `AuscultaVR.*`)

| Folder | Responsibility |
|---|---|
| Core | App state, scene loading, `TrainerController` |
| Data | `ClipLabel`, `ClipEntry`, `AuscultationZoneSO`, `ClipLibrarySO`, `ClipPoolSO`, `SessionConfig` |
| Interaction | `StethoscopeMouseDriver`, `StethoscopeTip`, `StethoscopeTubing` and `TubeSweep` (visual only), `ZoneTrigger`, `ZoneContactTracker`, contact feedback |
| Audio | `ZoneAudioPlayer`, `FlatListeningStage`, `IClipSelector`, `SeededClipSelector` |
| Quiz | `QuizRound`, `ScoreKeeper`, `QuizBuilder`, `QuizController` |
| Study | `SessionLogger`, `CsvWriter`, `CsvReader`, `ParticipantCode`, `StudyRun`, `StudyRunPlanSO`, `StudyRunSO`, `RunLog`, `StudyMenuController`, `StudyStageRunner`, `LevelCheckTone` |
| UI | `ContactLabel`, `QuizPanel`, `PauseMenu`, dashboard and guide components |

## CGVR syllabus mapping

| Concept | Where it shows up | Status |
|---|---|---|
| 3D modelling & scene graph | Procedural body meshes (lofting, swept splines) and the `Patient` / `TrainerContent` hierarchies | Phase 3 |
| Object hierarchy & transforms | Camera position computed in the target's local frame (`OrbitCameraController.Apply`); stethoscope tip as a child transform aligned to the surface normal | Phases 1, 3 |
| Viewing pipeline & tracking | Spherical camera model + look-at (`OrbitCameraMath`); XR head tracking deferred | Phase 1 (desktop) |
| Collision detection | Raycast against mesh colliders to place the stethoscope; tip vs. zone triggers filtered by layer matrix | Phase 3 |
| Spatial 3D audio | AudioSource at the zone; listener on the orbit camera | Phase 3 |
| Haptic / contact feedback | Visual pulse, gamepad rumble if connected; controller haptics when XR returns | Phase 3 (desktop) |
| Event-driven input | Input System actions with `performed` callbacks; tip and contact events | Phases 1, 3 |
