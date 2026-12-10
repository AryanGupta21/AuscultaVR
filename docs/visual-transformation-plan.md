# Visual transformation: audit, asset inventory and plan

> Plan approved 2026-10-31, with the decisions recorded as D12 in `CLAUDE.md`. Milestones 0 to 6 are
> implemented on the `visual-transformation` branch; see "Status" at the end. Asset sources:
> `third_party/SOURCES.md`.

## Safe starting point

| Item | State |
|---|---|
| Git | clean tree on `main` at `99c60d6`, pushed to `origin` (341 files, no dataset files) |
| Dataset baseline | SHA-256 of the manifest, the split and all 55 WAVs recorded, to prove they are unchanged at the end |
| Test baseline | EditMode 142, PlayMode 34, Python 94 |
| Hardware | Apple M4, Metal, linear colour |
| Rendering | URP 17.6.0 PC asset, HDR on, 4 shadow cascades. Shader Graph is present as a dependency |
| Tools missing | Blender, any glTF importer in Unity |

## What the audit means for the brief

| Area | Finding | Consequence |
|---|---|---|
| Patient | `ProceduralMeshes` lofted body, faceless, no rig | Replace. It has no internal anatomy, so a reveal has nothing real to show |
| Zones | `TrainerContentBuilder` finds zones by raycasting a mesh. Seven `ZoneTrigger`s, one per asset | Reusable. A new body needs a baked collider. Zone meaning stays, but **world coordinates will change**, because the skin moves |
| Stethoscope | `StethoscopeMouseDriver` and `StethoscopeTip` are already separate | Keep. Add a visual and smoothing only. No new input layer is needed yet |
| Feedback | `IContactFeedback` exists | Highlights can be another implementation |
| Quiz and conditions | One `QuizController`, stages behind `IQuizStage` | Anatomy can live only in the 3D stage, so the audio-only scene cannot get it by accident |
| UI | One uGUI `QuizPanel`, legacy `Text`, no menu | Redesign presentation only. Tests read `QuizPanel`, so keep its API |
| Environment | Floor, one light, default sky | Rebuild, including reflection and ambient setup |

## Conflicts in the brief that need a decision

1. **Anatomy changes the experiment.** If the 3D training gains a reveal and lobe highlights, the
   comparison is no longer only positioned audio against plain audio. The brief also says not to
   change conditions without approval. Proposal: a `SessionConfig` flag, on for free listening,
   off for Training (3D) until the guide decides.
2. **A waveform is an answer hint.** Crackles and wheezes can be visible in a waveform. Proposal:
   never show it for an unanswered question or in a test. Free listening, and after Submit in
   training, only. Audio-only training needs the same rule.
3. **Training feedback must match.** Explanations added in 3D training need an equal version in
   audio-only training, without the anatomy.
4. **A volume control changes the stimulus.** It needs a fixed level during tests. The 4 dB
   difference needs a decision backed by a measurement, not a silent fix.
5. **Phase 5 is frozen and Phase 6 is unapproved.** Milestone 7 cannot start until both are settled.
   Settled 2026-11-30: Phase 5 approved, Phase 6 proposal approved and implemented.
6. **Realism has a ceiling.** Free rigged humans do not reach the reference quality in the brief.
   See the patient candidates below.

## Asset inventory

Verified from source pages or repository metadata. No candidate has been inspected in Unity.

| Need | Candidate | Licence | Format, size | Assessment |
|---|---|---|---|---|
| Lungs, lobes, bronchi, trachea | HRA / HuBMAP `VH_M_Lung.glb` v1.2 | CC BY 4.0, citation requested | GLB, 6.4 MB | **First choice.** From the Visible Human Male. Lobes and intrapulmonary bronchi confirmed for later versions; v1.3 notes say the trachea and main bronchi were removed then, so v1.2 should have them, **to confirm on inspection** |
| Heart (optional) | HRA `VH_M_Heart.glb` | CC BY 4.0 | GLB, 4.1 MB | Optional, same body |
| Rib cage, sternum, clavicles, spine | BodyParts3D | CC BY-SA 2.1 Japan | OBJ per part, 99%-reduced package about 121 MB | **First choice.** Not in the HRA list. Share-alike applies to these meshes, so keep them apart and credit them |
| Rib cage, alternative | Z-Anatomy | CC BY-SA 4.0 | `.blend`, FBX | Named parts, based on BodyParts3D. The `.blend` needs Blender. Lobes and ribs not confirmed |
| Patient, option A | Microsoft Rocketbox, `Adults` | MIT, citation suggested | FBX with textures. Whole repo about 4 GB, so take one avatar only | Rigged, used in research labs. Described as "relatively low-poly". Clothed; no gown or bare-torso avatar confirmed. The `Medical_*` avatars are likely staff, not patients |
| Patient, option B | MakeHuman | Exports and bundled assets CC0 | Needs the app installed | Parametric proportions, bare torso possible, plainer skin. Third-party community assets carry their own licences |
| Room textures, lighting | Poly Haven | CC0 | Textures, HDRIs | Tile floor candidates found. No clinical-specific set |
| Examination couch | None verified | - | - | No free model with a clear licence found; most are paid or unclear. Sketchfab was not searched with its licence filter. Proposal: refine the procedural couch with real materials |

