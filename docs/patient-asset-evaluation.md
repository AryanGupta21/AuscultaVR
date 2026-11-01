# Patient asset evaluation

> Milestones 0 and 1 of the patient realism upgrade, 2026-11-01. Nothing was replaced or downloaded.
> Figures come from each source's published metadata; **no mesh has been inspected in Unity yet.**

## Milestone 0: audit

| Item | Finding |
|---|---|
| Git | clean on `visual-transformation`, 3 commits ahead of `origin`; this file is the checkpoint |
| Patient | Rocketbox `Male_Adult_01`, 7,436 triangles, baked static by `PatientBuilder` |
| Gown | No mesh. Painted by `GownPainter` onto one surface, keeping the polo silhouette |
| Anatomy | HRA lobes, trachea and bronchi merged by lobe; BodyParts3D bones. Fitted by measuring the skin, so a new body refits automatically |
| Zones | Found by raycasting the body, so they move with a new body. Identity and mapping are in assets that do not change |
| Reveal | `RevealLit` wraps URP Lit. A separate gown would need the same shader |
| Tools | No Blender or MakeHuman installed |

## The deciding requirement

The chest piece must touch real skin, and a real gown must sit over it. So the patient needs **a
modelled bare torso**. Clothing fused into one scan has no skin beneath it, and that rules out most
of the realistic scans, however good they look.

No suitable gown exists among free downloads: Sketchfab searches for hospital, patient and medical
gowns returned nothing usable. The gown has to be built for this body.

## Candidates

