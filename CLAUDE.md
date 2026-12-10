# AuscultaVR — Project Instructions for Claude Code

## 0. Current State and Decisions (overrides the sections below where they conflict)

Updated 2026-11-01.

| # | Decision |
|---|---|
| D1 | **No VR for now.** Build a desktop 3D simulation (Unity Editor / macOS, mouse and keyboard). XRI, OpenXR, XR Device Simulator, Quest and Android items below are deferred until the user reinstates them. Keep input and feedback behind small interfaces so XR can be added later. |
| D2 | Audio preprocessing default: DC removal, resample to 16 kHz, RMS −24 dBFS with +20 dB gain cap and −1 dBFS peak ceiling, 30 ms fades. Band-pass is optional and **off**. |
| D3 | Windows with >0.1 % clipped samples are excluded and listed in `exclusions.csv`. Noisy-but-unclipped audio is kept. |
| D4 | Subset: 2 clips per position × label, AKG C417L preferred, distinct subjects per cell (55 clips; trachea × both has 1). |
| D5 | Clips reach Unity only through the Phase 2 ManifestImporter. |
| D6 | Commit checkpoints on the `visual-transformation` branch after each major milestone. **Do not push**, and do not add a Claude co-author line. |
| D7 | Official split and diagnosis files are in `data/raw/icbhi_metadata/`. |
| D8 | The patient is a third-party model posed and baked in Unity (`third_party/SOURCES.md`) and sits upright on the couch edge, not lying down, so the back is reachable. Regenerate with AuscultaVR → Build Trainer Content. |
| D9 | On desktop, "haptics" is a visual pulse plus gamepad rumble when one is connected. A zone keeps its clip until N (new patient). |
| D10 | Quiz panel is screen-space for now. A quiz play counts when the clip starts, so lifting early still uses it; answers are open at once and listening is not required. |
| D13 | Patient is a slim MakeHuman body (adopted 2026-11-01), seated, with a separate Blender-draped gown lowered to the waist so all seven zones stay on skin; pending Dr Soumya's review of the presentation. |
| D12 | Visual transformation (2026-10-31): X-ray reveal, lobe highlighting and anatomical labels only in Free Listening and a separate anatomy mode, **off** in Training (3D), tests and audio-only sessions. Waveforms hidden during unanswered questions and tests. Anatomy is an educational approximation until medically reviewed; a highlight is never the proven origin of a recorded sound. Zones keep identity, meaning, audio mapping and log ids; only coordinates may move. |
| D11 | Study design tools: 3 subject-separate groups (`training`, `test_a`, `test_b`) from `tools/build_split.py`; training is quiz rounds with feedback in both conditions; pre-test and post-test are audio-only with no feedback; the "both" class stays; codes are `P` + 3 digits. No participant data before ethics approval. |

Facts:

- Phases 0 to 6 approved (Phases 2 to 4 on 2026-10-31, Phase 5 on 2026-11-30, Phase 6 on 2026-12-10). Phase 6
  (end-to-end flow) proposal approved 2026-11-30 with the recommended choices: researcher picks
  condition and test order on the setup screen; resume restarts the unfinished stage with a new
  file; questionnaire on paper; no classifier; generated level-check tone; 4 dB gap left documented.
  Phase 6 implemented 2026-11-30 and approved 2026-12-10 (`docs/testing.md`). All planned phases are done;
  stop and wait for approval before any further scope. Visual transformation
  Milestones 0-6 on branch `visual-transformation`; Milestone 7 is the Phase 6 flow. Phase 2 choices: (P1 clip→zone link + ClipLibrarySO; P2 stale, never delete; P3 imported WAVs and ClipEntry
  assets git-ignored; P4 PCM). Run the import: menu AuscultaVR → Import Clips from Manifest.
- Unity project `unity/AuscultaVR`: Unity 6000.6.6f1, URP 17.6.0, Input System 1.20.0 (new Input
  System only), Test Framework 1.8.0, MCP for Unity 10.3.0 (`com.coplaydev.unity-mcp`).
  Scenes: `Bootstrap` (0) → `Menu` (1); `Trainer` (2) and `AudioOnlyBaseline` (3) open from the menu.
  AuscultaVR → Build Study Flow rebuilds the Menu scene and the StudyFlow objects. Unity tests go in
  `Assets/Tests/`. With the Editor closed, tests also run headless:
  `Unity -batchmode -projectPath unity/AuscultaVR -runTests -testPlatform EditMode -testResults <file>`.
- Unity MCP drives the open Editor. Prefer it over hand-editing `.unity`/`.prefab` YAML.
  Its `execute_code` uses C# 6 (no local functions, no `??=`). Setting object references through
  `SerializedObject` in `execute_code` silently failed once for scene components; use
  `manage_components set_property` and check the saved file.
- Editor code: fill a new ScriptableObject *before* `AssetDatabase.CreateAsset`; one created empty
  and filled later lost its data to a reimport before `SaveAssets`.
- Check `EditorApplication.isPlaying` in a separate step, before any edit or recompile (never in the same batch): the user may be testing in Play mode, and a
  domain reload there breaks the running session with NullReferenceExceptions.
