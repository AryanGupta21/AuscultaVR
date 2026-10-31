# Visual transformation: audit, asset inventory and plan

> **PROPOSED, 2026-10-31.** Milestones 0 and 1 of the visual brief. Nothing here has been downloaded,
> installed or changed in Unity. Implementation waits for the decisions in the last section.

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
