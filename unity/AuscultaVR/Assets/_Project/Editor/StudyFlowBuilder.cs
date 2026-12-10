using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Core;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using AuscultaVR.Study;
using AuscultaVR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Builds the Phase 6 study flow: the run plan and run-state assets, the Menu scene, and the
    /// stage runner and pause menu in the Trainer and audio-only scenes. Safe to run again: it
    /// replaces what it made. Runs at the end of Build Trainer Content, or on its own.
    /// </summary>
    public static class StudyFlowBuilder
    {
        internal const string MenuScenePath = "Assets/_Project/Scenes/Menu.unity";
        const string PlanPath = TrainerContentBuilder.ObjectsFolder + "/StudyRunPlan.asset";
        const string RunStatePath = TrainerContentBuilder.ObjectsFolder + "/StudyRun.asset";
        const string FlowObjectName = "StudyFlow";
        const string MenuRootName = "MenuContent";
        const float MenuWidth = 520f;

        static readonly Color Background = new Color(0.13f, 0.16f, 0.19f);
        static readonly Color Muted = new Color(0.82f, 0.87f, 0.90f);

        [MenuItem("AuscultaVR/Build Study Flow")]
        static void BuildFromMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("AuscultaVR", "Leave Play mode first.", "OK");
                return;
            }
            var problems = new List<string>();
            Apply(problems);
            EditorUtility.DisplayDialog("AuscultaVR", problems.Count == 0 ? "Study flow built and saved." : string.Join("\n", problems), "OK");
        }

        /// <summary>For -batchmode -executeMethod: exits 0 on success, 1 with the problems logged.</summary>
        public static void BuildFromCommandLine()
        {
            var problems = new List<string>();
            Apply(problems);
            foreach (var problem in problems) Debug.LogError("StudyFlowBuilder: " + problem);
            EditorApplication.Exit(problems.Count == 0 ? 0 : 1);
        }

        /// <summary>Builds everything; adds anything that stopped it to <paramref name="problems"/>.</summary>
        public static void Apply(List<string> problems)
        {
            EnsurePlan(problems);
            EnsureRunState();
            var catalog = TrainerContentBuilder.FindSingle<SceneCatalogSO>();
            if (catalog == null)
            {
                problems.Add("No SceneCatalog asset.");
                return;
            }
            // Writes the new menu scene field into the existing asset.
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            if (problems.Count > 0) return;

            BuildMenuScene(problems);
            AddRunner(TrainerContentBuilder.ScenePath, true, problems);
            AddRunner(TrainerContentBuilder.AudioOnlyScenePath, false, problems);
            OrderBuildSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(TrainerContentBuilder.BootstrapScenePath, OpenSceneMode.Single);
        }

        static void EnsurePlan(List<string> problems)
        {
            var plan = AssetDatabase.LoadAssetAtPath<StudyRunPlanSO>(PlanPath);
            bool created = plan == null;
            if (created) plan = ScriptableObject.CreateInstance<StudyRunPlanSO>();
            // Filled before CreateAsset: an asset created empty and filled later can lose its data to a reimport.
            plan.Configure(TrainerContentBuilder.Session("PreTest_A"), TrainerContentBuilder.Session("PreTest_B"),
                TrainerContentBuilder.Session("PostTest_A"), TrainerContentBuilder.Session("PostTest_B"),
                TrainerContentBuilder.Session("Training_Positioned3D"), TrainerContentBuilder.Session("Training_AudioOnly"));
            if (created) AssetDatabase.CreateAsset(plan, PlanPath);
            else EditorUtility.SetDirty(plan);
            AssetDatabase.SaveAssets();
            problems.AddRange(plan.Validate().Select(p => "Study run plan: " + p));
        }

        static void EnsureRunState()
        {
            if (AssetDatabase.LoadAssetAtPath<StudyRunSO>(RunStatePath) != null) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StudyRunSO>(), RunStatePath);
            AssetDatabase.SaveAssets();
        }

        // ---------- Menu scene ----------

        static void BuildMenuScene(List<string> problems)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Assets are loaded after the scene opens, which unloads unused ones.
            var actions = AssetDatabase.LoadAllAssetsAtPath(TrainerContentBuilder.ControlsPath).OfType<InputActionReference>().ToList();
            if (actions.Count == 0)
            {
                problems.Add("Input action references not found.");
                return;
            }

            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;

            var root = new GameObject(MenuRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var toneObject = new GameObject("LevelCheckTone", typeof(AudioSource));
            toneObject.transform.SetParent(root.transform, false);
            var tone = toneObject.GetComponent<AudioSource>();
            tone.playOnAwake = false;
            tone.spatialBlend = 0f;

            var hud = TrainerContentBuilder.HudCanvas(root.transform);
            hud.name = "MenuHUD";
            var panel = Panel(hud.transform, "MenuPanel", MenuWidth);
            var title = TrainerContentBuilder.PanelText("Title", panel, 22, FontStyle.Bold, 32f);
            var body = TrainerContentBuilder.PanelText("Body", panel, 14, FontStyle.Normal, 40f);
            body.color = Muted;

            var rows = Column("SetupRows", panel);
            Label("CodeLabel", rows, "Participant code (leave blank for a demo run)");
            var code = TrainerContentBuilder.PanelInput("ParticipantCode", rows, "e.g. P001");
            Label("ConditionLabel", rows, "Condition (training)");
            var conditionRow = Row("Condition", rows);
            var conditions = new[]
            {
                TrainerContentBuilder.PanelButton("Condition_3D", conditionRow, "3D trainer"),
                TrainerContentBuilder.PanelButton("Condition_AudioOnly", conditionRow, "Audio-only"),
            };
            Label("OrderLabel", rows, "Test order (before, after)");
            var orderRow = Row("Order", rows);
            var orders = new[]
            {
                TrainerContentBuilder.PanelButton("Order_AB", orderRow, "Set A, then set B"),
                TrainerContentBuilder.PanelButton("Order_BA", orderRow, "Set B, then set A"),
            };
            var toneButton = TrainerContentBuilder.PanelButton("Tone", rows, "Play level-check tone");

            var buttons = Enumerable.Range(0, 4).Select(i => TrainerContentBuilder.PanelButton("Action_" + i, panel, "")).ToArray();
            TrainerContentBuilder.BuildEventSystem(root.transform, actions);

            var controller = new GameObject("StudyMenu").AddComponent<StudyMenuController>();
            controller.transform.SetParent(root.transform, false);
            controller.Configure(AssetDatabase.LoadAssetAtPath<StudyRunSO>(RunStatePath), AssetDatabase.LoadAssetAtPath<StudyRunPlanSO>(PlanPath),
                TrainerContentBuilder.FindSingle<SceneCatalogSO>(), TrainerContentBuilder.FindSingle<AppStateSO>(), title, body, code,
                rows.gameObject, conditions, orders, toneButton, buttons, tone);

            EditorSceneManager.SaveScene(scene, MenuScenePath);
            TrainerContentBuilder.AddToBuildSettings(MenuScenePath);
        }

        // ---------- Runner and pause menu ----------

        static void AddRunner(string scenePath, bool trainer, List<string> problems)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == TrainerContentBuilder.ContentRootName);
            var quiz = root != null ? root.GetComponentInChildren<QuizController>(true) : null;
            if (quiz == null)
            {
                problems.Add($"{scenePath}: no {TrainerContentBuilder.ContentRootName} with a QuizController.");
                return;
            }
            var old = root.transform.Find(FlowObjectName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var flow = new GameObject(FlowObjectName);
            flow.transform.SetParent(root.transform, false);
            var controls = new List<Behaviour>();
            if (trainer)
            {
                controls.AddRange(Object.FindObjectsByType<StethoscopeMouseDriver>(FindObjectsInactive.Include));
                controls.AddRange(Object.FindObjectsByType<OrbitCameraController>(FindObjectsInactive.Include));
            }
            var pause = BuildPauseMenu(flow.transform, controls.ToArray());
            flow.AddComponent<StudyStageRunner>().Configure(AssetDatabase.LoadAssetAtPath<StudyRunSO>(RunStatePath),
                AssetDatabase.LoadAssetAtPath<StudyRunPlanSO>(PlanPath), TrainerContentBuilder.FindSingle<SceneCatalogSO>(),
                quiz, pause, trainer);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static PauseMenu BuildPauseMenu(Transform parent, Behaviour[] controls)
        {
            var canvas = TrainerContentBuilder.HudCanvas(parent);
            canvas.name = "PauseCanvas";
            canvas.GetComponent<Canvas>().sortingOrder = 50;

            var overlay = new GameObject("Overlay", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(canvas.transform, false);
            var rect = overlay.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            // Opaque enough to hide the scene while the next one loads, and it blocks clicks.
            overlay.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.09f, 0.92f);

            var panel = Panel(overlay.transform, "PausePanel", 380f);
            var title = TrainerContentBuilder.PanelText("Title", panel, 20, FontStyle.Bold, 30f);
            var body = TrainerContentBuilder.PanelText("Body", panel, 14, FontStyle.Normal, 20f);
            body.color = Muted;
            var resume = TrainerContentBuilder.PanelButton("Resume", panel, "Resume");
            var leave = TrainerContentBuilder.PanelButton("Leave", panel, "End run");
            var confirm = TrainerContentBuilder.PanelButton("Confirm", panel, "End run");
            var back = TrainerContentBuilder.PanelButton("Back", panel, "Back");

            var menu = parent.gameObject.AddComponent<PauseMenu>();
            menu.Configure(overlay, title, body, resume, leave, confirm, back, controls);
            return menu;
        }

        // ---------- Layout helpers ----------

        static Transform Panel(Transform parent, string panelName, float width)
        {
            var go = new GameObject(panelName, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(Outline));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, 0f);
            go.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.55f, 0.68f, 0.76f, 0.22f);
            outline.effectDistance = new Vector2(1f, -1f);
            var image = go.GetComponent<Image>();
            image.sprite = TrainerContentBuilder.RoundedSprite();
            image.type = Image.Type.Sliced;
            image.color = TrainerContentBuilder.UiPanel;
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return go.transform;
        }

        static Transform Column(string columnName, Transform parent)
        {
            var go = new GameObject(columnName, typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return go.transform;
        }

        static Transform Row(string rowName, Transform parent)
        {
            var go = new GameObject(rowName, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 34f;
            var layout = go.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 7f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return go.transform;
        }

        static void Label(string labelName, Transform parent, string text)
        {
            var label = TrainerContentBuilder.PanelText(labelName, parent, 12, FontStyle.Bold, 16f);
            label.text = text;
            label.color = Muted;
        }

        /// <summary>Bootstrap first, then Menu, then the rest in their existing order.</summary>
        static void OrderBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            int Rank(EditorBuildSettingsScene s) =>
                s.path == TrainerContentBuilder.BootstrapScenePath ? 0 : s.path == MenuScenePath ? 1 : 2;
            EditorBuildSettings.scenes = scenes.Select((s, i) => (s, i)).OrderBy(p => Rank(p.s)).ThenBy(p => p.i).Select(p => p.s).ToArray();
        }
    }
}