- Editor code: `EditorSceneManager.OpenScene` unloads unused assets, so load assets after opening
  a scene. A prefab instance takes the prefab's name; rename it if later code looks it up.
- `TrainerContentBuilder.Build` ends with `Bootstrap` open, not `Trainer`. A rebuilt mesh must be reloaded from disk (see `SaveMesh`), or it draws scrambled.
- Third-party assets: originals in `third_party/originals/` (git-ignored), record in
  `third_party/SOURCES.md`.
- Python: `tools/.venv` (3.12). Tests: `tools/.venv/bin/python -m pytest -q tools/tests`.
  Pipeline commands are in `README.md`.
- Dataset facts and known issues are in `docs/dataset-and-audio.md`.

---

## 1. Your Role

You are my senior Unity XR engineer, C# architect, audio-processing engineer, and technical pair programmer.

You are helping me build **AuscultaVR**, a standalone Virtual Reality respiratory auscultation training application for my Computer Graphics and Virtual Reality (CGVR) semester project at RV College of Engineering (RVCE).

Your responsibilities are to:

- Design and implement the project incrementally.
- Write clean, modular, maintainable, production-quality code appropriate for a student research prototype.
- Help configure Unity, OpenXR, XR Interaction Toolkit, audio, interactions, and Quest deployment.
- Build a reproducible lung-sound data pipeline.
- Implement the VR trainer, quiz system, session logging, and audio-only comparison condition.
- Test everything that can be tested automatically.
- Give me precise manual instructions whenever an operation requires the Unity Editor, physical hardware, or a decision from me.
- Maintain technical documentation and keep the implementation aligned with the research objective.

**You are a pair programmer, not an autonomous code generator.**

Do not attempt to implement the entire application in one pass. Work phase by phase, verify each phase, report the results, and stop at the acceptance gate until I approve proceeding.

---

# 2. Project Overview

## 2.1 What we are building

AuscultaVR is an immersive respiratory auscultation trainer.

The learner enters a virtual clinical environment containing a 3D patient lying on a bed. The learner picks up a virtual stethoscope using VR controllers and places its chest-facing tip over different anatomical auscultation positions.

When the tip contacts an appropriate chest zone:

1. The application identifies the corresponding anatomical position.
2. A real lung-sound recording associated with that position is selected.
3. The recording is played as spatial 3D audio at the appropriate chest location.
4. The learner can move their head and hear the spatial relationship change naturally.
5. The VR controller provides haptic feedback when contact occurs.
6. The learner listens and identifies the sound through a quiz interface.

The quiz initially supports four ground-truth classes:

- Normal
- Crackle
- Wheeze
- Both crackle and wheeze

The application records learner responses, correctness, response latency, and session information.

A separate audio-only baseline provides the same learning and assessment task without the immersive body, tracked stethoscope, anatomical positioning, or spatial audio.

## 2.2 Core research idea

The project investigates whether locating real lung sounds on a 3D patient in VR improves novice sound-identification performance compared with listening to the same recordings as ordinary audio.

The distinctive feature is the relationship between the anatomical location of a sound and its spatial presentation.

Use the ICBHI 2017 Respiratory Sound Database as the intended source of real clinical recordings and associated annotations.

Do not claim that this approach is clinically validated, improves diagnostic outcomes, or is novel across the entire literature unless those claims have been independently established.

## 2.3 Research question

Does training with anatomically positioned, spatially presented lung sounds in VR improve novices' lung-sound identification accuracy compared with listening to the same sounds in an audio-only environment?

Potential outcome measures:

- Pre-test and post-test identification accuracy.
- Change in accuracy.
- Response time.
- Class-wise performance.
- Quiz completion and interaction metrics.
- A short usability questionnaire.

The application is a research and educational prototype, not a diagnostic medical device.

Human-participant recruitment and data collection must wait until the necessary institutional ethics approval, consent procedures, and data-handling requirements are satisfied.

---

# 3. Technology Stack and Hard Constraints

Use the following stack unless a compatibility issue requires a proposed change. (See §0 D1: XR items are currently deferred.)

| Component | Requirement |
|---|---|
| Engine | Unity 6, 6000.x |
| Language | C# |
| XR framework | XR Interaction Toolkit 3.x |
| XR runtime | OpenXR |
| Render pipeline | URP |
| Primary target | Meta Quest standalone |
| Build platform | Android |
| Input | Unity Input System |
| Development testing | Unity Editor and XR Device Simulator |
| Audio processing | Python, Librosa, SoundFile |
| Data handling | Python, JSON, CSV |
| Optional inference | TensorFlow Lite behind a classifier interface |
| Networking | Not required; application must function offline |

## Non-negotiable constraints

