# Third-party assets

Unmodified originals are kept in `third_party/originals/`, which git ignores. Files in
`unity/AuscultaVR/Assets/_Project/Art/ThirdParty/` are the versions the project uses. All were
downloaded on 2026-10-31.

| Asset | Creator and source | Licence | Used as | Changes |
|---|---|---|---|---|
| `VH_M_Lung.glb` v1.2 | HuBMAP Human Reference Atlas, from the Visible Human Male (NLM). [Library](https://hubmapconsortium.github.io/ccf/pages/ccf-3d-reference-library.html), [file](https://github.com/hubmapconsortium/ccf-releases/tree/main/v1.2/models) | CC BY 4.0 | Lobes, trachea, main and lobar bronchi | Segments merged into lobes at build time; scaled uniformly to fit |
| `partof_BP3D_4.0_obj_99.zip` | BodyParts3D, Database Center for Life Science. [Archive](https://dbarchive.biosciencedbc.jp/data/bodyparts3d/LATEST/) | CC BY-SA 2.1 Japan | Rib cage, sternum, clavicles, scapulae, thoracic spine | 57 parts merged into 5 OBJ files; metres, Y-up. **Share-alike applies to these derived meshes.** |
| `Male_Adult_01` | Microsoft Rocketbox, commit `0943055db6ec570bcef9f2c8b41c9e5467c808f9`. [Repository](https://github.com/microsoft/Microsoft-Rocketbox) | MIT | Patient | TGA converted to PNG; posed seated and baked to a static mesh at build time; shirt and shorts repainted as gown and trousers by `GownPainter` into `Art/Patient/` |
| `terrazzo_tiles`, `white_plaster_02`, `hospital_room` | Poly Haven. [Site](https://polyhaven.com/) | CC0 | Floor and wall surfaces. HDRI downloaded, not used in the current scene | Tinted in the material |

Evaluated, not yet used in the project: [Realistic Old Russian Guy (animated)](https://sketchfab.com/3d-models/realistic-old-russian-guy-animated-6b8009a6e4f747f59ccadb121adc3679) by Jungle Jim, CC BY 4.0, downloaded 2026-11-01. If it replaces the patient, credit it here and in the application.

## Required credits

- BodyParts3D, © The Database Center for Life Science licensed under CC Attribution-Share Alike 2.1 Japan.
- Browne K. et al. (2022) HuBMAP CCF 3D Reference Object Library. CC BY 4.0.
- Gonzalez-Franco M. et al. (2020) The Rocketbox Library and the Utility of Freely Available Rigged Avatars. Frontiers in Virtual Reality. DOI 10.3389/frvir.2020.561558. Copyright (c) 2020 Microsoft, MIT License.

## Package

`com.unity.cloud.gltfast` 6.20.0, from the Unity registry, to import the GLB in the Editor.

## Note

The anatomy and patient come from different bodies and are scaled to fit. Alignment is an
educational approximation until medically reviewed.