**Rejected:** random CGTrader and TurboSquid models (paid, or AI-generated and unclear), and sites
with no visible licence. Sketchfab and BlenderKit may need sign-in, which I would not bypass.

**Fit:** the lungs and ribs come from different datasets and a different body from the patient, so
they will be scaled to fit. Positions will be approximate, and this will be documented.

## Proposed zone to anatomy mapping

Draft only. The sources found were mostly study aids, so this needs checking against a textbook
such as Bates' or by the guide. Several zones overlie more than one lobe.

| Zone | Highlight | Note |
|---|---|---|
| `trachea` | Trachea | Depends on the v1.2 mesh |
| `anterior-left` | Left upper lobe | |
| `anterior-right` | Right upper lobe | Right middle lobe is lower, near the 4th intercostal space |
| `posterior-left` | Left upper and lower lobes | Zone lies between the shoulder blade and spine; shown as a shared region |
| `posterior-right` | Right upper and lower lobes | As above |
| `lateral-left` | Left lower lobe, part of upper | Approximate |
| `lateral-right` | Right middle and lower lobes | Approximate |

ICBHI records side and surface only, so a highlight shows where the zone sits, **not** where the
recorded sound arose.

## Technical approach

- **Reveal:** an opaque Shader Graph on the skin with a dithered alpha clip around a world-space
  contact point, fed by a global shader value. It avoids transparency sorting. Anatomy is real
  geometry inside the body.
- **Layers:** `PatientVisualController` toggles renderers; `AnatomyMappingSO` holds the table above.
- **Patient posture:** set in Unity from the humanoid rig, then baked into a mesh for the collider.
- **Protection:** anatomy components exist only in the Trainer scene, and a new test asserts that
  `AudioOnlyBaseline` contains none.

## Milestones

| # | Work | Gate |
|---|---|---|
| 2a | Import one patient candidate and the lungs; screenshots for comparison | You choose the patient |
| 2b | New patient, posture, seven zones re-placed, room, lighting | Tests pass, zone mapping unchanged |
| 3 | Lungs, ribs, hierarchy, layer controls | Anatomy review |
| 4 | Reveal shader and highlights | Screenshots, frame time measured |
| 5 | Stethoscope model, markers | Manual check |
| 6 | UI redesign, waveform under the rules above | Manual check |
| 7 | Phase 6 flow | Only after Phases 5 and 6 are approved |
| 8 | Full validation, dataset hashes, offline check | Report |

## Decisions needed

1. Create a `visual-transformation` branch, and may I commit checkpoints there (D6 says no commits)?
2. Approve the first downloads: one Rocketbox adult avatar, `VH_M_Lung.glb`, the BodyParts3D rib
   parts, and Poly Haven textures. Sizes are confirmed before each one.
3. Approve the package `com.unity.cloud.gltfast` for GLB import, and Blender only if needed later.
4. Anatomy visuals in Training (3D): keep off until the guide decides, or turn on now?
5. Accept that zone world positions move with the new body, keeping their meaning?

## Sources