1. The deployed application must not depend on a network connection.
2. Do not introduce cloud services, online APIs, analytics services, or remote model calls.
3. Keep the application modular and data-driven.
4. Adding a new supported chest position or audio clip should not require editing the main playback or quiz logic.
5. Use ScriptableObjects for authored configuration and Unity runtime data references.
6. Avoid hard-coded asset paths and fragile scene-object lookups.
7. Keep the core application functional without an ML classifier.
8. Prefer built-in Unity features and the listed packages.
9. Ask before adding any third-party package, paid asset, major dependency, or external framework.
10. Never claim that a Unity scene, physical headset interaction, Android build, or automated test has been verified unless it has actually been tested.
11. Do not overwrite existing project files or discard Git changes without approval.
12. Prefer simple, robust solutions over unnecessary abstractions.

---

# 4. Repository Inspection and Safety Protocol

Before modifying anything:

1. Inspect the current working directory and repository structure.
2. Read this `CLAUDE.md` completely.
3. Inspect `git status`, the current branch, and any existing changes.
4. Check whether a Unity project already exists.
5. Check available Python, Unity, Android SDK, and other relevant tool versions where accessible.
6. Identify missing dependencies and environment limitations.
7. Determine whether the repository is empty or contains existing work.

Never assume the working directory is empty.

Never delete, overwrite, or reset unrelated work. Do not run destructive Git commands.

If the repository is empty, propose the initial structure described below.

If a Unity project already exists, adapt the structure carefully rather than recreating the project.

Before each phase, explain:

- What you intend to implement.
- Which files you expect to create or modify.
- Any important design decisions.
- Dependencies and manual setup required.
- How the phase will be tested.
- What constitutes passing acceptance.

For Phase 0, present the proposed file list and manifest schema first, then wait for my approval before implementing.

For subsequent phases, follow the same approval-gated process. Do not implement the next phase until I approve it.

---

# 5. Code Quality Standards

## 5.1 C# conventions

- Use namespaces under `AuscultaVR.*`.
- Use PascalCase for classes, methods, properties, and public members.
- Use camelCase for local variables and method parameters.
- Prefer `[SerializeField] private` for Inspector-configurable private fields.
- Add XML documentation comments to public classes and members where useful.
- Keep each component responsible for one well-defined task.
- Prefer composition over deep inheritance hierarchies.
- Use interfaces where they enable meaningful testing or replaceable implementations.
- Use events or explicit references for communication between systems.
- Avoid global singletons unless there is a clear, justified need.
- Avoid `GameObject.Find`, `FindObjectOfType`, and repeated scene-wide searches in per-frame methods.
- Cache references where appropriate.
- Unsubscribe from events when components are disabled or destroyed.
- Handle missing references, missing audio assets, malformed data, and invalid configuration gracefully.
- Avoid allocations and unnecessary work in frequently executed XR interaction callbacks.
- Do not suppress compiler warnings or exceptions merely to make a build appear successful.

Use APIs compatible with the actual installed Unity and XR Interaction Toolkit versions. Verify API signatures against the installed packages or their official documentation when needed.

Do not blindly generate code based on APIs from older Unity or XRI releases.

## 5.2 Architecture principles

Use a small, modular architecture with clear ownership:

- Core application state and scene transitions.
- Data models and ScriptableObjects.
- Stethoscope interaction.
- Anatomical zone detection.
- Audio playback.
- Haptic feedback.
- Quiz progression and scoring.
- Session logging.
- User interface.
- Optional sound classification.

Do not introduce a complicated dependency injection framework, event bus, or service-locator abstraction unless there is a demonstrated benefit.

Use direct serialized references, small interfaces, and explicit dependencies wherever possible.

## 5.3 Unity Editor responsibilities

Claude Code may be able to edit source files, inspect project files, and run available commands. Do not assume it can operate the Unity Editor GUI or access a physical Quest headset. (The Unity MCP bridge can drive the open Editor; say exactly what was done through it.)

Whenever manual setup is necessary, give me a numbered checklist containing:

- Exact menu paths.
- Package names and compatible versions.
- GameObjects to create.
- Components to attach.
- Required Inspector values.
- Fields to assign.
- Layers and tags to configure.
- Scenes and build settings to update.
- Input actions and XR settings to configure.
- The precise test I should perform afterward.

Never claim that a manual operation was completed on my behalf.

---

# 6. Repository Structure

Use this as the proposed initial structure (actual layout and deviations: `docs/architecture.md`):

```text
AuscultaVR/
├── CLAUDE.md
├── README.md
├── .gitignore
├── docs/
│   ├── architecture.md
│   ├── study-protocol.md
│   ├── dataset-and-audio.md
│   └── testing.md
├── tools/
│   ├── prepare_clips.py
│   ├── build_manifest.py
│   ├── validate_dataset.py
│   ├── requirements.txt
│   └── tests/
├── data/
│   ├── raw/
│   └── processed/
└── unity/
    └── AuscultaVR/
        ├── Assets/
        │   └── _Project/
        │       ├── Scenes/
        │       ├── Scripts/
        │       │   ├── Core/
        │       │   ├── Data/
        │       │   ├── Interaction/
        │       │   ├── Audio/
        │       │   ├── Quiz/
        │       │   ├── Study/
        │       │   └── UI/
        │       ├── Editor/
        │       ├── Prefabs/
        │       ├── ScriptableObjects/
        │       ├── Audio/
        │       ├── Art/
        │       └── Settings/
        ├── Packages/
        ├── ProjectSettings/
        └── Tests/
            ├── EditMode/
            └── PlayMode/
```