| Attribute | A. Realistic Old Russian Guy | B. James | C. MakeHuman / MPFB2 | D. Joe |
|---|---|---|---|---|
| Source | [Sketchfab](https://sketchfab.com/3d-models/realistic-old-russian-guy-animated-6b8009a6e4f747f59ccadb121adc3679), jungle_jim | [Sketchfab](https://sketchfab.com/3d-models/james-realistic-male-character-3d-model-394c101990a54fa0adfc71d3d967fa2e), jondavila98 | [Blender extension](https://extensions.blender.org/add-ons/mpfb/) | [Sketchfab](https://sketchfab.com/3d-models/joe-realistic-human-3d-model-2a108401fe5547409a3ad666b9b7d6b3), arjunpkrishna |
| Licence | CC BY | CC BY | Bundled assets and exports CC0; code GPLv3 | CC BY |
| Format | GLB via Sketchfab | GLB via Sketchfab; `.blend` listed | Your choice from Blender | GLB via Sketchfab |
| Download size | 121 MB | 25.5 MB | Blender plus extension | 22.2 MB |
| Triangles | 53,891 | 61,128 | Configurable | 53,360 |
| Textures | 4K, 18 textures, 16 materials | 4K, 4 textures, 3 materials | Modest bundled skins | 2K, 20 textures, 12 materials |
| Rig | Yes: animated | Not stated; preview is T-pose | Yes: built in | Separate rigged version on request |
| Bare torso | **Yes, shirtless in preview** | **Yes, in underwear** | **Yes** | T-shirt; skin beneath unknown |
| Clothing | Separate, to confirm | Underwear only | Separate meshes | Separate, to confirm |
| Face, from preview | Strong: aged, individual | Good; bald, gaunt | Weakest: plain and generic | Good but game-like |
| Unity | glTFast is installed | glTFast; no rig means extra work | FBX or GLB | glTFast; multi-material |
| Sign-in | Sketchfab account needed | Sketchfab account needed | None | Sketchfab account needed |
| Verdict | **Recommended** | Reserve, if A fails | Fallback with no account and no licence worry | Rejected: skin under shirt unknown |

### Rejected

| Asset | Why |
|---|---|
| Renderpeople Eric, other rigged scans | Clothes fused to the body; no chest skin. The listing also carries a NoAI notice, and its licence label differs between sites |
| Full Body Scan, Mixed Adult Male, Just Man | Clothed scans; same problem |
| Male surgical doctor scan | Clothed, and a doctor, not a patient |
| MetaHuman | Reported as usable in other engines since 2025, but it needs Unreal Engine to export and is a heavy, separate pipeline; Epic's licence text not read |
| Unity digital humans | Not checked; those demos target HDRP, and this project uses URP |
| Ready Player Me | Reported shut down in 2026, and stylised |
| Mixamo | Needs an Adobe account; licence page could not be read |
| More Rocketbox avatars | Same geometry limit as the current patient |

## Risks in the recommendation

- Candidate A's page says he "looks a bit like" a named real person. It's a passing remark, but check
  you are comfortable with that, and that the page's licence still holds.
- A is an older man, which suits a respiratory patient but changes who the study shows. Check with
  Dr Soumya.
- A is 121 MB. Textures may need downsizing, and the repository will grow.
- CC BY requires credit in the application and `third_party/SOURCES.md`.

## Candidate A: inspection of the downloaded file

Outcome: adopted on 2026-11-01. The inspection below was done before import. In Unity the imported root carries a 1.18 scale, which the build sets back to 1 for the true 1.67 m height.

Inspected on 2026-11-01 from the GLB's own structure and shaded renders of its geometry. Not yet
imported into Unity, so nothing here shows how it looks under the project's lights.

File: `third_party/originals/sketchfab/realistic_old_russian_guy_animated.glb`, 121,139,052 bytes,
SHA-256 `8dd8cbdceb3210de2f6074cb5af3eaa8f2d339c36a599d031ae5df2f22cf2b43`. The file names Jungle Jim
as author and CC-BY-4.0 as licence, matching the page.

| Check | Result |
|---|---|
| Geometry | 53,891 triangles across 16 meshes; 167.3 cm tall; centimetres, Z-up, faces −Y, patient's left is +X |
| Bare torso | Yes. Separate skin meshes for head, body, arms and legs. Pectorals, nipples, sternum line, spine and shoulder blades are modelled; no holes or painted clothing on the chest or back |
| Body detail | Torso is only 3,892 triangles but shades smoothly. Rib and clavicle relief is soft |
| Chest size | About 38 cm wide and 31 cm deep at nipple level; a heavy build with a rounded belly |
| Clothing | Shorts are separate (Trim, Pants, Waistband). No shirt. Waistband alone is 10,048 triangles |
| Rig | One skin, 102 joints, Character Creator `CC_Base_*` names. Arms held out and down, so it can be posed seated |
| Face | Separate eyes, lashes, teeth and tongue; 148 blend shapes; one 316-channel animation |
| Textures | 17 images, 53 MB: 4096 px skin, eyes, nails and lashes; 2048 px clothing; 1024 px mouth |
| Materials | 16. No skin normal or roughness map. Head, body and arm skin have metallic 0.32, which is wrong for skin and will be set to 0 |
| Dependencies | No required glTF extensions |

Work this creates: a new seated pose using `CC_Base_*` bones, new skin materials, a new gown fitted
to this heavier body, and a refit of the anatomy and all seven zone positions. The blend shapes and
animation are not needed, because the patient is baked to a static mesh.

## Plan for the gown

Build it as a separate mesh from the chosen body: copy the torso surface, offset it outward, add
shaped folds, and cut real openings. Blender would make this better, and you have approved it where
genuinely needed. Static, with no cloth simulation.

Chest access is the hard part. To keep all seven points on real skin with dignity, the proposal is a
gown worn loose and open at the back, with the front folded down to mid-chest during the examination.
Whether that looks natural can only be judged on the real mesh.

## Sources

[Sketchfab API](https://api.sketchfab.com/v3/search), [MPFB](https://extensions.blender.org/add-ons/mpfb/), [MPFB licence report](https://www.cgchannel.com/2025/03/check-out-open-source-blender-character-generation-plugin-mpfb-2), [MakeHuman licence FAQ](https://static.makehumancommunity.org/oldsite/faq/can_i_sell_models_created_with_makehuman.html), [Renderpeople Eric](https://sketchfab.com/3d-models/eric-rigged-001-rigged-3d-business-man-a46bc9f67aaa415bb4f3241eef900e7f), [MetaHuman licence report](https://digitalproduction.com/2025/06/05/metahumans-graduate-ready-for-unity-godot-and-the-fab-cash-register/), [Ready Player Me](https://en.wikipedia.org/wiki/Ready_Player_Me)

## Premium simulator brief: Milestone 0 audit (2026-11-01)

Direction: seated patient, reviewed in an isolated scene before any production replacement. The
reclining proposal is dropped.

| Item | State |
|---|---|
| Checkpoint | Local tag `checkpoint/before-premium-simulator` at `6c86f6d`; tree clean; 6 commits ahead of origin, not pushed |
| Research data | Manifest, split and all 55 clips match the baseline hashes |
| Quiz, Study and pipeline code | No change since `99c60d6`. `ZoneAudioPlayer.cs` has the earlier rolloff and clip-end changes |
| Production patient | Candidate A is already in production at `6c86f6d`, ahead of this brief's review gate. The user judged it worse than the Rocketbox patient |
| Gown | None. The painted gown is removed; a separate mesh is still to build |
| Anatomy | Five lobes, trachea, bronchi, ribs, sternum, clavicles, scapulae and thoracic spine are real meshes. Hierarchy has `ThoracicSpine` where the brief says `VertebralColumn` |
| Zone mapping | `AnatomyMapping.asset` is configurable; its table is an unreviewed draft |
| Stethoscope | Primitive discs and a rigid tube that does not follow placement. Needs modelled parts and a curve |
| Hand | None. The Rocketbox original keeps rigged MIT hands and is a candidate for the clinician arm |
| Tools | Blender is not installed. It is not needed for the evaluation |

Candidate A's known defects at `6c86f6d`, from production views: hands held in the air, arms tucked
stiffly against the body, a rigid upright spine, feet hanging, plain skin shading, and no hair.

Open points for the user:

- The brief requires proper hair geometry, and Candidate A is bald.
- Rhonchi demonstrations need licensed audio from outside the study dataset. None has been sourced.

## Premium simulator brief: Milestone 1, Candidate A seated evaluation (2026-11-01)

Built by **AuscultaVR → Build Patient Evaluation Scene** into
`Assets/_Project/Scenes/Evaluation/PatientEvaluation.unity`, with the same couch, room, lights and
volume as the Trainer. It is not in the build settings and the production patient is unchanged.
Pictures: `docs/screenshots/evaluation/`. All were reviewed as Editor camera captures, not on a
display by a person.

| Check | Result | Finding |
|---|---|---|
| Skeleton | PASS | Spine, neck, shoulders, arms, hands and fingers all posed with the `CC_Base_*` bones |
| Seated pose | PASS | Slight slump, lowered shoulders, hands resting on thighs, curled fingers. A clear improvement on production |
| Metallic | PASS | 0 on all skin |
| Skin | PARTIAL | Smoother and less waxy with estimated detail normals, but evenly coloured, slightly orange, and short of real skin. No subsurface scattering |
| Face | PARTIAL | Believable aged adult at the working distance; soft and doll-like in close-up |
| Hair | FAIL | Bald. The brief's hair criterion is unmet |
| Chest and back | PASS | Clean surfaces. Detail is soft, and the heavy chest hides rib landmarks |
| Build | PARTIAL | Heavy, short neck, large upper arms. This comes from the model and cannot be posed away |
| Couch contact | PASS | Rests on the cushion; feet hang, normal for an examination couch |
| Camera compatibility | NOT VERIFIED | Fixed test views only; the five presets were not run with this pose |

The detail normals are estimated from the colour texture. They are a shading aid and do not show
measured skin relief.

**Recommendation:** usable if a bald, heavy, older patient is acceptable; it will not reach the look
of the reference image. Pose and shading are close to what this asset can give.

## Premium simulator brief: slim MakeHuman evaluation (2026-11-01)

Chosen by the user after Candidate A's review. Built by **AuscultaVR → Build Slim Patient Evaluation
Scene** into `Assets/_Project/Scenes/Evaluation/SlimPatientEvaluation.unity`, with the same relaxed
pose code, room, lights and volume. The production patient is unchanged. Pictures:
`docs/screenshots/evaluation/slim-*.png`, reviewed as Editor camera captures.

Settings: male, age 0.6, muscle 0.42, weight 0.38, proportions 0.62, height 0.55; race 45 % Asian,
45 % Caucasian, 10 % African; `game_engine` rig; 1.74 m; 37,326 triangles; 2K skin.

| Check | Result | Finding |
|---|---|---|
| Build | PASS | Slim, ordinary adult proportions; ribs and chest landmarks far less hidden |
| Seated pose | PASS | Same relaxed pose works through a name map; forearm has no twist bones |
| Hair | PASS | Real hair mesh; alpha-cut edge at the hairline |
| Face | PARTIAL | Plausible and generic at working distance, plain up close. Eyes read slightly red |
| Skin | PARTIAL | Pale and even; 2K against Candidate A's 4K, with estimated detail normals |
| Chest and back | PASS | Clean, with nipples, clavicle and spine shading |
| Couch contact | PASS | Rests on the cushion; feet hang |
| Licence | PASS | CC0 listed for all 94 pack assets |
| Five camera presets, zones, anatomy fit | NOT VERIFIED | Fixed test views only |

**Recommendation:** adopt this body over Candidate A. It meets the build and hair requirements, and
the remaining faults are in materials rather than the model.

Fault found on the way: re-saving a changed mesh with `CopySerialized` left stale GPU data, drawing
missing or scrambled surfaces. `SaveMesh` now reloads the mesh from disk.

**Adopted 2026-11-01.** The slim body replaced Candidate A in production. Candidate A and the
evaluation scenes were removed from the project; its original stays in `third_party/originals/`, and
its pictures in `docs/screenshots/evaluation/`. Eyes and skin were tinted, and the elbows moved
forward because the guard on zone placement showed the arms covering the lateral zones.