- [HRA 3D Reference Object Library](https://hubmapconsortium.github.io/ccf/pages/ccf-3d-reference-library.html), [releases](https://github.com/hubmapconsortium/ccf-releases), [NIH 3D lung entry](https://3d.nih.gov/entries/3DPX-020974)
- [BodyParts3D README](https://dbarchive.biosciencedbc.jp/data/bodyparts3d/20100816/README_e.html)
- [Z-Anatomy](https://github.com/LluisV/Z-Anatomy)
- [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox)
- [MakeHuman licence FAQ](https://static.makehumancommunity.org/oldsite/faq/can_i_sell_models_created_with_makehuman.html)
- [Poly Haven](https://polyhaven.com/)

## Status (2026-10-31)

| Milestone | State |
|---|---|
| 2 Patient, room | Patient replaced on 2026-11-01 with a slim MakeHuman body (`docs/patient-asset-evaluation.md`), posed seated and baked static. A separate gown mesh is worn lowered to the waist. Room is procedural with CC0 surfaces |
| 3 Anatomy | Done. Five lobes, trachea, main and lobar bronchi, rib cage, sternum, clavicles, scapulae, thoracic spine |
| 4 Reveal | Done, reworked 2026-11-01. `AuscultaVR/RevealLit`: dithered clip of the skin facing the viewer only, so its dark inner face stays behind the lungs and the room never shows through. Arms stay whole; bones show only inside the reveal; ribs thin in the combined view |
| 5 Stethoscope, markers | Done. Default, hover, contact, active and completed states; contact shadow; smoothed movement. Clinician hand and coat sleeve added 2026-11-01: shown only while the chest-piece is placed, in free listening and sessions alike. The hand gives no information about the sound. Stethoscope rebuilt 2026-11-02: turned chest-piece, diaphragm, retaining ring, stem and barb, Y-yoke, ear tubes and tips, all generated. The tubing is a curve redrawn each frame, not a cloth simulation: it hangs to an off-screen point while in use, stays above 0.8 m to clear the lap, and lies on the couch at rest with the diaphragm up |
| Final polish | Done 2026-11-03. Rounded boxes were inside out, so couch and room equipment showed only unlit undersides; fixed, with a test. Key light 6.5 to 5, couch paper and coat toned down, fine low-contrast landmark rings. Gown re-draped: longer back resting on the seat, shorter hips, fold reduced, trimmed before the backrest. Hand gains its nails, the thumb tucks round the chest-piece, narrower sleeve set further to the side. The camera was not changed |
| Production lighting and textures | Done 2026-11-07. `RenderQuality` sets 4096 spot-shadow atlas, HDR grading and higher-quality AO on every build. Lights: soft ceiling key, cool fill, rim from behind, faint floor bounce. Grading: ACES, slight cool white, low bloom on lamp panels, faint vignette; no depth of field or grain. `SurfaceTextures` generates tileable normal maps (vinyl, twill, gown weave, paper, brushed steel) committed in `Art/Generated`; generated meshes gained UVs and tangents. Sleeve has modelled folds. Gown re-draped with 2.5 mm thickness, shorter on the backrest side, no stretched spikes; the patient's shorts show a little at the left hip. Default camera 0.05 m lower target and 1.5 m distance so the hands clear the feature bar |
| 9 Validation | Done 2026-11-06, see `docs/validation-report.md`. Items needing a person are listed there |
| 6 UI | Medical dashboard added 2026-11-01: instructions panel, Lung Anatomy (rendered from the real lobes), Current Sound, Common Lung Sounds and a feature bar. All but instructions and the quiz panel exist only in free listening. The quiz panel and audio-only scene are not restyled. Current Sound shows state and time; it has no playback buttons, because the stethoscope controls playback |
| 7 Phase 6 flow, main menu | Done 2026-11-30 as Phase 6: Menu scene (home, setup, part introductions, results) in the same navy panel style, pause screen in both stage scenes. Screenshots in `docs/screenshots/phase6/` |

**Where anatomy appears:** only in free listening. `AnatomyVisualController` closes everything when
`TrainerController.IsFreeListening` is false; press **A** to cycle Body, Rib cage, Respiratory and
Combined. The audio-only scene contains none of it. `AnatomyVisibilityTests` enforces this.

**Waveform:** free listening only. It is also not shown after an answer in training, so both
training conditions stay identical.

### Zone coordinates

Meaning, ids, audio mapping and log values are unchanged. Patient space, metres.

Current positions, on the slim patient adopted on 2026-11-01:

| Zone | Position |
|---|---|
| `trachea` | (0.000, 1.126, 0.048) |
| `anterior-left` | (-0.091, 1.016, 0.057) |
| `anterior-right` | (0.091, 1.016, 0.057) |
| `posterior-left` | (-0.091, 0.976, -0.136) |
| `posterior-right` | (0.091, 0.976, -0.136) |
| `lateral-left` | (-0.127, 0.836, -0.087) |
| `lateral-right` | (0.127, 0.836, -0.087) |

All seven sit on bare skin. The build fails if a zone lands outside the chest, for example on an arm.
The elbows are held forward and out so the lateral points stay open from the side views.

Earlier positions, for the record:

| Zone | Before transformation | First patient | Rocketbox patient, last |
|---|---|---|---|
| `trachea` | (0.000, 1.125, front of neck) | (0.000, 1.199, -0.001) | (0.000, 1.221, -0.001) |
| `anterior-left` | (-0.090, 0.960, front) | (-0.093, 1.054, 0.063) | (-0.093, 1.076, 0.063) |
| `anterior-right` | (0.090, 0.960, front) | (0.093, 1.054, 0.064) | (0.093, 1.076, 0.064) |
| `posterior-left` | (-0.085, 0.930, back) | (-0.093, 1.014, -0.192) | (-0.093, 1.036, -0.192) |
| `posterior-right` | (0.085, 0.930, back) | (0.093, 1.014, -0.192) | (0.093, 1.036, -0.192) |
| `lateral-left` | (-side, 0.860, -0.030) | (-0.173, 0.914, -0.086) | (-0.173, 0.936, -0.086) |
| `lateral-right` | (side, 0.860, -0.030) | (0.160, 0.914, -0.086) | (0.160, 0.936, -0.086) |

Automated checks confirm each zone plays its own clips and can be reached from its preset view.
**Each zone still needs checking by a person.**

### Limits

- The patient has about 38,000 triangles and a 2K skin. Its normal map is estimated from the colour
  texture, so it is a shading aid, not measured relief. The face is plain in close-up.
- The gown is a separate static mesh draped by Blender's cloth solver (`tools/drape_gown.py`) on the
  seated body, worn lowered to the waist so all seven zones stay on skin. It has no sleeves or ties,
  and the back is more crumpled than the front. Arms were left out of the cloth's collider so it falls
  under the hands, so the hands rest on it without a true contact fit. His upper body is bare; **the
  presentation still needs Dr Soumya's review.** Hidden shorts are a stock outfit cut down.
- Re-running the drape needs Blender, and its result can change between runs. If the pose changes,
  export the body again (AuscultaVR → Export Body For Gown Drape) and redrape.
- The patient's feet hang above the floor from the 50 cm couch.
- The tubing is a rigid mesh that moves with the chest-piece, so it can clip the thigh or gown.
- The clinician's hand is one baked grip fixed to the chest-piece, baked from the patient's body model
  (`ClinicianHandBuilder`). It does not bend to the body. It stays clear of the skin at six zones and
  reaches about 4 mm into the neck at `trachea` (13 of 1,862 vertices). Its wrist does not flex; the
  sleeve turns with the camera, can pass through the thigh, and has no real shoulder.
- The monitor is deliberately off, so that no vital signs are invented.
- Lungs, ribs and patient come from different bodies. The rib cage is scaled to the chest; the lungs
  are scaled uniformly and sit at the top of the ribs. The airway and lungs are moved 2.2 cm back so
  the trachea stays inside the neck, and the skeleton's top is set 4 cm above the rig's clavicle bone
  to match the collarbone on the skin. Skeleton depth fits at 80 % of the chest. The lungs are scaled
  per axis to fill the rib cage (x 0.98, y 1.07, z 0.69), so they are flattened front to back by
  about 30 % against their source shape; the airway shares that scale. By vertex samples, lungs,
  airway, ribs, sternum and clavicles are inside the skin; a small part of the shoulder blades
  (63 of 1,508 samples) and spine (6 of 1,562) reaches it, and bones are clipped outside the reveal
  so it cannot show. **Educational approximation, not medically
  reviewed.** The zone to lobe table above is still a draft.
- The highlight never shows where a recorded sound arose.
- Common Lung Sounds is disabled: no licensed demonstration clips are installed, and the 55 study clips
  must not be used, because labelled demos would reveal study answers. Rhonchi is not a study class.
- Pose is baked, so there is no breathing or other motion.
- The reveal edge is a dither, which shows as a fine dot pattern when close. At the lateral zones it
  shows little, because only the edge of the lung lies under them. The arm limit assumes the patient
  stays centred on x = 0 with no rotation.
- Camera: closer views adopted 2026-11-01, at 41 degrees, orbiting 8 cm above the chest centre. Start
  338/12 degrees at 1.4 m; front and back 1.35 m; sides 1.3 m; full patient 2.4 m; zoom 0.6 to 2.45 m.
  Head to waist fills 61 to 68 % of the view height in the close views.
- Audio level: the closer camera allowed rolloff `minDistance` to return from 1.25 m to the 1.0 m it
  had before this work. Calculated 3D level against the 2D clip at the start view: **-2.3 to -3.8 dB**
  across the seven zones, about the -3.3 dB of the Phase 4 design. In the full-patient view it is
  about -7 to -8 dB. Not measured at the headphones.
- Frame rate not established: the Editor throttled itself while unfocused. Render thread time was
  about 1.5 ms at 1316x889 on an Apple M4, with about 146,000 triangles in the anatomy view.

### Refinement (2026-10-31)

Camera: 41 degree lens, start view at a front three-quarter angle. Keys 1 anterior, 2 posterior,
3 left, 4 right, 5 full patient, R start view. `PanelViewportShift` keeps the view centred left of
the panel. Screenshots: `docs/screenshots/`.

Reveal: radius 17 cm, softness 0.28, skin opens to 98.5%. Ribs thin by 62% inside the local reveal so
the lungs can be seen, and stay solid in the Rib cage and Combined views. All are fields on
`AnatomyVisualController`, so they can be tuned in the Inspector.