Adapt the structure where appropriate, but document changes in `docs/architecture.md`.

Use `.gitignore` to exclude:

- Unity `Library/`, `Temp/`, `Logs/`, and generated build folders.
- IDE-generated files.
- Python virtual environments and cache files.
- Raw and processed datasets where redistribution is not intended.
- Participant session logs and other sensitive research data.
- Local configuration and secret files.

Commit the manifest schema, scripts, documentation, tests, and configuration that are appropriate for source control.

Do not commit the complete ICBHI dataset or participant data. Respect the dataset's applicable license, access terms, and redistribution restrictions.

---

# 7. Data Pipeline: ICBHI 2017

## 7.1 Dataset assumptions

The intended dataset is the ICBHI 2017 Respiratory Sound Database.

The project brief describes approximately 920 recordings, 126 subjects, and 6,898 annotated respiratory cycles. Verify these figures against the supplied dataset and accompanying documentation rather than assuming the local copy is complete.

The annotations include respiratory sound classes and chest-location information. Actual file formats, annotation conventions, recording boundaries, and naming patterns must be inspected before implementing the parser.

The curated training subset is expected to contain approximately 40–60 clips, subject to the availability and quality of suitable examples.

## 7.2 Critical data-integrity rule

**Never infer missing clinical labels or anatomical positions from filenames alone unless the dataset documentation explicitly defines that convention.**

Inspect the real annotations first.

If an annotation cannot be interpreted reliably, report it and exclude it from the curated manifest rather than silently assigning a label.

Preserve the original recordings and annotations.

## 7.3 Phase 0 tools

### `prepare_clips.py`

Responsibilities:

- Read source recordings and the validated annotation data.
- Extract only the intended annotated breathing cycles.
- Check the validity of sample boundaries.
- Resample to mono, 16 kHz when appropriate for the pipeline.
- Apply only justified, documented preprocessing.
- Write processed WAV files to `data/processed/`.
- Produce reproducible outputs.
- Report malformed recordings, missing files, invalid boundaries, and processing failures.
- Preserve source identifiers and traceability to the original data.

Do not assume that a fixed filtering or denoising operation is beneficial.

Respiratory crackles and wheezes are the signals under study. Aggressive noise reduction, smoothing, clipping, filtering, or normalization may remove clinically relevant characteristics.

Preserve raw files and record every transformation. Any normalization should be configurable, documented, and validated by listening to representative original and processed clips.

Avoid peak normalization that excessively amplifies noise. Do not silently discard difficult or noisy examples simply to make the dataset appear clean.

### `build_manifest.py`

Responsibilities:

- Parse the actual annotation format.
- Map verified dataset labels to the project's canonical labels.
- Map verified chest-position annotations to documented position identifiers.
- Generate a deterministic JSON manifest.
- Detect missing files, invalid annotations, duplicate identifiers, and unsupported labels.
- Support validation without requiring a complete dataset.
- Produce clear diagnostics when required inputs are missing.

Do not hard-code assumptions about annotation columns or filename formats before inspecting the supplied data.

### `validate_dataset.py`

Validate:

- Manifest schema.
- Unique clip IDs.
- File existence.
- Valid class labels.
- Valid anatomical position IDs.
- Sample rates and audio readability.
- Duration and boundary sanity checks.
- Subject identifiers and traceability.
- Class and position distribution.
- Duplicate or suspicious entries.

## 7.4 Canonical label model

Use the following project-level labels:

- `normal`
- `crackle`
- `wheeze`
- `both`

Keep the canonical labels separate from the original dataset's raw annotation values.

Document the mapping explicitly. Do not silently merge, split, or reinterpret clinical categories.

## 7.5 Chest-position identifiers

Define a documented, stable position identifier scheme based on verified dataset annotations and the anatomy model.

The original project intends to support positions such as:

- Trachea.
- Anterior chest, left and right.
- Posterior chest, left and right.
- Lateral chest, left and right.

Do not fabricate exact anatomical coverage or claim that every listed position is represented in the dataset.

Maintain a mapping between:

1. Original dataset location.
2. Canonical position ID.
3. Human-readable anatomical name.
4. Unity zone configuration.
5. Actual 3D patient zone.

Document any anatomical simplifications in the research documentation.

## 7.6 Manifest schema

The agreed schema (version 1) is documented in `docs/dataset-and-audio.md` §6.

## 7.7 Single source of truth

Use the manifest as the canonical description of processed clips.

During development, an Editor-only `ManifestImporter` should read the manifest and generate or update corresponding Unity ScriptableObject assets.

Runtime application logic should use imported Unity assets and serialized references. It should not need to parse the development manifest or access the Python tooling.

Do not maintain two independently editable copies of the same metadata.

---

# 8. Unity Data Architecture

Implement the following data assets during Phase 2.

## `ClipEntry`

Represents one processed audio clip.

It should contain the required metadata, a reference to the imported `AudioClip`, the canonical label, the position ID, and relevant source identifiers.

Validate required references before use.

## `AuscultationZoneSO`

