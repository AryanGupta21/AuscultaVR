using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using AuscultaVR.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    /// <summary>Exercises the real Trainer scene and imported clips.</summary>
    public class TrainerSceneTests
    {
        ZoneTrigger[] zones;
        TrainerController controller;
        StethoscopeMouseDriver driver;
        ZoneAudioPlayer player;
        Camera view;
        ClipLibrarySO library;

        InputSettings.BackgroundBehavior savedBackground;
        InputSettings.EditorInputBehaviorInPlayMode savedEditorInput;
        bool savedRunInBackground;
        Mouse testMouse;
        List<Pointer> realPointers;

        // The Editor drops device input while it lacks focus, so tests must not depend on focus.
        [SetUp]
        public void SetUp()
        {
            savedRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            savedBackground = InputSystem.settings.backgroundBehavior;
            savedEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // Real pointers are removed, not disabled: a Vector2 action follows the largest value among
            // its bound devices, and a disabled mouse keeps its last position and can outvote the test's.
            realPointers = InputSystem.devices.OfType<Pointer>().ToList();
            foreach (var pointer in realPointers)
                InputSystem.RemoveDevice(pointer);
            testMouse = InputSystem.AddDevice<Mouse>("TestMouse");
            testMouse.MakeCurrent();
        }

        [TearDown]
        public void TearDown()
        {
            Application.runInBackground = savedRunInBackground;
            InputSystem.RemoveDevice(testMouse);
            foreach (var pointer in realPointers)
                InputSystem.AddDevice(pointer);
            InputSystem.settings.backgroundBehavior = savedBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = savedEditorInput;
        }

        void SetMouse(Vector2 position, bool leftPressed)
        {
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(testMouse, leftPressed ? state.WithButton(MouseButton.Left) : state);
            InputSystem.Update();
            Assert.AreEqual(leftPressed, testMouse.leftButton.isPressed, "the simulated press must reach the device");
        }

        IEnumerator LoadTrainer()
        {
            SceneManager.LoadScene("Trainer", LoadSceneMode.Single);
            yield return null;
            yield return null;
            zones = Object.FindObjectsByType<ZoneTrigger>(FindObjectsInactive.Exclude);
            controller = Object.FindAnyObjectByType<TrainerController>();
            driver = Object.FindAnyObjectByType<StethoscopeMouseDriver>();
            player = Object.FindAnyObjectByType<ZoneAudioPlayer>();
            view = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
#if UNITY_EDITOR
            var guids = UnityEditor.AssetDatabase.FindAssets("t:ClipLibrarySO", new[] { "Assets/_Project" });
            library = UnityEditor.AssetDatabase.LoadAssetAtPath<ClipLibrarySO>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
#endif
            if (library == null || !library.Usable.Any())
                Assert.Ignore("clips are not imported");
        }

        static ViewPreset PresetFor(string positionId)
        {
            if (positionId.StartsWith("posterior")) return ViewPreset.Back;
            if (positionId == "lateral-left") return ViewPreset.PatientLeft;
            if (positionId == "lateral-right") return ViewPreset.PatientRight;
            return ViewPreset.Front;
        }

        [UnityTest]
        public IEnumerator EveryZoneCanBeReachedThroughTheRealCamera()
        {
            yield return LoadTrainer();
            yield return new WaitForSecondsRealtime(0.1f);
            int body = LayerMask.GetMask("PatientBody");
            var orbit = view.GetComponent<OrbitCameraController>();
            foreach (var zone in zones)
            {
                orbit.SetPreset(PresetFor(zone.Zone.PositionId));
                yield return new WaitForSecondsRealtime(0.7f);
                var ray = view.ScreenPointToRay(view.WorldToScreenPoint(zone.transform.position));
                var inView = view.WorldToViewportPoint(zone.transform.position);
                Assert.IsTrue(inView.x > 0f && inView.x < 1f && inView.y > 0f && inView.y < 1f, zone.name + " must be on screen in its view");
                Assert.IsTrue(Physics.Raycast(ray, out var hit, 5f, body), zone.name);
                Assert.Less(Vector3.Distance(hit.point, zone.transform.position), zone.GetComponent<SphereCollider>().radius, zone.name);
                Assert.AreEqual("Skin", hit.collider.name, zone.name + " must be reached on skin, not on the gown");
            }
        }

        [UnityTest]
        public IEnumerator StartViewFramesHeadToWaistClosely()
        {
            yield return LoadTrainer();
            yield return new WaitForSecondsRealtime(0.1f);
            float head = view.WorldToViewportPoint(new Vector3(0f, 1.4f, 0f)).y;
            float waist = view.WorldToViewportPoint(new Vector3(0f, 0.75f, 0.06f)).y;
            Assert.Less(head, 1f, "the head must stay in view");
            Assert.Greater(waist, 0f, "the waist must stay in view");
            Assert.That(head - waist, Is.InRange(0.6f, 0.75f), "the patient should fill most of the view's height");
        }

        [UnityTest]
        public IEnumerator EveryZoneCanBeReachedFromItsPresetView()
        {
            yield return LoadTrainer();
            Assert.AreEqual(7, zones.Length);
            int body = LayerMask.GetMask("PatientBody");
            var centre = GameObject.Find("Patient/OrbitTarget").transform.position;

            foreach (var zone in zones)
            {
                float yaw = OrbitCameraMath.PresetYaw(PresetFor(zone.Zone.PositionId));
                var preset = PresetFor(zone.Zone.PositionId);
                var eye = centre + OrbitCameraMath.LocalOffset(yaw, OrbitCameraMath.PresetPitch(preset), OrbitCameraMath.PresetDistance(preset));
                var direction = (zone.transform.position - eye).normalized;

                Assert.IsTrue(Physics.Raycast(eye, direction, out var hit, 5f, body, QueryTriggerInteraction.Ignore), zone.name);
                float radius = zone.GetComponent<SphereCollider>().radius;
                Assert.Less(Vector3.Distance(hit.point, zone.transform.position), radius, $"{zone.name}: view blocked by {hit.collider.name}");
            }
        }

        [UnityTest]
        public IEnumerator EveryZonePlaysOneOfItsOwnClips()
        {
            yield return LoadTrainer();
            driver.enabled = false;

            foreach (var zone in zones)
            {
                driver.transform.position = zone.transform.position;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                yield return new WaitForSecondsRealtime(0.3f);

                Assert.AreSame(zone, controller.ActiveZone, zone.name);
                var clip = player.ActiveSource.clip;
                CollectionAssert.Contains(library.ClipsFor(zone.Zone).Select(c => c.AudioClip).ToList(), clip, zone.name);
                Assert.AreEqual(zone.transform.position, player.ActiveSource.transform.position);
            }
            driver.transform.position = new Vector3(0f, 50f, 0f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsNull(controller.ActiveZone);
        }

        [UnityTest]
        public IEnumerator QuizPanelDrivesARoundAndHidesTheAnswer()
        {
            yield return LoadTrainer();
            var quiz = Object.FindAnyObjectByType<QuizController>();
            var panel = Object.FindAnyObjectByType<QuizPanel>();
            Assert.IsNotNull(quiz);
            Assert.IsNotNull(panel);
            Assert.IsTrue(panel.StartButton.gameObject.activeSelf);

            panel.StartButton.onClick.Invoke();
            Assert.AreEqual(16, quiz.Round.Count);
            var clip = quiz.Round.Current;
            StringAssert.Contains(clip.Zone.DisplayName, panel.Body);
            StringAssert.DoesNotContain(clip.ClipId, panel.Body);
            Assert.IsTrue(panel.AnswerButton(ClipLabel.Normal).interactable, "answers are open without listening");
            Assert.IsFalse(panel.SubmitButton.interactable, "submit needs a selection");

            panel.AnswerButton(clip.Label).onClick.Invoke();
            Assert.IsTrue(panel.SubmitButton.interactable);
            panel.SubmitButton.onClick.Invoke();
            StringAssert.Contains("Correct", panel.Body);
            Assert.IsTrue(panel.NextButton.gameObject.activeSelf);

            panel.CancelButton.onClick.Invoke();
            Assert.IsNull(quiz.Round);
            Assert.IsTrue(panel.StartButton.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator PressOnThePanelDoesNotPlaceTheStethoscope()
        {
            yield return LoadTrainer();
            var panel = (RectTransform)Object.FindAnyObjectByType<QuizPanel>().transform;
            // Stretch the panel over the patient so the press has a body behind it to hit.
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.sizeDelta = Vector2.zero;
            var overBody = view.WorldToScreenPoint(zones.First(z => z.Zone.PositionId == "anterior-right").transform.position);

            SetMouse(overBody, true);
            yield return null;
            yield return null;

            Assert.IsFalse(driver.IsPlaced);
        }

        [UnityTest]
        public IEnumerator StethoscopeStillWorksAfterVisitingTheAudioOnlyScene()
        {
            SceneManager.LoadScene("AudioOnlyBaseline", LoadSceneMode.Single);
            yield return null;
            yield return null;
            yield return LoadTrainer();
            yield return PlaceOnAnteriorRight();
        }

        [UnityTest]
        public IEnumerator MouseDriverPlacesTheChestPieceOnTheBody()
        {
            yield return LoadTrainer();
            yield return PlaceOnAnteriorRight();
        }

        [UnityTest]
        public IEnumerator TubingFollowsTheChestPieceAndReturnsToRest()
        {
            yield return LoadTrainer();
            var tubing = driver.GetComponent<StethoscopeTubing>();
            var headset = driver.transform.Find("Visual/Headset").gameObject;
            var shadow = driver.transform.Find("Visual/ContactShadow").gameObject;
            Assert.That(headset.activeSelf, Is.True, "The headset lies on the couch at rest.");
            Assert.That(shadow.activeSelf, Is.False, "No contact shadow at rest.");

            var screen = view.WorldToScreenPoint(zones.First(z => z.Zone.PositionId == "anterior-right").transform.position);
            SetMouse(screen, true);
            yield return null;
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(driver.IsPlaced, Is.True, DriverInputState(screen));
            Assert.That(headset.activeSelf, Is.False, "The headset is worn, so not on the couch.");
            Assert.That(shadow.activeSelf, Is.True);
            Assert.That(Vector3.Distance(tubing.FirstPoint, driver.transform.position), Is.LessThan(0.06f), "The tubing starts at the stem.");
            var end = view.WorldToViewportPoint(tubing.LastPoint);
            Assert.That(end.y < 0f || end.y > 1f || end.x < 0f || end.x > 1f || end.z < 0f, Is.True, $"The worn end must be off screen, was {end}.");

            SetMouse(screen, false);
            yield return null;
            yield return null;
            Assert.That(driver.IsPlaced, Is.False);
            Assert.That(headset.activeSelf, Is.True);
            Assert.That(shadow.activeSelf, Is.False);
            Assert.That(Vector3.Distance(tubing.FirstPoint, driver.transform.position), Is.LessThan(0.06f), "The tubing returned with the chest-piece.");
        }

        // Says which input the driver was reading, because a failure here has depended on the real mouse.
        string DriverInputState(Vector3 screen)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object Field(string name) => typeof(StethoscopeMouseDriver).GetField(name, flags)?.GetValue(driver);
            var place = (Field("place") as InputActionReference)?.action;
            var point = (Field("point") as InputActionReference)?.action;
            bool body = Physics.Raycast(view.ScreenPointToRay(screen), 5f, LayerMask.GetMask("PatientBody"));
            string devices = string.Join(", ", InputSystem.devices.OfType<Pointer>().Select(p => $"{p.name} enabled {p.enabled}"));
            return $"screen {screen}, body under pointer {body}, place pressed {place?.IsPressed()} from {place?.activeControl?.path}, " +
                $"point {point?.ReadValue<Vector2>()} from {point?.activeControl?.path}, blocked {Field("pressBlocked")}, pointers: {devices}";
        }

        IEnumerator PlaceOnAnteriorRight()
        {
            var zone = zones.First(z => z.Zone.PositionId == "anterior-right");
            var restPosition = driver.transform.position;

            var screen = view.WorldToScreenPoint(zone.transform.position);
            SetMouse(screen, true);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.IsTrue(driver.IsPlaced, DriverInputState(screen));
            Assert.IsTrue(driver.GetComponent<ClinicianHandPresenter>().IsShown, "the hand must hold a placed chest-piece");
            Assert.Less(Vector3.Distance(driver.transform.position, zone.transform.position), 0.03f);
            Assert.Greater(Vector3.Dot(driver.transform.forward, zone.transform.forward), 0.7f, "chest-piece must face the skin");
            Assert.AreSame(zone, controller.ActiveZone);

            SetMouse(screen, false);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.IsFalse(driver.IsPlaced);
            yield return null;
            Assert.IsFalse(driver.GetComponent<ClinicianHandPresenter>().IsShown, "no hand on the resting stethoscope");
            Assert.AreEqual(restPosition, driver.transform.position);
            Assert.IsNull(controller.ActiveZone);
        }
    }
}
