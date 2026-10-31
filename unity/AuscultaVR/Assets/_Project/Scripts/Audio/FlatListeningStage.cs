using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.UI;
using UnityEngine;

namespace AuscultaVR.Audio
{
    /// <summary>Audio-only presentation: a Play button and ordinary 2D audio, with no body or position.</summary>
    public sealed class FlatListeningStage : MonoBehaviour, IQuizStage
    {
        [SerializeField] ZoneAudioPlayer audioPlayer;
        [SerializeField] QuizPanel panel;

        IListeningOverride quiz;

        void OnEnable()
        {
            if (panel != null) panel.PlayRequested += Play;
        }

        void OnDisable()
        {
            if (panel != null) panel.PlayRequested -= Play;
        }

        public void Begin(IListeningOverride listening) => quiz = listening;

        public void ShowQuestion(ClipEntry clip) => audioPlayer.Stop();

        public void Refresh() => audioPlayer.Stop();

        public void End()
        {
            quiz = null;
            audioPlayer.Stop();
        }

        /// <summary>Plays the current clip once, if the quiz allows another play.</summary>
        public void Play()
        {
            if (quiz == null) return;
            var clip = quiz.RequestPlay();
            if (clip != null)
                audioPlayer.Play(clip.AudioClip, Vector3.zero, quiz.Volume * clip.Zone.VolumeTrim, false);
        }

        internal void Configure(ZoneAudioPlayer player, QuizPanel quizPanel)
        {
            audioPlayer = player;
            panel = quizPanel;
        }
    }
}