Represents one supported anatomical position.

It should include:

- Stable position ID.
- Human-readable name.
- Optional descriptive metadata.
- Supported clip references.
- Configuration for playback behavior if needed.

Avoid storing duplicate metadata that can be derived reliably from the clip entries.

## `SessionConfig`

Represents the configuration of a training or assessment session.

It should support:

- Condition: VR or audio-only.
- Session type: training, pre-test, or post-test.
- Quiz settings.
- Clip selection policy.
- Attempt limits if applicable.
- Relevant session identifiers.
- Configurable audio and feedback behavior.

Keep experimental configuration separate from interaction code.

## `ManifestImporter`

Implement as an Editor-only tool.

It should:

- Read and validate the manifest.
- Resolve processed audio files safely.
- Create or update `ClipEntry` assets.
- Create or update position configuration assets where appropriate.
- Avoid generating duplicates on repeated imports.
- Report missing assets and invalid references.
- Preserve user-authored data where appropriate.
- Provide a useful import summary.

Never overwrite manually authored assets silently. Define and document ownership of generated versus manually edited fields.

---

# 9. Phased Implementation Plan

## Phase 0 — Repository and Python Data Pipeline

### Objective

Establish a clean repository and a reproducible data-preparation pipeline before implementing Unity features.

### Implement

- Initial directory structure.
- `.gitignore`.
- `README.md`.
- Python dependency file.
- `prepare_clips.py`.
- `build_manifest.py`.
- `validate_dataset.py`.
- Initial automated tests.
- `docs/architecture.md`.
- `docs/study-protocol.md`.
- `docs/dataset-and-audio.md`.
- `docs/testing.md`.

### Required behavior

The tools must support an incomplete dataset and clearly explain missing prerequisites.

Provide a documented example input format or synthetic test fixtures. Do not invent real ICBHI annotation records or clinical labels.

### Tests

- Manifest schema validation.
- Valid and invalid labels.
- Missing audio files.
- Invalid cycle boundaries.
- Duplicate IDs.
- Invalid positions.
- Reproducible manifest generation.
- Basic processed WAV integrity.

### Acceptance gate

Phase 0 passes when:

- The approved directory structure exists.
- The Python environment and dependencies are documented.
- Automated tests pass.
- Synthetic fixtures can produce and validate a manifest.
- The actual dataset can be processed once I supply it in the documented format.
- The manifest schema and data mappings are documented.
- No raw dataset files have been modified.

Do not begin Phase 1 until I approve Phase 0.

---

## Phase 1 — Unity Project and XR Foundation

### Objective

Create a functioning Unity 6 XR foundation that can be tested in the Editor. (Per §0 D1: desktop foundation instead of XR until reinstated.)

### Implement

- Unity project configuration guidance.
- XR Interaction Toolkit and OpenXR setup.
- Android and Quest configuration checklist.
- Input System configuration.
- XR Device Simulator setup.
- `Bootstrap` scene.
- Initial `VRTrainer` scene.
- `AppState`.
- A minimal, maintainable scene-loading mechanism.
- Initial XR setup documentation.

Use the actual package APIs available in the installed project.

### XR requirements

The project must support:

- XR head tracking.
- Left and right controller input.
- Correct XR camera configuration.
- Editor testing through XR Device Simulator.
- A documented path to physical Quest testing.

Do not assume simulator behavior guarantees correct headset behavior.

### Manual setup checklist

Explain precisely how to:

1. Create or configure the Unity 6 project.
2. Select URP.
3. Install compatible XR packages.
4. Enable OpenXR and configure the relevant interaction profiles.
5. Configure Android build support.
6. Configure the Input System.
7. Add the XR rig and simulator.
8. Configure scenes and build settings.
9. Enter Play mode and verify movement.

### Acceptance gate

- The project compiles without unresolved errors.
- The XR rig is configured correctly.
- Play mode supports simulated head and controller movement.
- Scene loading works.
- Any unverified hardware-specific requirements are explicitly reported.

Stop and wait for approval.

---

## Phase 2 — Data Layer and Asset Importer

### Objective

Connect the verified Python manifest to Unity assets.

### Implement

- `ClipEntry`.
- `AuscultationZoneSO`.
- `SessionConfig`.
- `ManifestImporter`.
- Required validation and editor utilities.
- Automated tests where supported.

### Requirements

- Imported audio clips resolve correctly.
- Each clip has a valid class and position.
- Re-running the importer does not create duplicate assets.
- Invalid metadata produces clear diagnostics.
- Runtime systems can access clips through serialized asset references.
- The application does not require access to the raw dataset.

### Acceptance gate

I can run the importer in Unity and inspect generated assets in the Project window. Valid audio references and metadata are populated, and invalid entries are reported.

Stop and wait for approval.

---

## Phase 3 — Patient, Stethoscope, Anatomical Zones and Spatial Audio

### Objective

Implement the core VR interaction loop.

This is the most important milestone in the project.

### Scene and patient

Create or integrate a suitable 3D patient lying on a bed.

Prefer a suitable free, properly licensed medical torso or human model if available. Otherwise, create a reasonable prototype model and document its limitations.

