using System.Collections.Generic;
using System.Linq;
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
        const string ScenePath = "Assets/_Project/Scenes/Trainer.unity";
        const string AudioOnlyScenePath = "Assets/_Project/Scenes/AudioOnlyBaseline.unity";
        const string BootstrapScenePath = "Assets/_Project/Scenes/Bootstrap.unity";
        const string ObjectsFolder = "Assets/_Project/ScriptableObjects";
        const string SessionFolder = ObjectsFolder + "/SessionConfigs";
        const string TrainingSession3D = "Training_Positioned3D";
        const int TrainingQuestions = 16;
        const int TestQuestions = 12;
        const string ControlsPath = "Assets/_Project/Settings/AuscultaVRControls.inputactions";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";

        const string ContentRootName = "TrainerContent";
        const float MarkerInnerRadius = 0.042f;
        const float MarkerOuterRadius = 0.048f;
        const float MarkerLift = 0.002f;

        struct ZoneSpot
        {
            public string PositionId;
            public Vector3 RayOrigin;
            public Vector3 RayDirection;
            public float Radius;
            public float MarkerScale;
        }

        // Conventional listening points; ICBHI gives only side and surface (dataset-and-audio.md §4).
        // The patient's left is -X. Lateral points sit behind the arm so they can be reached from the side.
        static readonly ZoneSpot[] Spots =
        {
            new ZoneSpot { PositionId = "trachea", RayOrigin = new Vector3(0f, 1.125f, 0.5f), RayDirection = Vector3.back, Radius = 0.03f, MarkerScale = 0.55f },
            new ZoneSpot { PositionId = "anterior-left", RayOrigin = new Vector3(-0.09f, 0.96f, 0.5f), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f },
            new ZoneSpot { PositionId = "anterior-right", RayOrigin = new Vector3(0.09f, 0.96f, 0.5f), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f },
            new ZoneSpot { PositionId = "posterior-left", RayOrigin = new Vector3(-0.085f, 0.93f, -0.5f), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f },
            new ZoneSpot { PositionId = "posterior-right", RayOrigin = new Vector3(0.085f, 0.93f, -0.5f), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f },
            new ZoneSpot { PositionId = "lateral-left", RayOrigin = new Vector3(-0.6f, 0.86f, -0.03f), RayDirection = Vector3.right, Radius = 0.05f, MarkerScale = 0.9f },
            new ZoneSpot { PositionId = "lateral-right", RayOrigin = new Vector3(0.6f, 0.86f, -0.03f), RayDirection = Vector3.left, Radius = 0.05f, MarkerScale = 0.9f },
        };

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

            var skin = LitMaterial("Skin", new Color(0.86f, 0.68f, 0.56f), 0.35f);
            var cloth = LitMaterial("Trousers", new Color(0.24f, 0.33f, 0.42f), 0.15f);
            var mattress = LitMaterial("Mattress", new Color(0.72f, 0.80f, 0.80f), 0.3f);
            var metal = LitMaterial("Metal", new Color(0.72f, 0.74f, 0.77f), 0.8f, 0.9f);
            var rubber = LitMaterial("Rubber", new Color(0.09f, 0.10f, 0.12f), 0.4f);
            var marker = UnlitMaterial("ZoneMarker", new Color(0.05f, 0.75f, 0.70f, 0.75f));
            var pulse = UnlitMaterial("ContactPulse", new Color(1f, 0.85f, 0.25f, 0.9f));

            var patientPrefab = BuildPatient(library, skin, cloth, marker, bodyLayer, zoneLayer, problems);
            if (problems.Count > 0) return problems;
            var couchPrefab = BuildCouch(mattress, metal);
            var stethoscopePrefab = BuildStethoscope(metal, rubber, pulse, tipLayer);

            var session = Session(TrainingSession3D);
            PlaceInScene(scene, session, actions, patientPrefab, couchPrefab, stethoscopePrefab, bodyLayer, problems);
            if (problems.Count > 0) return problems;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            BuildAudioOnlyScene();
            AddToBuildSettings(AudioOnlyScenePath);
            AssetDatabase.SaveAssets();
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

        static GameObject BuildPatient(ClipLibrarySO library, Material skin, Material cloth, Material marker,
            int bodyLayer, int zoneLayer, List<string> problems)
        {
            var root = new GameObject("PatientModel");
            var body = MeshPart("Body", root.transform, SaveMesh(ProceduralMeshes.Body()), skin, bodyLayer);
            MeshPart("Arms", root.transform, SaveMesh(ProceduralMeshes.Arms()), skin, bodyLayer);
            MeshPart("Legs", root.transform, SaveMesh(ProceduralMeshes.Legs()), cloth, bodyLayer);

            var bodyCollider = body.GetComponent<MeshCollider>();
            Physics.SyncTransforms();

            var zonesRoot = new GameObject("Zones").transform;
            zonesRoot.SetParent(root.transform, false);
            foreach (var spot in Spots)
            {
                if (!library.TryGetZone(spot.PositionId, out var zone))
                {
                    problems.Add($"Clip library has no zone '{spot.PositionId}'.");
                    continue;
                }
                if (!bodyCollider.Raycast(new Ray(spot.RayOrigin, spot.RayDirection), out var hit, 2f))
                {
                    problems.Add($"Zone '{spot.PositionId}': ray missed the body.");
                    continue;
                }
                BuildZone(spot, zone, hit, zonesRoot, bodyCollider, marker, zoneLayer);
            }

            GameObject prefab = null;
            if (problems.Count == 0)
                prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/Patient.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void BuildZone(ZoneSpot spot, AuscultationZoneSO zone, RaycastHit hit, Transform parent,
            MeshCollider body, Material material, int layer)
        {
            var go = new GameObject("Zone_" + spot.PositionId) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(hit.point, StethoscopeMouseDriver.SurfaceRotation(hit.normal, Vector3.up));
            var collider = go.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = spot.Radius;

            var ring = new GameObject("Marker") { layer = layer };
            ring.transform.SetParent(go.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ConformingRing(spot, go.transform, body));
            var renderer = ring.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            go.AddComponent<ZoneTrigger>().Configure(zone, renderer);
        }

        /// <summary>A ring whose vertices are projected onto the skin, so it follows the curve of the body.</summary>
        static Mesh ConformingRing(ZoneSpot spot, Transform zone, MeshCollider body)
        {
            const int sides = 48;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            for (int i = 0; i < sides; i++)
            {
                float t = i * Mathf.PI * 2f / sides;
                var direction = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f);
                foreach (float radius in new[] { MarkerInnerRadius * spot.MarkerScale, MarkerOuterRadius * spot.MarkerScale })
                {
                    var from = zone.TransformPoint(direction * radius + Vector3.back * 0.1f);
                    var point = zone.TransformPoint(direction * radius);
                    var normal = -zone.forward;
                    if (body.Raycast(new Ray(from, zone.forward), out var hit, 0.3f))
                    {
                        normal = hit.normal;
                        point = hit.point;
                    }
                    points.Add(zone.InverseTransformPoint(point + normal * MarkerLift));
                    normals.Add(zone.InverseTransformDirection(normal));
                }
            }
            return ProceduralMeshes.RingMesh(points, normals, "Marker_" + spot.PositionId);
        }

        static GameObject BuildCouch(Material mattress, Material metal)
        {
            var root = new GameObject("ExamCouch");
            var top = new GameObject("Mattress");
            top.transform.SetParent(root.transform, false);
            top.transform.localPosition = new Vector3(0f, 0.52f, -0.2f);
            top.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.RoundedBox(new Vector3(1.9f, 0.1f, 0.75f), 0.04f, "CouchMattress"));
            top.AddComponent<MeshRenderer>().sharedMaterial = mattress;

            foreach (float x in new[] { -0.85f, 0.85f })
            {
                foreach (float z in new[] { -0.5f, 0.1f })
                {
                    var leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    leg.name = "Leg";
                    Object.DestroyImmediate(leg.GetComponent<Collider>());
                    leg.transform.SetParent(root.transform, false);
                    leg.transform.localPosition = new Vector3(x, 0.235f, z);
                    leg.transform.localScale = new Vector3(0.05f, 0.235f, 0.05f);
                    leg.GetComponent<MeshRenderer>().sharedMaterial = metal;
                }
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/ExamCouch.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject BuildStethoscope(Material metal, Material rubber, Material pulse, int tipLayer)
        {
            var root = new GameObject("Stethoscope");
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);

            // A Unity cylinder runs along Y; turn it so the disc faces +Z, the skin.
            Disc("Diaphragm", visual, new Vector3(0f, 0f, -0.014f), 0.044f, 0.004f, rubber);
            Disc("ChestPiece", visual, new Vector3(0f, 0f, -0.026f), 0.04f, 0.009f, metal);

            var tube = new GameObject("Tube");
            tube.transform.SetParent(visual, false);
            tube.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.StethoscopeTube());
            tube.AddComponent<MeshRenderer>().sharedMaterial = rubber;

            var ring = new GameObject("PulseRing");
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0f, -0.018f);
            ring.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ProceduralMeshes.Ring(0.046f, 0.052f, "PulseRing"));
            ring.AddComponent<MeshRenderer>().sharedMaterial = pulse;
            ring.SetActive(false);

            var tip = new GameObject("Tip") { layer = tipLayer };
            tip.transform.SetParent(root.transform, false);
            var collider = tip.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 0.01f;
            var body = tip.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            tip.AddComponent<StethoscopeTip>();

            root.AddComponent<StethoscopeMouseDriver>();
            root.AddComponent<VisualPulseFeedback>().Configure(ring.transform);
            root.AddComponent<GamepadRumbleFeedback>();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/Stethoscope.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void Disc(string discName, Transform parent, Vector3 position, float radius, float halfThickness, Material material)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = discName;
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = position;
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            disc.transform.localScale = new Vector3(radius * 2f, halfThickness, radius * 2f);
            disc.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void PlaceInScene(Scene scene, SessionConfig session, List<InputActionReference> actions, GameObject patientPrefab,
            GameObject couchPrefab, GameObject stethoscopePrefab, int bodyLayer, List<string> problems)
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
                orbitTarget.localPosition = new Vector3(0f, 0.95f, 0f);
                orbitTarget.localRotation = Quaternion.identity;
            }

            var patient = (GameObject)PrefabUtility.InstantiatePrefab(patientPrefab, patientRoot.transform);
            patient.name = "PatientModel";

            var content = new GameObject(ContentRootName);
            SceneManager.MoveGameObjectToScene(content, scene);
            PrefabUtility.InstantiatePrefab(couchPrefab, content.transform);

            var rest = new GameObject("StethoscopeRest").transform;
            rest.SetParent(content.transform, false);
            rest.localPosition = new Vector3(0.55f, 0.575f, -0.1f);
            rest.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var stethoscope = (GameObject)PrefabUtility.InstantiatePrefab(stethoscopePrefab, content.transform);
            stethoscope.transform.SetPositionAndRotation(rest.position, rest.rotation);

            var audioObject = new GameObject("ZoneAudioPlayer");
            audioObject.transform.SetParent(content.transform, false);
            var player = audioObject.AddComponent<ZoneAudioPlayer>();

            var catalog = FindSingle<SceneCatalogSO>();
            var label = BuildHud(content.transform, out var panel, session, catalog);
            BuildEventSystem(content.transform, actions);

            var driver = stethoscope.GetComponent<StethoscopeMouseDriver>();
            driver.Configure(camera, Action(actions, "Place"), Action(actions, "Point"), 1 << bodyLayer, rest,
                (RectTransform)panel.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(driver);

            var controllerObject = new GameObject("TrainerController");
            controllerObject.transform.SetParent(content.transform, false);
            var trainer = controllerObject.AddComponent<TrainerController>();
            trainer.Configure(session, stethoscope.GetComponentInChildren<StethoscopeTip>(),
                player, label, stethoscope, patient.GetComponentsInChildren<ZoneTrigger>(),
                Action(actions, "NewPatient"), Action(actions, "ToggleZones"));

            var quizObject = new GameObject("QuizController");
            quizObject.transform.SetParent(content.transform, false);
            quizObject.AddComponent<QuizController>().Configure(new[] { session }, trainer, panel, FindSingle<AppStateSO>(), catalog.AudioOnlyScene);
        }

        static ContactLabel BuildHud(Transform parent, out QuizPanel panel, SessionConfig session, SceneCatalogSO catalog)
        {
            var hud = new GameObject("TrainerHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            hud.transform.SetParent(parent, false);
            hud.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            var contact = HudText("ContactText", hud.transform, new Vector2(0.5f, 1f), new Vector2(-150f, -24f), 28, FontStyle.Bold);
            HudText("HintText", hud.transform, new Vector2(0.5f, 0f), new Vector2(-150f, 24f), 15, FontStyle.Normal).text =
                "Hold left mouse on the body to listen  ·  Right-drag orbit  ·  Scroll zoom  ·  1–4 views  ·  Z zones  ·  N new patient";

            var label = hud.AddComponent<ContactLabel>();
            label.Configure(contact);
            panel = BuildQuizPanel(hud.transform, "Free listening", new[] { session }, "Audio-only sessions", false);
            return label;
        }

        static QuizPanel BuildQuizPanel(Transform parent, string idleTitle, SessionConfig[] sessions, string switchLabel, bool withPlay)
        {
            var go = new GameObject("QuizPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(300f, 0f);
            go.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.14f, 0.92f);
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 20, 20);
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var title = PanelText("Title", go.transform, 22, FontStyle.Bold, 34f);
            var body = PanelText("Body", go.transform, 17, FontStyle.Normal, 120f);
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

        static Text PanelText(string textName, Transform parent, int size, FontStyle style, float height)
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

        static Button PanelButton(string buttonName, Transform parent, string caption)
        {
            var go = new GameObject(buttonName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 44f;
            var image = go.GetComponent<Image>();
            image.color = new Color(0.20f, 0.27f, 0.32f);
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;

            var text = PanelText("Text", go.transform, 18, FontStyle.Normal, 0f);
            text.text = caption;
            text.alignment = TextAnchor.MiddleCenter;
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return button;
        }

        static InputField PanelInput(string fieldName, Transform parent, string hint)
        {
            var go = new GameObject(fieldName, typeof(RectTransform), typeof(Image), typeof(InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 40f;
            go.GetComponent<Image>().color = new Color(0.92f, 0.94f, 0.95f);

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

        static SessionConfig Session(string assetName)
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

            var hud = new GameObject("TrainerHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            hud.transform.SetParent(content.transform, false);
            hud.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            var panel = BuildQuizPanel(hud.transform, "Audio-only sessions", sessions, "Back to 3D trainer", true);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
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

        static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void BuildEventSystem(Transform parent, List<InputActionReference> actions)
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

        static GameObject MeshPart(string partName, Transform parent, Mesh mesh, Material material, int layer)
        {
            var go = new GameObject(partName) { layer = layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>Saves a mesh, keeping the existing asset's GUID on a rebuild.</summary>
        static Mesh SaveMesh(Mesh mesh)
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
            return existing;
        }

        static Material LitMaterial(string materialName, Color color, float smoothness, float metallic = 0f)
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

        static T FindSingle<T>() where T : Object
        {
            var guids = AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/_Project" });
            return guids.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
