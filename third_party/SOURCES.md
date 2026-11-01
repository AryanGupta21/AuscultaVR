# Third-party assets

Unmodified originals are kept in `third_party/originals/`, which git ignores. Files in
`unity/AuscultaVR/Assets/_Project/Art/ThirdParty/` are the versions the project uses. All were
downloaded on 2026-10-31 unless stated.

| Asset | Creator and source | Licence | Used as | Changes |
|---|---|---|---|---|
| `VH_M_Lung.glb` v1.2 | HuBMAP Human Reference Atlas, from the Visible Human Male (NLM). [Library](https://hubmapconsortium.github.io/ccf/pages/ccf-3d-reference-library.html), [file](https://github.com/hubmapconsortium/ccf-releases/tree/main/v1.2/models) | CC BY 4.0 | Lobes, trachea, main and lobar bronchi | Segments merged into lobes at build time; scaled uniformly to fit |
| `partof_BP3D_4.0_obj_99.zip` | BodyParts3D, Database Center for Life Science. [Archive](https://dbarchive.biosciencedbc.jp/data/bodyparts3d/LATEST/) | CC BY-SA 2.1 Japan | Rib cage, sternum, clavicles, scapulae, thoracic spine | 57 parts merged into 5 OBJ files; metres, Y-up. **Share-alike applies to these derived meshes.** |
| `realistic_old_russian_guy_animated.glb` | Jungle Jim. [Source](https://sketchfab.com/3d-models/realistic-old-russian-guy-animated-6b8009a6e4f747f59ccadb121adc3679), downloaded 2026-11-01 | CC BY 4.0 | Patient | `tools/prepare_patient_model.py` removes blend shapes and animation and splits out textures; scene posed seated and baked to a static mesh at build time; skin metallic set to 0 |
| `terrazzo_tiles`, `white_plaster_02`, `hospital_room` | Poly Haven. [Site](https://polyhaven.com/) | CC0 | Floor and wall surfaces. HDRI downloaded, not used in the current scene | Tinted in the material |

## Required credits

- BodyParts3D, © The Database Center for Life Science licensed under CC Attribution-Share Alike 2.1 Japan.
- Browne K. et al. (2022) HuBMAP CCF 3D Reference Object Library. CC BY 4.0.
- "Realistic Old Russian Guy (animated)" by Jungle Jim (https://sketchfab.com/jungle_jim), CC BY 4.0, https://creativecommons.org/licenses/by/4.0/. Modified: posed, baked and retextured settings.

These credits must also appear in the application. There is no credits screen yet; add one with the Phase 6 menu.

Evaluation only: `Art/Evaluation/*_detail_normal.png` are computed by `PatientEvaluationBuilder` from the Sketchfab colour textures, so the same CC BY credit applies.

## No longer used

`Male_Adult_01` from Microsoft Rocketbox (MIT) was the previous patient. Its original stays in `third_party/originals/rocketbox/`.

## Package

`com.unity.cloud.gltfast` 6.20.0, from the Unity registry, to import the GLB in the Editor.

## Note

The anatomy and patient come from different bodies and are scaled to fit. Alignment is an
educational approximation until medically reviewed.
