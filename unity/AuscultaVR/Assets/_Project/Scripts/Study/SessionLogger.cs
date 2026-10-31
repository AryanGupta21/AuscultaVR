using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>What stays the same for every row of a session.</summary>
    public struct SessionInfo
    {
        public string ParticipantCode;
        public string Condition;
        public string SessionType;
        public string ConfigId;
        public string PoolId;
        public int Seed;
        public string SoftwareVersion;
        public int QuestionCount;
        public DateTime StartedUtc;
    }

    /// <summary>One answered question. Times are milliseconds from a monotonic clock.</summary>
    public struct AnswerRecord
    {
        public int QuestionNumber;
        public string ClipId;
        public string SubjectId;
        /// <summary>Empty in the audio-only condition.</summary>
        public string PositionId;
        public string TrueLabel;
        public string ChosenLabel;
        public bool Correct;
        public int PlaysUsed;
        /// <summary>From the question appearing to the first play; negative if never played.</summary>
        public long FirstPlayMs;
        /// <summary>From the question appearing to Submit.</summary>
        public long LatencyMs;
        /// <summary>From the session starting to Submit.</summary>
        public long ElapsedMs;
    }

    /// <summary>
    /// Writes one CSV file per session. A file is never reused, and each row is flushed as it is
    /// written, so a crash keeps the answers so far. A file without an end record was interrupted.
    /// Format: docs/study-protocol.md. Write failures are reported, never thrown into the quiz.
    /// </summary>
    public sealed class SessionLogger : IDisposable
    {
        public static readonly string[] Columns =
        {
            "record", "participant_code", "session_id", "condition", "session_type", "config_id", "pool_id",
            "seed", "software_version", "started_utc", "question_number", "question_count", "attempt",
            "clip_id", "subject_id", "position_id", "true_label", "chosen_label", "correct", "plays_used",
            "first_play_ms", "latency_ms", "elapsed_ms", "status",
        };

        readonly SessionInfo info;
        readonly string started;
        StreamWriter writer;
        bool finished;

        public SessionLogger(string directory, SessionInfo info)
        {
            this.info = info;
            started = info.StartedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            SessionId = $"{info.ParticipantCode}-{Safe(info.ConfigId)}-{info.StartedUtc.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture)}";
            try
            {
                Directory.CreateDirectory(directory);
                writer = OpenNew(directory);
                Write(CsvWriter.Row(Columns));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Fail(e);
            }
        }

        public string SessionId { get; private set; }
        public string FilePath { get; private set; }

        /// <summary>True if results are not being saved.</summary>
        public bool Failed { get; private set; }

        public void LogAnswer(AnswerRecord a)
        {
            WriteRow("answer", a.QuestionNumber.ToString(CultureInfo.InvariantCulture), "1", a.ClipId, a.SubjectId, a.PositionId,
                a.TrueLabel, a.ChosenLabel, a.Correct ? "true" : "false", Number(a.PlaysUsed),
                a.FirstPlayMs >= 0 ? Number(a.FirstPlayMs) : "", Number(a.LatencyMs), Number(a.ElapsedMs), "");
        }

        /// <param name="status">"complete" or "cancelled".</param>
        public void Finish(string status, long elapsedMs)
        {
            if (finished) return;
            finished = true;
            WriteRow("end", "", "", "", "", "", "", "", "", "", "", "", Number(elapsedMs), status);
            Dispose();
        }

        public void Dispose()
        {
            writer?.Dispose();
            writer = null;
        }

        void WriteRow(string record, string question, string attempt, string clip, string subject, string position,
            string truth, string chosen, string correct, string plays, string firstPlay, string latency, string elapsed, string status)
        {
            Write(CsvWriter.Row(new[]
            {
                record, info.ParticipantCode, SessionId, info.Condition, info.SessionType, info.ConfigId, info.PoolId,
                Number(info.Seed), info.SoftwareVersion, started, question, Number(info.QuestionCount), attempt,
                clip, subject, position, truth, chosen, correct, plays, firstPlay, latency, elapsed, status,
            }));
        }

        void Write(string line)
        {
            if (writer == null) return;
            try
            {
                writer.Write(line);
                writer.Write('\n');
                writer.Flush();
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException)
            {
                Fail(e);
            }
        }

        // FileMode.CreateNew fails rather than replaces, so an existing session is never touched.
        StreamWriter OpenNew(string directory)
        {
            string id = SessionId;
            for (int attempt = 1; ; attempt++)
            {
                if (attempt > 1) SessionId = $"{id}-{attempt}";
                string path = Path.Combine(directory, SessionId + ".csv");
                if (File.Exists(path)) continue;
                var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                FilePath = path;
                return new StreamWriter(stream, new UTF8Encoding(false));
            }
        }

        void Fail(Exception e)
        {
            Failed = true;
            Debug.LogError($"SessionLogger: results are not being saved: {e.Message}");
            Dispose();
        }

        static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

        static string Safe(string text)
        {
            var safe = new StringBuilder();
            foreach (char c in text ?? "")
                safe.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '_');
            return safe.ToString();
        }
    }
}
