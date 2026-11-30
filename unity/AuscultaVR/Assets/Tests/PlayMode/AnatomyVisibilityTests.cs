using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Anatomy;
using AuscultaVR.Core;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using AuscultaVR.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    /// <summary>
    /// Anatomy and waveforms are study-sensitive: they must exist only in free listening, and never
    /// reach a quiz, a session or the audio-only condition.
    /// </summary>
    public class AnatomyVisibilityTests
    {
        AnatomyVisualController anatomy;
        QuizController quiz;
        TrainerController trainer;
        StethoscopeMouseDriver driver;
        List<Pointer> realPointers;

        // A real cursor resting over a zone would otherwise count as hovering it.
        [SetUp]
        public void RemoveRealPointers()
        {
            realPointers = InputSystem.devices.OfType<Pointer>().ToList();
            foreach (var pointer in realPointers)
                InputSystem.RemoveDevice(pointer);
        }

        [TearDown]
        public void RestoreRealPointers()
        {
            foreach (var pointer in realPointers)
                InputSystem.AddDevice(pointer);
        }

        WaveformView waveform;
        ZoneTrigger zone;

        IEnumerator LoadTrainer()
        {
            SceneManager.LoadScene("Trainer", LoadSceneMode.Single);
            yield return null;
            yield return null;
            anatomy = Object.FindAnyObjectByType<AnatomyVisualController>();
            quiz = Object.FindAnyObjectByType<QuizController>();
            trainer = Object.FindAnyObjectByType<TrainerController>();
            driver = Object.FindAnyObjectByType<StethoscopeMouseDriver>();
            waveform = Object.FindAnyObjectByType<WaveformView>();
            zone = Object.FindObjectsByType<ZoneTrigger>(FindObjectsInactive.Exclude).First(z => z.Zone.PositionId == "anterior-right");
            Assert.IsNotNull(anatomy);
        }

        IEnumerator RestOnZone()
        {
            driver.enabled = false;
            driver.transform.position = zone.transform.position;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.35f);
        }

        static float GlobalReveal => Shader.GetGlobalFloat("_RevealAmount");

        static IEnumerable<Renderer> Internals()
        {
            return GameObject.Find("Patient/PatientModel/SkeletalSystem").GetComponentsInChildren<Renderer>(true)
                .Concat(GameObject.Find("Patient/PatientModel/RespiratorySystem").GetComponentsInChildren<Renderer>(true));
        }

        [UnityTest]
        public IEnumerator InternalsStartHidden()
        {
            yield return LoadTrainer();
            yield return null;
            Assert.AreEqual(0f, anatomy.Amount);
            Assert.AreEqual(0f, GlobalReveal);
            Assert.IsFalse(Internals().Any(r => r.enabled));
        }

        [UnityTest]
        public IEnumerator AnatomyModeOpensInFreeListening()
        {
            yield return LoadTrainer();
            anatomy.CycleView();
            yield return new WaitForSecondsRealtime(0.45f);
            Assert.AreEqual(AnatomyView.RibCage, anatomy.View);
            Assert.AreEqual(1f, anatomy.Amount);
            Assert.AreEqual(1f, GlobalReveal);
            Assert.IsTrue(Internals().Any(r => r.enabled));
        }

        [UnityTest]
        public IEnumerator EverythingClosesWhenASessionStarts()
        {
            yield return LoadTrainer();
            anatomy.CycleView();
            yield return new WaitForSecondsRealtime(0.45f);

            quiz.StartQuiz();
            yield return new WaitForSecondsRealtime(0.45f);

            Assert.IsFalse(trainer.IsFreeListening);
            Assert.AreEqual(AnatomyView.Body, anatomy.View);
            Assert.AreEqual(0f, GlobalReveal);
            Assert.IsFalse(Internals().Any(r => r.enabled));
        }

        [UnityTest]
        public IEnumerator AnatomyCannotBeOpenedDuringASession()
        {
            yield return LoadTrainer();
            quiz.StartQuiz();
            anatomy.CycleView();
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(AnatomyView.Body, anatomy.View);
            Assert.AreEqual(0f, GlobalReveal);
        }

        [UnityTest]
        public IEnumerator ContactHighlightsTheMappedLobeOnly()
        {
            yield return LoadTrainer();
            var mapped = GameObject.Find("Patient/PatientModel/RespiratorySystem/RightLung/right_upper").GetComponent<Renderer>();
            var other = GameObject.Find("Patient/PatientModel/RespiratorySystem/LeftLung/left_upper").GetComponent<Renderer>();
            yield return RestOnZone();

            Assert.IsTrue(mapped.HasPropertyBlock(), "the zone's lobe must be highlighted");
            Assert.IsFalse(other.HasPropertyBlock(), "the other side must not be");

            driver.transform.position = new Vector3(0f, 50f, 0f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsFalse(mapped.HasPropertyBlock(), "the highlight must clear on lifting off");
        }

        [UnityTest]
        public IEnumerator WaveformShowsWhileFreeListening()
        {
            yield return LoadTrainer();
            yield return RestOnZone();
            yield return null;
            Assert.IsNotNull(trainer.ActiveZone);
            Assert.IsTrue(waveform.IsShowing);
        }

        [UnityTest]
        public IEnumerator WaveformStaysHiddenForAnUnansweredQuestion()
        {
            yield return LoadTrainer();
            quiz.StartQuiz();
            zone = Object.FindObjectsByType<ZoneTrigger>(FindObjectsInactive.Exclude).First(z => z.Zone == quiz.Round.Current.Zone);
            yield return RestOnZone();
            yield return null;

            Assert.AreEqual(1, quiz.Round.PlaysUsed, "the question clip must be playing");
            Assert.IsFalse(waveform.IsShowing);
        }

        [UnityTest]
        public IEnumerator ControlGuideHidesAnatomyDuringASession()
        {
            yield return LoadTrainer();
            yield return null;
            var guide = Object.FindAnyObjectByType<ControlGuide>();
            StringAssert.Contains("Anatomy", guide.Current);

            quiz.StartQuiz();
            yield return null;
            StringAssert.DoesNotContain("Anatomy", guide.Current);
            StringAssert.Contains("Stethoscope", guide.Current);

            quiz.Close();
            yield return null;
            StringAssert.Contains("Anatomy", guide.Current);
        }

        [UnityTest]
        public IEnumerator MarkersShowOnlyPlainStateDuringASession()
        {
            yield return LoadTrainer();
            var markers = Object.FindAnyObjectByType<ZoneMarkerPresenter>();
            yield return RestOnZone();
            Assert.AreEqual(ZoneMarkerPresenter.MarkerState.Active, markers.StateOf(zone));

            quiz.StartQuiz();
            yield return null;
            Assert.AreEqual(ZoneMarkerPresenter.MarkerState.Default, markers.StateOf(zone));
        }

        [UnityTest]
        public IEnumerator VisitedZoneIsMarkedCompletedInFreeListening()
        {
            yield return LoadTrainer();
            var markers = Object.FindAnyObjectByType<ZoneMarkerPresenter>();
            yield return RestOnZone();
            driver.transform.position = new Vector3(0f, 50f, 0f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(ZoneMarkerPresenter.MarkerState.Completed, markers.StateOf(zone));
        }

        [UnityTest]
        public IEnumerator DashboardShowsOnlyInFreeListeningAndNeverCoversThePanel()
        {
            yield return LoadTrainer();
            yield return null;
            var dashboard = Object.FindAnyObjectByType<MedicalDashboard>();
            Assert.IsTrue(dashboard.IsShowing);
            var panel = new Vector3[4];
            var top = new Vector3[4];
            ((RectTransform)Object.FindAnyObjectByType<QuizPanel>().transform).GetWorldCorners(panel);
            dashboard.TopPanel.GetWorldCorners(top);
            Assert.Less(top[1].y, panel[0].y, "the lung panel must sit below the start panel");

            quiz.StartQuiz();
            yield return null;
            Assert.IsFalse(dashboard.IsShowing);
            Assert.IsFalse(dashboard.TopPanel.gameObject.activeInHierarchy, "no anatomy picture during a session");
            quiz.Close();
            yield return null;
            Assert.IsTrue(dashboard.IsShowing);
        }

        [UnityTest]
        public IEnumerator CurrentSoundNamesTheLocationAndNeverTheLabel()
        {
            yield return LoadTrainer();
            yield return null;
            var dashboard = Object.FindAnyObjectByType<MedicalDashboard>();
            yield return RestOnZone();
            Assert.AreEqual(zone.Zone.DisplayName, dashboard.Location);
        }

        [UnityTest]
        public IEnumerator DemonstrationsStayOffWithoutLicensedClips()
        {
            yield return LoadTrainer();
            var dashboard = Object.FindAnyObjectByType<MedicalDashboard>();
            Assert.AreEqual(4, dashboard.DemonstrationCount);
            Assert.IsFalse(dashboard.AnyDemonstrationEnabled);
        }

        [UnityTest]
        public IEnumerator PanelStaysInsideTheWindow()
        {
            yield return LoadTrainer();
            yield return null;
            var panel = (RectTransform)Object.FindAnyObjectByType<QuizPanel>().transform;
            quiz.StartQuiz();
            yield return null;
            yield return null;
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            Assert.GreaterOrEqual(corners[0].y, 0f);
            Assert.LessOrEqual(corners[1].y, Screen.height);
            Assert.GreaterOrEqual(corners[0].x, 0f);
            Assert.LessOrEqual(corners[2].x, Screen.width);
        }

        [UnityTest]
        public IEnumerator PatientSitsCentredLeftOfThePanel()
        {
            yield return LoadTrainer();
            yield return new WaitForSecondsRealtime(0.1f);
            var panel = (RectTransform)Object.FindAnyObjectByType<QuizPanel>().transform;
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            var chest = Camera.main.WorldToScreenPoint(GameObject.Find("Patient/OrbitTarget").transform.position);
            Assert.AreEqual(corners[0].x / 2f, chest.x, Screen.width * 0.03f, "the target must be in the middle of the free space");
        }

        [UnityTest]
        public IEnumerator AudioOnlySceneHasNoAnatomyOrWaveform()
        {
            SceneManager.LoadScene("AudioOnlyBaseline", LoadSceneMode.Single);
            yield return null;
            yield return null;
            Assert.IsNull(Object.FindAnyObjectByType<AnatomyVisualController>(FindObjectsInactive.Include));
            Assert.IsNull(Object.FindAnyObjectByType<WaveformView>(FindObjectsInactive.Include));
            Assert.IsNull(Object.FindAnyObjectByType<MedicalDashboard>(FindObjectsInactive.Include));
            Assert.IsNull(GameObject.Find("Patient"));
            Assert.AreEqual(0f, GlobalReveal, "nothing may stay open from the 3D scene");
        }
    }
}