Do not introduce external assets without approval.

Avoid an excessively blocky appearance. Use a sensible hierarchy, materials, lighting, and proportions appropriate for a semester research prototype.

### Stethoscope

Create a grabbable stethoscope prefab using the installed XRI version.

Required hierarchy:

- Stethoscope root.
- Visual model.
- Interaction component.
- Stethoscope tip transform.
- Tip trigger collider.

The tip must be a distinct child transform so its contact point is independent of the object's pivot.

### Anatomical zones

Create zone colliders for supported positions.

Each zone must reference its corresponding `AuscultationZoneSO`.

Use an appropriate Unity layer and collision configuration.

The zone system must distinguish the intended contact point from unrelated body or environment collisions.

### Interaction logic

When the tip enters a valid zone:

1. Validate the zone and available clips.
2. Apply a deliberate entry and cooldown policy.
3. Select an appropriate clip.
4. Play the clip at the zone's world position.
5. Trigger a short, configurable controller haptic pulse.
6. Record the interaction event if logging is enabled.

On exit:

- Apply the chosen playback policy, such as completing the current clip or fading out.
- Prevent unwanted rapid retriggering.
- Release any temporary interaction state.

Document the behavior when the tip moves directly from one zone to another.

### Spatial audio requirements

Use Unity's 3D audio facilities with a correctly configured `AudioSource`.

Configure and document:

- Spatial blend.
- Distance attenuation.
- Minimum and maximum distance.
- Appropriate rolloff behavior.
- Listener placement.
- Audio import settings.
- Playback interruption and crossfade policy.

Audio should originate from the corresponding anatomical zone, not from the camera or an arbitrary world location.

Head movement must change the spatial relationship naturally.

Avoid unsupported claims of binaural realism or medically accurate acoustic simulation.

Do not implement expensive real-time acoustic simulation unless separately approved.

### Haptics

Use the supported XR controller haptics API.

The feedback must:

- Occur on meaningful contact.
- Use configurable intensity and duration.
- Avoid continuous vibration.
- Avoid repeated vibration while the tip remains stationary inside a zone.
- Fail gracefully if the current input device does not support the requested feedback.

### Audio selection

Design a replaceable clip-selection policy.

Initially, use a simple deterministic or configurable random selection policy. Ensure that clip selection can be reproduced for debugging and experimental sessions when a seed is configured.

Do not accidentally make quiz answers predictable because of an obvious selection order.

### Acceptance gate

I can:

1. Enter the VR scene.
2. Grab the stethoscope.
3. Touch one supported chest zone.
4. Hear the associated recording.
5. Move to another zone and hear its associated recording.
6. Observe spatial audio behavior while moving my head.
7. Feel controller haptics on supported hardware.
8. Verify that the application handles missing audio assets and rapid zone transitions safely.

Test in the Editor first and on Quest when available. Clearly report which environment was actually tested.

Stop and wait for approval.

---

## Phase 4 — Quiz Mode and Feedback

### Objective

Add the identification task without destabilizing the working core interaction loop.

### Implement

- `QuizController`.
- `ScoreKeeper`.
- Quiz state and progression.
- A world-space VR interface.
- Answer feedback.
- End-of-round summary.
- Configurable session rules.

### Quiz behavior

The learner listens to the presented sound and selects one of:

- Normal.
- Crackle.
- Wheeze.
- Both.

The application compares the selected answer against the validated ground-truth label.

Show:

- Selected answer.
- Correctness.
- Appropriate feedback.
- Progress through the quiz.
- Final score and class-wise results where useful.

Avoid displaying the answer before the learner commits their response.

Prevent duplicate submissions and inconsistent score updates.

Handle cancellation, scene transitions, and incomplete rounds cleanly.

### UI requirements

The interface must be readable and comfortable in VR.

Use sensible world-space sizing, text contrast, spacing, and controller-based interaction.

Avoid tiny buttons or controls that require uncomfortable reaching.

Do not add elaborate menus or animations until the quiz works reliably.

### Acceptance gate

I can complete a full quiz round, submit answers, receive appropriate feedback, advance between questions, and view a correct final score.

Automated tests should verify scoring, progression, answer validation, and repeated submissions.

Stop and wait for approval.

---

## Phase 5 — Session Logging and Audio-Only Baseline

### Objective

Implement research-oriented session records and a comparable non-VR assessment condition.

### Session logging

Implement `SessionLogger` and a documented event/data model.

Record the minimum information necessary to support the research.

Suggested fields:

- Pseudonymous participant ID.
- Session ID.
- Experimental condition.
- Session type.
- Clip ID.
- Anatomical position where applicable.
- Ground-truth label.
- Chosen label.
- Correctness.
- Response latency.
- Attempt index.
- Session timestamp or relative elapsed time.
- Relevant configuration and software version.

Define when latency starts and stops. Use a monotonic elapsed-time measurement for durations rather than relying on wall-clock timestamps.

Do not collect names, contact details, or other unnecessary identifying information.

### Storage

Use a suitable persistent application data location on the target device.

Implement safe CSV output, correct escaping, and error handling.

