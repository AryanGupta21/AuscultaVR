using System.Collections.Generic;
using System.Linq;
using System.IO;
using AuscultaVR.Anatomy;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using AuscultaVR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Rebuilds the patient, couch and stethoscope assets and places them in the Trainer scene.
    /// Safe to run again: it replaces what it made and leaves everything else in the scene alone.
    /// Zones are placed by raycasting onto the body mesh, so they stay on the skin if it changes.
    /// </summary>
    public static class TrainerContentBuilder
    {
        public const string BodyLayer = "PatientBody";
        public const string ZoneLayer = "AuscultationZone";
        public const string TipLayer = "StethoscopeTip";

        const string ArtRoot = "Assets/_Project/Art";
        const string MeshFolder = ArtRoot + "/Meshes";
        const string MaterialFolder = ArtRoot + "/Materials";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        internal const string ScenePath = "Assets/_Project/Scenes/Trainer.unity";
        internal const string AudioOnlyScenePath = "Assets/_Project/Scenes/AudioOnlyBaseline.unity";
        internal const string BootstrapScenePath = "Assets/_Project/Scenes/Bootstrap.unity";
        internal const string ObjectsFolder = "Assets/_Project/ScriptableObjects";
        internal const string SessionFolder = ObjectsFolder + "/SessionConfigs";
        const string TrainingSession3D = "Training_Positioned3D";
        const int TrainingQuestions = 16;
        const int TestQuestions = 12;
        internal const string ControlsPath = "Assets/_Project/Settings/AuscultaVRControls.inputactions";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";

        internal const string ContentRootName = "TrainerContent";
        const string RoundedSpritePath = "Assets/_Project/Art/UI/Rounded.png";
        const string PolyHaven = "Assets/_Project/Art/ThirdParty/PolyHaven/";
        // The room's bright light washes out the pale stock skin; the iris texture is too red.
        // Above the middle of the ribs, so the head and shoulders stay in a close view.
        const float OrbitAboveChest = 0.03f;
        static readonly Color SkinTint = new Color(0.93f, 0.81f, 0.72f);
        static readonly Color EyeTint = new Color(0.74f, 0.86f, 0.86f);
        static readonly Color TrousersTint = new Color(0.42f, 0.47f, 0.58f);
        const string PatientTextures = "Assets/_Project/Art/ThirdParty/MakeHuman/Textures/";

        internal static readonly Color UiPanel = new Color(0.07f, 0.11f, 0.17f, 0.94f);
        static readonly Color UiButton = new Color(0.16f, 0.23f, 0.31f);
        static readonly Color UiButtonHover = new Color(0.22f, 0.31f, 0.41f);
        static readonly Color UiAccent = new Color(0.25f, 0.72f, 0.82f);
        [MenuItem("AuscultaVR/Build Trainer Content")]
        static void BuildFromMenu()
        {
            var problems = Build();
            if (problems.Count == 0)
                EditorUtility.DisplayDialog("AuscultaVR", "Trainer content built and saved.", "OK");
            else
                EditorUtility.DisplayDialog("AuscultaVR", string.Join("\n", problems), "OK");
        }

        /// <summary>Builds everything; returns problems that stopped the build, empty on success.</summary>
        public static List<string> Build()
        {
            var problems = new List<string>();
            int bodyLayer = LayerMask.NameToLayer(BodyLayer);
            int zoneLayer = LayerMask.NameToLayer(ZoneLayer);
            int tipLayer = LayerMask.NameToLayer(TipLayer);
            if (bodyLayer < 0 || zoneLayer < 0 || tipLayer < 0)
            {
                problems.Add($"Add the layers {BodyLayer}, {ZoneLayer} and {TipLayer} first.");
                return problems;
            }

            // Opening a scene unloads unused assets, which would null the library's zones if loaded earlier.
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var library = FindSingle<ClipLibrarySO>();
            if (library == null) problems.Add("No ClipLibrary asset. Run AuscultaVR → Import Clips from Manifest first.");
            else EnsureSessions(library, problems);
            var actions = AssetDatabase.LoadAllAssetsAtPath(ControlsPath).OfType<InputActionReference>().ToList();
            if (actions.Count == 0) problems.Add("Input action references not found in " + ControlsPath);
            if (problems.Count > 0) return problems;

            EnsureFolder(MeshFolder);
            EnsureFolder(MaterialFolder);
            ConfigureCollisions(zoneLayer, tipLayer);
            RenderQuality.Apply();

            var materials = CreateMaterials();

            var patient = PatientBuilder.Build(library, materials, bodyLayer, zoneLayer, problems);
            if (problems.Count > 0) return problems;
            var couchPrefab = BuildCouch(materials);
            var stethoscopePrefab = BuildStethoscope(materials, tipLayer);
            var mapping = EnsureAnatomyMapping(library);

            var session = Session(TrainingSession3D);
            PlaceInScene(scene, session, actions, patient, couchPrefab, stethoscopePrefab, mapping, materials, bodyLayer, problems);
            if (problems.Count > 0) return problems;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            BuildAudioOnlyScene();
            AddToBuildSettings(AudioOnlyScenePath);
            AssetDatabase.SaveAssets();
            StudyFlowBuilder.Apply(problems);
            return problems;
        }

        static void ConfigureCollisions(int zoneLayer, int tipLayer)
        {
            for (int i = 0; i < 32; i++)
            {
                Physics.IgnoreLayerCollision(tipLayer, i, i != zoneLayer);
                Physics.IgnoreLayerCollision(zoneLayer, i, i != tipLayer);
            }
        }

        // The back of the bell, on the couch paper.
        const float RestAboveSeat = 0.025f;

        static GameObject BuildStethoscope(Materials m, int tipLayer)
        {
            var root = new GameObject("Stethoscope");
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);

            Part("Diaphragm", visual, ProceduralMeshes.StethoscopeDiaphragm(), m.DiaphragmFilm);
            Part("RetainingRing", visual, ProceduralMeshes.StethoscopeRetainingRing(), m.Rubber);
            Part("ChestPiece", visual, ProceduralMeshes.StethoscopeChestPiece(), m.Steel);
            var stem = Part("Stem", visual, ProceduralMeshes.StethoscopeStem(), m.Steel);
            stem.localPosition = new Vector3(0f, -0.018f, -0.012f);
            stem.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var headset = new GameObject("Headset").transform;
            headset.SetParent(visual, false);
            Part("EarTubes", headset, ProceduralMeshes.StethoscopeEarTubes(), m.Steel);
            Part("HeadsetRubber", headset, ProceduralMeshes.StethoscopeHeadsetRubber(), m.Rubber);

            var tube = new GameObject("Tube");
            tube.transform.SetParent(visual, false);
            var tubeFilter = tube.AddComponent<MeshFilter>();
            tube.AddComponent<MeshRenderer>().sharedMaterial = m.Rubber;

            var ring = new GameObject("PulseRing");
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0f, -0.012f);
            ring.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.Ring(0.027f, 0.0295f, "PulseRing"));
            ring.AddComponent<MeshRenderer>().sharedMaterial = m.Pulse;
            ring.SetActive(false);

            var shadow = new GameObject("ContactShadow");
            shadow.transform.SetParent(visual, false);
            shadow.transform.localPosition = new Vector3(0f, 0f, -0.0015f);
            shadow.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.Ring(0.018f, 0.029f, "ContactShadowRing"));
            var shadowRenderer = shadow.AddComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = m.ContactShadow;
            shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var handObject = new GameObject("ClinicianHand");
            handObject.transform.SetParent(root.transform, false);
            handObject.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ClinicianHandBuilder.Build(out var wristPoint));
            handObject.AddComponent<MeshRenderer>().sharedMaterial = m.ClinicianSkin;
            handObject.SetActive(false);
            var wrist = new GameObject("Wrist").transform;
            wrist.SetParent(root.transform, false);
            wrist.localPosition = wristPoint;
            var arm = new GameObject("ClinicianArm");
            arm.transform.SetParent(root.transform, false);
            foreach (var part in new[] { ProceduralMeshes.Sleeve(), ProceduralMeshes.Cuff() })
            {
                var piece = new GameObject(part.name);
                piece.transform.SetParent(arm.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = SaveMesh(part);
                // Slightly flat, as a forearm is, rather than a perfect tube.
                piece.transform.localScale = new Vector3(0.9f, 1f, 1f);
                var pieceRenderer = piece.AddComponent<MeshRenderer>();
                pieceRenderer.sharedMaterial = m.Coat;
                pieceRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            arm.SetActive(false);

            var tip = new GameObject("Tip") { layer = tipLayer };
            tip.transform.SetParent(root.transform, false);
            var collider = tip.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 0.01f;
            var body = tip.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            tip.AddComponent<StethoscopeTip>();

            var stethoscopeDriver = root.AddComponent<StethoscopeMouseDriver>();
            var tubing = root.AddComponent<StethoscopeTubing>();
            tubing.Configure(stethoscopeDriver, null, tubeFilter, headset.gameObject, shadow.transform);
            tubeFilter.sharedMesh = SaveMesh(tubing.BuildRestMesh("StethoscopeTube"));
            root.AddComponent<ClinicianHandPresenter>().Configure(stethoscopeDriver, null, handObject, arm.transform, wrist);
            root.AddComponent<VisualPulseFeedback>().Configure(ring.transform);
            root.AddComponent<GamepadRumbleFeedback>();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/Stethoscope.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Transform Part(string partName, Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(partName);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh);
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        static void PlaceInScene(Scene scene, SessionConfig session, List<InputActionReference> actions, PatientBuilder.Result patientResult,
            GameObject couchPrefab, GameObject stethoscopePrefab, AnatomyMappingSO mapping, Materials materials, int bodyLayer, List<string> problems)
        {
            var roots = scene.GetRootGameObjects();
            var camera = roots.SelectMany(r => r.GetComponentsInChildren<Camera>()).FirstOrDefault();
            var patientRoot = roots.FirstOrDefault(r => r.name == "Patient" || r.name == "Patient (placeholder)");
            if (camera == null || patientRoot == null)
            {
                problems.Add("Trainer scene needs its camera rig and Patient root.");
                return;
            }

            var old = roots.FirstOrDefault(r => r.name == ContentRootName);
            if (old != null) Object.DestroyImmediate(old);
            foreach (var replaced in roots.Where(r => r != null && (r.name == "Environment" || r.name == "Directional Light")))
                Object.DestroyImmediate(replaced);

            patientRoot.name = "Patient";
            var placeholder = patientRoot.transform.Find("Torso (placeholder)");
            if (placeholder != null) Object.DestroyImmediate(placeholder.gameObject);
            foreach (var oldZones in patientRoot.GetComponentsInChildren<ZoneTrigger>(true)
                         .Select(z => PrefabUtility.GetNearestPrefabInstanceRoot(z.gameObject)).Where(r => r != null).Distinct().ToList())
                Object.DestroyImmediate(oldZones);
            patientRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            patientRoot.transform.localScale = Vector3.one;

            var orbitTarget = patientRoot.transform.Find("OrbitTarget");
            if (orbitTarget != null)
            {
                orbitTarget.localPosition = patientResult.ChestCentre + new Vector3(0f, OrbitAboveChest, 0f);
                orbitTarget.localRotation = Quaternion.identity;
            }

            var patient = (GameObject)PrefabUtility.InstantiatePrefab(patientResult.Prefab, patientRoot.transform);
            patient.name = "PatientModel";

            var content = new GameObject(ContentRootName);
            SceneManager.MoveGameObjectToScene(content, scene);
            PrefabUtility.InstantiatePrefab(couchPrefab, content.transform);
            ClinicalRoomBuilder.Build(content.transform, materials);
            ClinicalRoomBuilder.Lights(content.transform);
            ClinicalRoomBuilder.Volume(content.transform, ObjectsFolder + "/ClinicalVolume.asset");
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.renderShadows = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(cameraData);
            ConfigureCamera(camera, actions);

            var rest = new GameObject("StethoscopeRest").transform;
            rest.SetParent(content.transform, false);
            // Lies on its bell with the diaphragm up, the tubing running away from the patient.
            rest.localPosition = new Vector3(0.36f, PatientBuilder.SeatHeight + RestAboveSeat, -0.14f);
            rest.localRotation = Quaternion.AngleAxis(-12f, Vector3.up) * Quaternion.LookRotation(Vector3.up, Vector3.left);

            var stethoscope = (GameObject)PrefabUtility.InstantiatePrefab(stethoscopePrefab, content.transform);
            stethoscope.transform.SetPositionAndRotation(rest.position, rest.rotation);

            var audioObject = new GameObject("ZoneAudioPlayer");
            audioObject.transform.SetParent(content.transform, false);
            var player = audioObject.AddComponent<ZoneAudioPlayer>();

            var catalog = FindSingle<SceneCatalogSO>();
            var label = BuildHud(content.transform, out var panel, session, catalog, out var caption, out var waveImage, out var waveCursor, out var guideText, camera);
            BuildEventSystem(content.transform, actions);

            var driver = stethoscope.GetComponent<StethoscopeMouseDriver>();
            driver.Configure(camera, Action(actions, "Place"), Action(actions, "Point"), 1 << bodyLayer, rest,
                (RectTransform)panel.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(driver);
            var clinicianHand = stethoscope.GetComponent<ClinicianHandPresenter>();
            clinicianHand.Configure(driver, camera, stethoscope.transform.Find("ClinicianHand").gameObject,
                stethoscope.transform.Find("ClinicianArm"), stethoscope.transform.Find("Wrist"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(clinicianHand);
            var tubing = stethoscope.GetComponent<StethoscopeTubing>();
            tubing.Configure(driver, camera, stethoscope.transform.Find("Visual/Tube").GetComponent<MeshFilter>(),
                stethoscope.transform.Find("Visual/Headset").gameObject, stethoscope.transform.Find("Visual/ContactShadow"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(tubing);

            var controllerObject = new GameObject("TrainerController");
            controllerObject.transform.SetParent(content.transform, false);
            var trainer = controllerObject.AddComponent<TrainerController>();
            trainer.Configure(session, stethoscope.GetComponentInChildren<StethoscopeTip>(),
                player, label, stethoscope, patient.GetComponentsInChildren<ZoneTrigger>(),
                Action(actions, "NewPatient"), Action(actions, "ToggleZones"));

            var quizObject = new GameObject("QuizController");
            quizObject.transform.SetParent(content.transform, false);
            quizObject.AddComponent<QuizController>().Configure(new[] { session }, trainer, panel, FindSingle<AppStateSO>(), catalog.AudioOnlyScene);

            var anatomyObject = new GameObject("AnatomyVisuals");
            anatomyObject.transform.SetParent(content.transform, false);
            var chest = new GameObject("ChestCentre").transform;
            chest.SetParent(anatomyObject.transform, false);
            chest.localPosition = patientResult.ChestCentre + new Vector3(0f, 0.02f, 0f);
            anatomyObject.AddComponent<AnatomyVisualController>().Configure(trainer, driver, mapping, PatientBuilder.Skeleton(patient),
                PatientBuilder.Respiratory(patient), PatientBuilder.Structures(patient), chest, patientResult.ChestHalfWidth, Action(actions, "CycleAnatomy"), caption);
            label.gameObject.AddComponent<WaveformView>().Configure(trainer, player, waveImage, waveCursor);
            label.gameObject.AddComponent<ControlGuide>().Configure(trainer, guideText);
            DashboardBuilder.Build(label.transform, guideText.transform.parent.parent, trainer, player, mapping, patient, waveImage);
            anatomyObject.AddComponent<ZoneMarkerPresenter>().Configure(trainer, driver, patient.GetComponentsInChildren<ZoneTrigger>());
        }

        const float PanelWidth = 286f;
        const float PanelMargin = 14f;
        const float GuideWidth = 172f;

        static ContactLabel BuildHud(Transform parent, out QuizPanel panel, SessionConfig session, SceneCatalogSO catalog,
            out Text caption, out RawImage waveImage, out RectTransform waveCursor, out Text guide, Camera camera)
        {
            var hud = HudCanvas(parent);

            // Everything except the panel lives in the space left of it.
            var view = new GameObject("Viewport", typeof(RectTransform)).GetComponent<RectTransform>();
            view.SetParent(hud.transform, false);
            view.anchorMin = Vector2.zero;
            view.anchorMax = Vector2.one;
            view.offsetMin = Vector2.zero;
            view.offsetMax = new Vector2(-(PanelWidth + PanelMargin * 2f), 0f);

            var contact = HudText("ContactText", view, new Vector2(0f, 1f), new Vector2(GuideWidth + PanelMargin * 2f, -PanelMargin), 20, FontStyle.Bold);
            caption = HudText("AnatomyCaption", view, new Vector2(0f, 1f), new Vector2(GuideWidth + PanelMargin * 2f, -PanelMargin - 30f), 13, FontStyle.Normal);
            contact.alignment = TextAnchor.MiddleLeft;
            caption.alignment = TextAnchor.MiddleLeft;

            var wave = new GameObject("Waveform", typeof(RectTransform), typeof(RawImage));
            wave.transform.SetParent(view, false);
            var waveRect = wave.GetComponent<RectTransform>();
            waveImage = wave.GetComponent<RawImage>();
            waveImage.raycastTarget = false;
            var cursorObject = new GameObject("Cursor", typeof(RectTransform), typeof(Image));
            cursorObject.transform.SetParent(wave.transform, false);
            waveCursor = cursorObject.GetComponent<RectTransform>();
            waveCursor.sizeDelta = new Vector2(2f, 0f);
            cursorObject.GetComponent<Image>().color = UiAccent;
            cursorObject.GetComponent<Image>().raycastTarget = false;

            var guideBar = new GameObject("ControlGuide", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            guideBar.transform.SetParent(view, false);
            var barRect = guideBar.GetComponent<RectTransform>();
            barRect.anchorMin = barRect.anchorMax = barRect.pivot = new Vector2(0f, 1f);
            barRect.anchoredPosition = new Vector2(PanelMargin, -PanelMargin);
            barRect.sizeDelta = new Vector2(GuideWidth, 0f);
            guideBar.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var guideLayout = guideBar.GetComponent<VerticalLayoutGroup>();
            guideLayout.padding = new RectOffset(12, 12, 10, 10);
            guideLayout.spacing = 4f;
            guideLayout.childControlWidth = guideLayout.childControlHeight = true;
            guideLayout.childForceExpandHeight = false;
            var barImage = guideBar.GetComponent<Image>();
            barImage.sprite = RoundedSprite();
            barImage.type = Image.Type.Sliced;
            barImage.color = UiPanel;
            barImage.raycastTarget = false;
            PanelText("Title", guideBar.transform, 13, FontStyle.Bold, 18f).text = "Instructions";
            guide = PanelText("Text", guideBar.transform, 12, FontStyle.Normal, 0f);
            guide.color = new Color(0.84f, 0.88f, 0.91f);
            guide.supportRichText = true;
            guide.lineSpacing = 1.2f;

            var label = hud.AddComponent<ContactLabel>();
            label.Configure(contact);
            panel = BuildQuizPanel(hud.transform, "Free listening", new[] { session }, "Audio-only sessions", false);
            view.gameObject.AddComponent<PanelViewportShift>().Configure(camera, (RectTransform)panel.transform);
            return label;
        }

        /// <summary>Expand scaling keeps the whole 1280x720 layout on screen at any window shape.</summary>
        internal static GameObject HudCanvas(Transform parent)
        {
            var hud = new GameObject("TrainerHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            hud.transform.SetParent(parent, false);
            hud.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return hud;
        }

        static QuizPanel BuildQuizPanel(Transform parent, string idleTitle, SessionConfig[] sessions, string switchLabel, bool withPlay)
        {
            var go = new GameObject("QuizPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(Outline));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-PanelMargin, -PanelMargin);
            rect.sizeDelta = new Vector2(PanelWidth, 0f);
            go.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.55f, 0.68f, 0.76f, 0.22f);
            outline.effectDistance = new Vector2(1f, -1f);
            var background = go.GetComponent<Image>();
            background.sprite = RoundedSprite();
            background.type = Image.Type.Sliced;
            background.color = UiPanel;
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 16, 16);
            layout.spacing = 7f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var title = PanelText("Title", go.transform, 19, FontStyle.Bold, 28f);
            var body = PanelText("Body", go.transform, 14, FontStyle.Normal, 76f);
            body.color = new Color(0.82f, 0.87f, 0.90f);
            var code = PanelInput("ParticipantCode", go.transform, "Participant code, e.g. P001");
            var play = withPlay ? PanelButton("Play", go.transform, "Play") : null;
            var answers = new[]
            {
                PanelButton("Answer_Normal", go.transform, "Normal"),
                PanelButton("Answer_Crackle", go.transform, "Crackle"),
                PanelButton("Answer_Wheeze", go.transform, "Wheeze"),
                PanelButton("Answer_Both", go.transform, "Both"),
            };
            var submit = PanelButton("Submit", go.transform, "Submit");
            var next = PanelButton("Next", go.transform, "Next");
            var starts = sessions.Select((s, i) => PanelButton("Start_" + i, go.transform, s.DisplayName)).ToArray();
            var other = PanelButton("Switch", go.transform, switchLabel);
            var cancel = PanelButton("Cancel", go.transform, "Cancel quiz");

            var panel = go.AddComponent<QuizPanel>();
            panel.Configure(idleTitle, title, body, code, answers, starts, other, play, submit, next, cancel);
            return panel;
        }

        internal static Text PanelText(string textName, Transform parent, int size, FontStyle style, float height)
        {
            var go = new GameObject(textName, typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = height;
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = style;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        internal static Button PanelButton(string buttonName, Transform parent, string caption)
        {
            var go = new GameObject(buttonName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 34f;
            var image = go.GetComponent<Image>();
            image.sprite = RoundedSprite();
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = UiButton;
            colors.highlightedColor = UiButtonHover;
            colors.pressedColor = UiAccent;
            colors.selectedColor = UiButton;
            colors.disabledColor = new Color(UiButton.r, UiButton.g, UiButton.b, 0.4f);
            button.colors = colors;
            button.targetGraphic = image;

            var text = PanelText("Text", go.transform, 14, FontStyle.Normal, 0f);
            text.text = caption;
            text.alignment = TextAnchor.MiddleCenter;
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return button;
        }

        internal static InputField PanelInput(string fieldName, Transform parent, string hint)
        {
            var go = new GameObject(fieldName, typeof(RectTransform), typeof(Image), typeof(InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 34f;
            var fieldImage = go.GetComponent<Image>();
            fieldImage.sprite = RoundedSprite();
            fieldImage.type = Image.Type.Sliced;
            fieldImage.color = new Color(0.93f, 0.95f, 0.96f);

            var field = go.GetComponent<InputField>();
            field.textComponent = FieldText("Text", go.transform, "", new Color(0.08f, 0.11f, 0.14f));
            var placeholder = FieldText("Placeholder", go.transform, hint, new Color(0.35f, 0.40f, 0.44f));
            placeholder.fontStyle = FontStyle.Italic;
            field.placeholder = placeholder;
            field.characterLimit = 4;
            return field;
        }

        static Text FieldText(string textName, Transform parent, string content, Color color)
        {
            var text = PanelText(textName, parent, 16, FontStyle.Normal, 0f);
            text.text = content;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10f, 0f);
            rect.offsetMax = new Vector2(-10f, 0f);
            return text;
        }

        /// <summary>Creates the study's session configs. An existing asset is left alone once it has a pool.</summary>
        static void EnsureSessions(ClipLibrarySO library, List<string> problems)
        {
            var training = Pool("training", problems);
            var testA = Pool("test_a", problems);
            var testB = Pool("test_b", problems);
            if (problems.Count > 0) return;

            EnsureFolder(SessionFolder);
            EnsureSession(TrainingSession3D, "training-positioned3d-v1", "Training (3D)", StudyCondition.Positioned3D, SessionType.Training, library, training, TrainingQuestions, true);
            EnsureSession("Training_AudioOnly", "training-audioonly-v1", "Training (audio-only)", StudyCondition.AudioOnly, SessionType.Training, library, training, TrainingQuestions, true);
            EnsureSession("PreTest_A", "pretest-a-v1", "Pre-test, set A", StudyCondition.AudioOnly, SessionType.PreTest, library, testA, TestQuestions, false);
            EnsureSession("PreTest_B", "pretest-b-v1", "Pre-test, set B", StudyCondition.AudioOnly, SessionType.PreTest, library, testB, TestQuestions, false);
            EnsureSession("PostTest_A", "posttest-a-v1", "Post-test, set A", StudyCondition.AudioOnly, SessionType.PostTest, library, testA, TestQuestions, false);
            EnsureSession("PostTest_B", "posttest-b-v1", "Post-test, set B", StudyCondition.AudioOnly, SessionType.PostTest, library, testB, TestQuestions, false);
        }

        static void EnsureSession(string assetName, string id, string buttonName, StudyCondition condition, SessionType type,
            ClipLibrarySO library, ClipPoolSO pool, int questions, bool feedback)
        {
            string path = $"{SessionFolder}/{assetName}.asset";
            var session = AssetDatabase.LoadAssetAtPath<SessionConfig>(path);
            if (session == null)
            {
                session = ScriptableObject.CreateInstance<SessionConfig>();
                session.SetStudy(id, buttonName, condition, type, library, pool, questions, feedback);
                AssetDatabase.CreateAsset(session, path);
            }
            else if (session.Pool == null)
            {
                session.SetStudy(id, buttonName, condition, type, library, pool, questions, feedback);
                EditorUtility.SetDirty(session);
            }
        }

        static ClipPoolSO Pool(string id, List<string> problems)
        {
            var pool = AssetDatabase.LoadAssetAtPath<ClipPoolSO>($"{ObjectsFolder}/Pools/Pool_{id}.asset");
            if (pool == null)
                problems.Add($"No clip pool '{id}'. Run tools/build_split.py, then AuscultaVR → Import Clips from Manifest.");
            return pool;
        }

        internal static SessionConfig Session(string assetName)
        {
            return AssetDatabase.LoadAssetAtPath<SessionConfig>($"{SessionFolder}/{assetName}.asset");
        }

        /// <summary>The audio-only baseline: the same panel and quiz with a Play button, 2D audio and no 3D scene.</summary>
        static void BuildAudioOnlyScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var actions = AssetDatabase.LoadAllAssetsAtPath(ControlsPath).OfType<InputActionReference>().ToList();
            var catalog = FindSingle<SceneCatalogSO>();
            var sessions = new[] { "Training_AudioOnly", "PreTest_A", "PreTest_B", "PostTest_A", "PostTest_B" }.Select(Session).ToArray();

            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.13f, 0.16f, 0.19f);

            var content = new GameObject(ContentRootName);
            SceneManager.MoveGameObjectToScene(content, scene);

            var audioObject = new GameObject("ZoneAudioPlayer");
            audioObject.transform.SetParent(content.transform, false);
            var player = audioObject.AddComponent<ZoneAudioPlayer>();
            player.Configure(false);

            var hud = HudCanvas(content.transform);
            var panel = BuildQuizPanel(hud.transform, "Audio-only sessions", sessions, "Back to 3D trainer", true);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(420f, 0f);

            BuildEventSystem(content.transform, actions);

            var stageObject = new GameObject("FlatListeningStage");
            stageObject.transform.SetParent(content.transform, false);
            var stage = stageObject.AddComponent<FlatListeningStage>();
            stage.Configure(player, panel);

            var quizObject = new GameObject("QuizController");
            quizObject.transform.SetParent(content.transform, false);
            quizObject.AddComponent<QuizController>().Configure(sessions, stage, panel, FindSingle<AppStateSO>(), catalog.TrainerScene);

            EditorSceneManager.SaveScene(scene, AudioOnlyScenePath);
            EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
        }

        internal static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        internal static void BuildEventSystem(Transform parent, List<InputActionReference> actions)
        {
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(parent, false);
            var module = go.GetComponent<InputSystemUIInputModule>();
            module.UnassignActions();
            module.point = Action(actions, "Point", "UI");
            module.leftClick = Action(actions, "Click", "UI");
        }

        static Text HudText(string textName, Transform parent, Vector2 anchor, Vector2 offset, int size, FontStyle style)
        {
            var go = new GameObject(textName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(1200f, 40f);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            go.AddComponent<Shadow>();
            return text;
        }

        static InputActionReference Action(List<InputActionReference> actions, string actionName, string map = "Trainer")
        {
            return actions.First(a => a.action.name == actionName && a.action.actionMap.name == map);
        }

        /// <summary>Saves a mesh, keeping the existing asset's GUID on a rebuild.</summary>
        internal static Mesh SaveMesh(Mesh mesh)
        {
            string path = $"{MeshFolder}/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            // CopySerialized leaves the old buffers on the GPU, so a changed mesh draws scrambled
            // until it is reloaded from disk.
            AssetDatabase.SaveAssetIfDirty(existing);
            Resources.UnloadAsset(existing);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        [MenuItem("AuscultaVR/Export Body For Gown Drape")]
        static void ExportGownCollider()
        {
            PatientBuilder.WriteGownCollider(CreateMaterials().PatientSurfaces, "Temp/patient_gown_collider.obj");
        }

        internal static Materials CreateMaterials()
        {
            var m = new Materials
            {
                PatientSurfaces = PatientSurfaces(),
                Gown = GownMaterial(),
                ClinicianSkin = ClinicianSkinMaterial(),
                Coat = LitMaterial("CoatSleeve", new Color(0.62f, 0.65f, 0.68f), 0.12f),
                Bone = BoneMaterial("Bone", new Color(0.84f, 0.80f, 0.71f)),
                Lung = LitMaterial("LungTissue", new Color(0.86f, 0.42f, 0.45f), 0.55f),
                Airway = LitMaterial("Airway", new Color(0.84f, 0.72f, 0.66f), 0.45f),
                Marker = MarkerMaterial("ZoneMarker", new Color(0.72f, 0.82f, 0.86f, 0.5f)),
                Pulse = UnlitMaterial("ContactPulse", new Color(0.70f, 0.88f, 0.92f, 0.7f)),
                Upholstery = LitMaterial("Upholstery", new Color(0.16f, 0.26f, 0.32f), 0.42f),
                Panel = LitMaterial("WallPanel", new Color(0.62f, 0.67f, 0.71f), 0.35f),
                Skirting = LitMaterial("Skirting", new Color(0.34f, 0.39f, 0.43f), 0.3f),
                Warning = LitMaterial("SharpsBin", new Color(0.86f, 0.70f, 0.18f), 0.4f),
                Glass = LitMaterial("TintedGlass", new Color(0.62f, 0.72f, 0.76f), 0.82f),
                ContactShadow = MarkerMaterial("ContactShadow", new Color(0.02f, 0.03f, 0.05f, 0.2f)),
                Paper = LitMaterial("CouchPaper", new Color(0.72f, 0.72f, 0.7f), 0.15f),
                Metal = LitMaterial("Metal", new Color(0.70f, 0.72f, 0.75f), 0.62f, 0.8f),
                Steel = LitMaterial("BrushedSteel", new Color(0.78f, 0.8f, 0.83f), 0.8f, 1f),
                DiaphragmFilm = LitMaterial("DiaphragmFilm", new Color(0.6f, 0.63f, 0.66f), 0.5f),
                Rubber = LitMaterial("Rubber", new Color(0.06f, 0.065f, 0.075f), 0.32f),
                Plastic = LitMaterial("Plastic", new Color(0.84f, 0.86f, 0.87f), 0.38f),
                Cabinet = LitMaterial("Cabinet", new Color(0.80f, 0.83f, 0.85f), 0.4f),
                Ceiling = TexturedMaterial("Ceiling", "white_plaster_02", new Vector2(2f, 2f), new Color(0.93f, 0.93f, 0.92f), false),
                Screen = LitMaterial("Screen", new Color(0.03f, 0.04f, 0.05f), 0.7f),
                LampGlow = EmissiveMaterial("LampGlow", new Color(1f, 0.98f, 0.94f) * 1.6f),
                Floor = TexturedMaterial("Floor", "terrazzo_tiles", new Vector2(3f, 3f), new Color(0.74f, 0.86f, 0.98f), true),
                Wall = TexturedMaterial("Wall", "white_plaster_02", new Vector2(3f, 1.5f), new Color(0.90f, 0.93f, 0.93f), false),
            };
            Relief(m.Upholstery, SurfaceTextures.Vinyl(), 12f, 0.6f);
            Relief(m.Paper, SurfaceTextures.Paper(), 2f, 0.9f);
            Relief(m.Coat, SurfaceTextures.Twill(), 3f, 0.7f);
            Relief(m.Metal, SurfaceTextures.Brushed(), 2f, 0.25f);
            Relief(m.Steel, SurfaceTextures.Brushed(), 1f, 0.2f);
            m.Gown.SetTexture("_DetailNormalMap", SurfaceTextures.PlainWeave());
            m.Gown.SetTextureScale("_DetailAlbedoMap", new Vector2(6f, 8f));
            m.Gown.SetFloat("_DetailNormalMapScale", 0.8f);
            m.Gown.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(m.Gown);
            return m;
        }

        /// <summary>Fine relief from a generated normal map; these surfaces have no colour texture, so tiling only affects the relief.</summary>
        static void Relief(Material material, Texture2D normal, float tiling, float strength)
        {
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", strength);
            material.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
        }

        /// <summary>Surfaces by their names in the model. Skin takes the reveal shader; the face parts stay out of it.</summary>
        static Dictionary<string, Material> PatientSurfaces()
        {
            const string skinTexture = "middleage_lightskinned_male_diffuse2.png";
            var skin = RevealMaterial("SkinBody", PatientTextures + skinTexture);
            skin.SetTexture("_BumpMap", SkinDetailNormals.For(PatientTextures, skinTexture));
            skin.SetColor("_BaseColor", SkinTint);
            skin.SetFloat("_Smoothness", 0.34f);
            skin.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(skin);

            var eyes = CutoutMaterial("Eyes", PatientTextures + "brown_eye.png");
            eyes.SetColor("_BaseColor", EyeTint);
            var trousers = PatientLit("Trousers", "male_casualsuit04_diffuse.png", 0.2f);
            trousers.SetColor("_BaseColor", TrousersTint);
            return new Dictionary<string, Material>
            {
                ["Human.body"] = skin, ["Human.nipple"] = skin, ["Human.lips"] = skin, ["Human.fingernails"] = skin,
                ["Human.toenails"] = skin, ["Human.ears"] = skin, ["Human.genitals"] = skin,
                ["Human.high-poly"] = eyes,
                ["Human.teeth_base"] = PatientLit("Teeth", "teeth.png", 0.5f),
                ["Human.tongue01"] = PatientLit("Tongue", "tongue01_diffuse.png", 0.4f),
                ["Human.male_casualsuit04"] = trousers,
                ["Human.short04"] = CutoutMaterial("Hair", PatientTextures + "short04_diffuse.png"),
                ["Human.eyebrow001"] = CutoutMaterial("Brows", PatientTextures + "eyebrow001.png"),
                ["Human.eyelashes01"] = CutoutMaterial("Lashes", PatientTextures + "eyelashes01.png"),
            };
        }

        // Plain Lit, so the reveal around the chest-piece never opens the hand holding it.
        static Material ClinicianSkinMaterial()
        {
            var material = LitMaterial("ClinicianSkin", new Color(0.8f, 0.64f, 0.54f), 0.3f);
            material.SetTexture("_BaseMap", Texture(PatientTextures + "middleage_lightskinned_male_diffuse2.png"));
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material GownMaterial()
        {
            var material = LitMaterial("Gown", Color.white, 0.14f);
            material.SetTexture("_BaseMap", Texture("Assets/_Project/Art/Patient/GownFabric.png"));
            material.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material PatientLit(string materialName, string texture, float smoothness)
        {
            var material = LitMaterial(materialName, Color.white, smoothness);
            material.SetTexture("_BaseMap", Texture(PatientTextures + texture));
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Texture2D Texture(string path, bool normal = false, int maxSize = 2048)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if ((normal && importer.textureType != TextureImporterType.NormalMap) || importer.maxTextureSize != maxSize)
            {
                if (normal) importer.textureType = TextureImporterType.NormalMap;
                importer.maxTextureSize = maxSize;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material RevealMaterial(string materialName, string colorPath, int maxSize = 2048)
        {
            var material = GetOrCreateMaterial(materialName, "AuscultaVR/RevealLit");
            material.SetTexture("_BaseMap", Texture(colorPath, false, maxSize));
            material.SetTexture("_BumpMap", null);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.26f);
            material.DisableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Material CutoutMaterial(string materialName, string path)
        {
            var material = GetOrCreateMaterial(materialName, LitShader);
            material.SetTexture("_BaseMap", Texture(path));
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.SetFloat("_AlphaToMask", 1f);
            // Hair cards have unreliable normals, so room reflections show as bright flecks.
            material.SetFloat("_EnvironmentReflections", 0f);
            material.SetFloat("_SpecularHighlights", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.SetFloat("_Smoothness", 0.18f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material TexturedMaterial(string materialName, string texture, Vector2 tiling, Color tint, bool useColorMap)
        {
            var material = GetOrCreateMaterial(materialName, LitShader);
            material.SetTexture("_BaseMap", useColorMap ? Texture($"{PolyHaven}{texture}_diff_2k.jpg") : null);
            material.SetColor("_BaseColor", tint);
            material.SetTexture("_BumpMap", Texture($"{PolyHaven}{texture}_nor_gl_2k.jpg", true));
            material.SetTextureScale("_BaseMap", tiling);
            material.SetFloat("_Smoothness", 0.3f);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material BoneMaterial(string materialName, Color color)
        {
            var material = GetOrCreateMaterial(materialName, "AuscultaVR/RevealLit");
            material.shader = Shader.Find("AuscultaVR/RevealLit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.3f);
            material.EnableKeyword("_REVEAL_BONE");
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material MarkerMaterial(string materialName, Color color)
        {
            var material = GetOrCreateMaterial(materialName, "AuscultaVR/ZoneMarker");
            material.shader = Shader.Find("AuscultaVR/ZoneMarker");
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material EmissiveMaterial(string materialName, Color emission)
        {
            var material = GetOrCreateMaterial(materialName, LitShader);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Two-section examination couch with a raised backrest; the patient sits on the seat section.</summary>
        static GameObject BuildCouch(Materials m)
        {
            float top = PatientBuilder.SeatHeight;
            const float thickness = 0.09f, width = 0.74f, depthZ = -0.2f;
            var root = new GameObject("ExamCouch");

            CouchBox("SeatCushion", root.transform, new Vector3(0.28f, top - thickness / 2f, depthZ), new Vector3(1.32f, thickness, width), 0.04f, m.Upholstery);
            CouchBox("SeatBoard", root.transform, new Vector3(0.28f, top - thickness - 0.012f, depthZ), new Vector3(1.28f, 0.024f, width - 0.04f), 0.008f, m.Plastic);
            CouchBox("Paper", root.transform, new Vector3(0.28f, top + 0.001f, depthZ), new Vector3(1.3f, 0.004f, 0.54f), 0.0015f, m.Paper);

            // The backrest hinges at the seat's head end and lifts towards -X.
            var back = new GameObject("Backrest").transform;
            back.SetParent(root.transform, false);
            back.localPosition = new Vector3(-0.38f, top - thickness / 2f, depthZ);
            back.localRotation = Quaternion.Euler(0f, 0f, -32f);
            CouchBox("BackCushion", back, new Vector3(-0.34f, 0f, 0f), new Vector3(0.68f, thickness, width), 0.04f, m.Upholstery);
            CouchBox("BackBoard", back, new Vector3(-0.34f, -thickness / 2f - 0.012f, 0f), new Vector3(0.64f, 0.024f, width - 0.04f), 0.008f, m.Plastic);
            CouchBox("Headrest", back, new Vector3(-0.56f, 0.075f, 0f), new Vector3(0.26f, 0.06f, 0.5f), 0.028f, m.Paper);

            CouchBox("Chassis", root.transform, new Vector3(0.1f, top - thickness - 0.06f, depthZ), new Vector3(1.5f, 0.07f, 0.52f), 0.012f, m.Metal);
            CouchBox("Column", root.transform, new Vector3(0.1f, (top - thickness - 0.08f) / 2f + 0.06f, depthZ), new Vector3(0.3f, top - thickness - 0.16f, 0.3f), 0.02f, m.Plastic);
            CouchBox("BaseFrame", root.transform, new Vector3(0.1f, 0.05f, depthZ), new Vector3(1.5f, 0.04f, 0.62f), 0.012f, m.Metal);
            foreach (float x in new[] { -0.6f, 0.8f })
                foreach (float z in new[] { depthZ - 0.28f, depthZ + 0.28f })
                    CouchCylinder("Caster", root.transform, new Vector3(x, 0.03f, z), new Vector3(0.06f, 0.015f, 0.06f), Quaternion.Euler(90f, 0f, 0f), m.Rubber);
            foreach (float z in new[] { depthZ - width / 2f - 0.02f, depthZ + width / 2f + 0.02f })
                CouchBox("SideRail", root.transform, new Vector3(0.28f, top - 0.05f, z), new Vector3(1.1f, 0.02f, 0.012f), 0.005f, m.Metal);
            CouchCylinder("PaperRoll", root.transform, new Vector3(0.98f, top - 0.03f, depthZ), new Vector3(0.1f, 0.3f, 0.1f), Quaternion.Euler(90f, 0f, 0f), m.Paper);
            CouchCylinder("RollCore", root.transform, new Vector3(0.98f, top - 0.03f, depthZ), new Vector3(0.018f, 0.36f, 0.018f), Quaternion.Euler(90f, 0f, 0f), m.Metal);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/ExamCouch.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void CouchBox(string boxName, Transform parent, Vector3 position, Vector3 size, float radius, Material material)
        {
            var go = new GameObject(boxName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.RoundedBox(size, radius, "Couch" + boxName));
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void CouchCylinder(string partName, Transform parent, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = partName;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Draft mapping, pending medical review; see docs/visual-transformation-plan.md.</summary>
        static AnatomyMappingSO EnsureAnatomyMapping(ClipLibrarySO library)
        {
            AnatomyMappingSO.Entry Entry(string id, string region, params string[] structures)
            {
                library.TryGetZone(id, out var zone);
                return new AnatomyMappingSO.Entry { zone = zone, regionName = region, structures = structures };
            }
            var entries = new List<AnatomyMappingSO.Entry>
            {
                Entry("trachea", "Near the trachea", "trachea"),
                Entry("anterior-left", "Near the left upper lobe", "left_upper"),
                Entry("anterior-right", "Near the right upper lobe", "right_upper"),
                Entry("posterior-left", "Near the left upper and lower lobes", "left_upper", "left_lower"),
                Entry("posterior-right", "Near the right upper and lower lobes", "right_upper", "right_lower"),
                Entry("lateral-left", "Near the left lower lobe", "left_lower"),
                Entry("lateral-right", "Near the right middle and lower lobes", "right_middle", "right_lower"),
            };
            string path = ObjectsFolder + "/AnatomyMapping.asset";
            var mapping = AssetDatabase.LoadAssetAtPath<AnatomyMappingSO>(path);
            if (mapping == null)
            {
                mapping = ScriptableObject.CreateInstance<AnatomyMappingSO>();
                mapping.SetEntries(entries);
                AssetDatabase.CreateAsset(mapping, path);
            }
            else
            {
                mapping.SetEntries(entries);
                EditorUtility.SetDirty(mapping);
            }
            return mapping;
        }

        static void ConfigureCamera(Camera camera, List<InputActionReference> actions)
        {
            var controller = new SerializedObject(camera.GetComponent<OrbitCameraController>());
            // A longer lens from further back keeps hands and shoulders in proportion.
            camera.fieldOfView = 41f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
            controller.FindProperty("maxDistance").floatValue = 2.45f;
            controller.FindProperty("minDistance").floatValue = 0.6f;
            controller.FindProperty("startYaw").floatValue = 338f;
            controller.FindProperty("startPitch").floatValue = 12f;
            controller.FindProperty("startDistance").floatValue = 1.5f;
            controller.FindProperty("smoothTime").floatValue = 0.2f;
            controller.FindProperty("viewFull").objectReferenceValue = Action(actions, "ViewFull");
            controller.ApplyModifiedProperties();
        }

        /// <summary>A small rounded square for 9-slice panels and buttons.</summary>
        internal static Sprite RoundedSprite()
        {
            if (!File.Exists(RoundedSpritePath))
            {
                const int size = 48, radius = 12;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius), 0f);
                        float dy = Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius), 0f);
                        float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                EnsureFolder(Path.GetDirectoryName(RoundedSpritePath).Replace('\\', '/'));
                File.WriteAllBytes(RoundedSpritePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(RoundedSpritePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(RoundedSpritePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = new Vector4(radius, radius, radius, radius);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
        }

        internal static Material LitMaterial(string materialName, Color color, float smoothness, float metallic = 0f)
        {
            var material = GetOrCreateMaterial(materialName, LitShader);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material UnlitMaterial(string materialName, Color color)
        {
            var material = GetOrCreateMaterial(materialName, UnlitShader);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material GetOrCreateMaterial(string materialName, string shaderName)
        {
            string path = $"{MaterialFolder}/{materialName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shaderName));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal static T FindSingle<T>() where T : Object
        {
            var guids = AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/_Project" });
            return guids.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