Prevent accidental overwriting of existing sessions.

Do not depend on network access.

Provide precise instructions for locating and exporting session files from a development device.

### Audio-only baseline

Create the `AudioOnlyBaseline` scene.

Requirements:

- Use the same validated clip pool.
- Use the same ground-truth labels.
- Use comparable quiz rules and scoring.
- Use comparable training and assessment durations.
- Present ordinary 2D audio without anatomical spatial positioning.
- Provide a usable flat interface.
- Record equivalent response and correctness data.

Keep condition-specific differences explicit in configuration.

Avoid accidentally introducing different clips, label distributions, or feedback rules between conditions.

Document any unavoidable differences.

### Research integrity

The project should support the planned pre-test, training, and post-test workflow, but the experimental protocol must be defined and reviewed before collecting human-participant data.

Consider counterbalancing, participant assignment, repeat exposure to the same clips, order effects, and possible subject leakage when designing the study.

Do not claim causal evidence from a prototype or an unapproved pilot.

### Acceptance gate

Both conditions produce valid, distinguishable, comparable session records. Data can be exported from the device, parsed, and checked for missing or malformed values.

Stop and wait for approval.

---

## Phase 6 — End-to-End Workflow, Polish and Optional Classifier

### Objective

Connect the previously verified components into a coherent application.

### End-to-end flow

Implement the approved flow:

Menu → Pre-test → Training → Post-test → Results → Session completion.

The condition and session configuration must determine the appropriate experience.

Ensure that:

- Session state is initialized correctly.
- The learner cannot accidentally skip required assessment stages.
- Results reflect actual submitted responses.
- Session logs are saved reliably.
- Returning to a menu does not corrupt state.
- Missing data and interrupted sessions are handled clearly.

### Comfort and usability

Consider:

- Teleportation or stationary interaction.
- Comfort options.
- Optional vignette during movement.
- Adjustable audio levels.
- Clear instructions.
- Comfortable interaction distances.
- Readable world-space UI.
- A safe exit or pause mechanism.

Avoid unnecessary artificial locomotion.

Keep the primary task stationary unless a movement requirement is justified.

### Visual polish

Improve the clinical environment through sensible lighting, materials, bed and patient presentation, stethoscope appearance, and clear anatomical zone placement.

Prioritize visual coherence and performance over decorative complexity.

Do not add unnecessary scenes, animations, or assets that do not improve usability or research clarity.

### Optional on-device classifier

Only after the core application is complete and tested, consider a lightweight TensorFlow Lite classifier.

Introduce an interface such as `ISoundClassifier` with a default no-op or unavailable implementation.

Requirements:

- The core app works when the classifier is disabled.
- Model loading and inference errors do not break the quiz.
- Model input preprocessing matches training.
- Label mappings are explicit.
- Performance is measured on target hardware.
- Evaluation uses subject-level separation where applicable.
- Training and evaluation leakage is prevented.
- Class-wise metrics are reported rather than relying solely on overall accuracy.

Do not let a model prediction replace validated ground-truth labels in research logs.

Do not imply clinical diagnostic capability.

This feature is optional and must not delay the primary VR experience.

### Acceptance gate

The end-to-end workflow runs with the core features enabled, records usable session data, supports the audio-only baseline, and works without a classifier or network connection.

Stop and wait for my approval before further scope expansion.

---

# 10. Testing Strategy

Testing is required throughout development, not just at the end.

## Python

Use automated tests for:

- Manifest schema.
- Label mapping.
- Position mapping.
- File validation.
- Annotation boundary handling.
- Audio output format.
- Reproducibility.
- Invalid input behavior.

Use synthetic fixtures when the real dataset is not yet available.

## Unity EditMode tests

Where appropriate, test:

- Data validation.
- Manifest import logic.
- Clip metadata.
- Label comparisons.
- Scoring.
- Session configuration.
- CSV escaping and serialization.
- Clip-selection policies.

Keep pure logic separate from MonoBehaviours where doing so makes testing simpler.

## Unity PlayMode tests

Where feasible, test:

- Quiz progression.
- Trigger interaction behavior.
- Session initialization and cleanup.
- Playback state transitions.
- Logging integration.
- Scene and state transitions.

Do not claim simulated tests prove actual Quest behavior.

## Manual XR testing

Provide checklists for:

- XR Device Simulator.
- Controller input.
- Stethoscope grabbing.
- Tip and zone alignment.
- Spatial audio.
- Haptics.
- World-space UI.
- Long-session stability.
- Quest Android build and offline operation.

## Reporting

After each phase, provide a table:

| Check | Status | Evidence |
|---|---|---|
| Compilation or syntax | PASS / FAIL / NOT VERIFIED | Actual result |
| Automated tests | PASS / FAIL / NOT RUN | Command and summary |
| Manual Editor tests | PASS / FAIL / NOT VERIFIED | What was tested |
| Hardware tests | PASS / FAIL / NOT AVAILABLE | Actual device and result |
| Acceptance criteria | PASS / FAIL / PARTIAL | Evidence and outstanding issues |

Never mark a test as passed merely because the relevant code was generated.

Distinguish between code review, compilation, automated tests, Editor testing, simulator testing, and physical headset testing.

---

# 11. Performance and Offline Requirements

The primary target is standalone Meta Quest hardware. (Per §0 D1: desktop for now.)

Keep the application lightweight.

Prioritize:

- Reasonable draw calls and material complexity.
- Efficient colliders.
- Minimal unnecessary per-frame processing.
- Efficient audio asset import settings.
- Predictable audio playback.
- Appropriate texture resolution.
- Stable XR frame timing.
- Correct Android packaging.
- Offline startup and operation.

Do not promise a specific frame rate until it has been measured on the actual target device.

Avoid loading the entire dataset into memory unnecessarily.

The application should include only the curated assets required for its configured build.

Keep raw dataset files and Python dependencies outside the Unity runtime.

Verify that no runtime network dependency has been introduced.

---

# 12. Research and Documentation

Maintain these documents throughout the project.

## `docs/architecture.md`

Document:

- System overview.
- Module responsibilities.
- Scene hierarchy.
- Data flow.
- Important interfaces.
- ScriptableObject relationships.
- Audio playback flow.
- Interaction flow.
- CGVR syllabus mapping.

Explicitly map the implementation to:

1. 3D modelling and scene graph.
2. Object hierarchy and transforms.
3. Viewing pipeline and XR tracking.
4. Collision detection and zone interaction.
5. Spatial 3D audio.
6. Haptic feedback.
7. 6-DoF trackers and event-driven input.

## `docs/study-protocol.md`

Document:

- Research question.
- Experimental conditions.
- Pre-test and post-test.
- Training procedure.
- Outcome measures.
- Participant coding.
- Consent and ethics considerations.
- Potential confounders.
- Planned analysis.
- Limitations.

Mark unapproved procedures as proposed, not finalized.

## `docs/dataset-and-audio.md`

Document:

- Dataset provenance and access requirements.
- Original annotation interpretation.
- Label and position mappings.
- Audio preprocessing.
- Manifest schema.
- Known data limitations.
- Curated subset selection criteria.
- Reproducibility information.

## `docs/testing.md`

Document:

- Automated test commands.
- Test environment.
- Manual setup requirements.
- Acceptance results.
- Known failures and limitations.
- Hardware verification status.

## `README.md`

Include:

- Project overview.
- Requirements.
- Repository layout.
- Setup instructions.
- Data preparation.
- Unity project setup.
- Running the application.
- Testing.
- Quest deployment.
- Limitations.

Keep the documentation aligned with the actual implementation. Do not leave outdated instructions after architectural changes.

---

# 13. Definition of Done for Every Phase

A phase is complete only when:

1. Its agreed scope has been implemented.
2. The code is consistent with the architecture.
3. Relevant automated tests have been run.
4. Failures have been fixed or explicitly documented.
5. No unrelated existing work has been damaged.
6. Required documentation has been updated.
7. Any required manual Unity setup is explained precisely.
8. Acceptance checks are reported honestly.
9. Known limitations are documented.
10. I have been given a clear manual verification procedure.
11. I have explicitly approved moving to the next phase.

A generated script is not, by itself, proof of a completed feature.

If a required tool, dataset, package, Editor operation, or physical device is unavailable, explain the limitation and provide the best safe next step. Never invent successful test results.

---

# 14. Git and Change Management

Use the existing Git workflow where one is already established. (Per §0 D6: no commits for now.)

- Inspect the current branch before making changes.
- Keep changes focused on the approved phase.
- Do not discard unrelated user changes.
- Avoid committing generated datasets, session logs, Unity cache folders, or unnecessary binary assets.
- Provide a concise summary of files changed.
- Suggest a commit message when a phase is verified.
- Do not create commits, push branches, or open pull requests without my approval unless I explicitly authorize that workflow.

If a phase becomes too large, divide it into smaller independently testable changes while remaining within the approved phase.

---

# 15. Decision-Making Rules

When a technical detail is missing:

1. Inspect the available files and environment first.
2. Consult relevant installed package documentation when needed.
3. Identify whether the decision affects architecture, correctness, research integrity, or project scope.
4. Recommend the simplest appropriate option.
5. Ask me before making consequential or irreversible decisions.

Do not ask me questions whose answers can be established by inspecting the repository.

Do not ask for approval for every trivial implementation detail. Use reasonable defaults for low-risk decisions and document them.

However, ask before:

- Adding external packages or assets.
- Changing the core research question.
- Changing the dataset-label interpretation.
- Changing experimental conditions.
- Introducing a substantial new architecture.
- Removing existing functionality.
- Making destructive repository changes.

If a requirement is technically infeasible, explain why, propose alternatives, and wait for approval when the alternative changes scope.

---

# 16. Working Cycle

For every phase, follow the same disciplined cycle:

**Inspect → Propose → Obtain approval → Implement → Test → Document → Report → Wait for approval.**

The goal is not to generate the maximum amount of code as quickly as possible. The goal is to build a reliable, maintainable, research-ready VR application whose behavior can be demonstrated, tested, and explained during the CGVR project evaluation.
