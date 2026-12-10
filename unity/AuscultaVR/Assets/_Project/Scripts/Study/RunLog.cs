using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AuscultaVR.Data;
using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>What a run file says about a run, enough to show results or resume it.</summary>
    public sealed class RunSummary
    {
        public string FilePath = "";
        public string RunId = "";
        public string ParticipantCode = "";
        public StudyCondition Condition;
        public TestOrder Order;
        public readonly List<StageResult> Completed = new List<StageResult>();
        /// <summary>A stage that started and has no end row: the app stopped during it.</summary>
        public StageKind? OpenStage;
        /// <summary>How often the next stage has already been started; above zero means it was interrupted.</summary>
        public int PreviousStarts;
        /// <summary>"complete", "ended", or empty while the run is open.</summary>
        public string EndStatus = "";

        public bool IsComplete => EndStatus == "complete";
    }

    /// <summary>
    /// One CSV per study run, linking the run's stages to their session files. Rows are appended
    /// and flushed as things happen, so a crash leaves a readable record, and a resumed run
    /// continues in the same file. Format: docs/study-protocol.md. Write failures are reported,
    /// never thrown into the run.
    /// </summary>
    public sealed class RunLog
    {
        public static readonly string[] Columns =
        {
            "record", "run_id", "participant_code", "condition", "test_order", "software_version", "time_utc",
            "stage_number", "stage", "config_id", "session_file", "status", "correct", "question_count", "duration_ms",
        };

        readonly StudyRun run;
        readonly string version;

        /// <summary>Opens the run's file, creating it with a header if it does not exist.</summary>
        public RunLog(string directory, StudyRun run, string softwareVersion)
        {
            this.run = run;
            version = softwareVersion ?? "";
            FilePath = Path.Combine(directory, run.RunId + ".csv");
            try
            {
                Directory.CreateDirectory(directory);
                if (!File.Exists(FilePath))
                    File.WriteAllText(FilePath, CsvWriter.Row(Columns) + "\n", new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Fail(e);
            }
        }

        public string FilePath { get; }
        public bool Failed { get; private set; }

        /// <summary>A run id that sorts by start time: P001-run-20261130T101500Z.</summary>
        public static string NewRunId(string participantCode, DateTime utc)
        {
            return $"{participantCode}-run-{utc.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture)}";
        }

        public void RunStarted() => Write("run_start", null, "", "", "", "", "", "");
        public void RunResumed() => Write("run_resume", null, "", "", "", "", "", "");
        public void RunEnded(string status) => Write("run_end", null, "", "", status, "", "", "");

        public void StageStarted(StageKind stage, string configId, bool restart) =>
            Write("stage_start", stage, configId, "", restart ? "restart" : "", "", "", "");

        /// <param name="status">"complete", "cancelled" or "interrupted". Scores are written only when complete.</param>
        public void StageEnded(StageKind stage, string configId, string status, StageResult result)
        {
            bool scored = status == "complete" && result != null;
            Write("stage_end", stage, configId, result != null ? result.SessionFile : "", status,
                scored ? Number(result.Correct) : "", scored ? Number(result.Total) : "", "");
        }

        public void Paused(StageKind stage, long durationMs) =>
            Write("pause", stage, "", "", "", "", "", Number(durationMs));

        void Write(string record, StageKind? stage, string configId, string sessionFile, string status,
            string correct, string questionCount, string duration)
        {
            if (Failed) return;
            var row = CsvWriter.Row(new[]
            {
                record, run.RunId, run.ParticipantCode, run.Condition.ToString(), run.Order.ToString(), version,
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                stage.HasValue ? Number((int)stage.Value + 1) : "", stage.HasValue ? stage.Value.ToString() : "",
                configId ?? "", sessionFile ?? "", status ?? "", correct, questionCount, duration,
            });
            try
            {
                File.AppendAllText(FilePath, row + "\n", new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Fail(e);
            }
        }

        void Fail(Exception e)
        {
            Failed = true;
            Debug.LogError($"RunLog: the run record is not being saved: {e.Message}");
        }

        static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The participant's most recent run in <paramref name="directory"/>, or null.</summary>
        public static RunSummary Latest(string directory, string participantCode)
        {
            if (string.IsNullOrEmpty(participantCode) || !Directory.Exists(directory)) return null;
            var path = Directory.GetFiles(directory, participantCode + "-run-*.csv")
                .OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).LastOrDefault();
            return path != null ? Read(path) : null;
        }

        /// <summary>Reads a run file; returns null if it is not one.</summary>
        public static RunSummary Read(string path)
        {
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            if (lines.Length < 2 || CsvReader.Split(lines[0]).Count != Columns.Length) return null;

            var summary = new RunSummary { FilePath = path };
            int Column(string name) => Array.IndexOf(Columns, name);
            foreach (var line in lines.Skip(1).Where(l => l.Length > 0))
            {
                var f = CsvReader.Split(line);
                if (f.Count != Columns.Length) return null;
                string record = f[Column("record")];
                if (record == "run_start")
                {
                    summary.RunId = f[Column("run_id")];
                    summary.ParticipantCode = f[Column("participant_code")];
                    if (!Enum.TryParse(f[Column("condition")], out summary.Condition) ||
                        !Enum.TryParse(f[Column("test_order")], out summary.Order))
                        return null;
                }
                else if (record == "run_end") summary.EndStatus = f[Column("status")];
                else if (record == "run_resume") summary.EndStatus = "";
                else if (record == "stage_start" || record == "stage_end")
                {
                    if (!Enum.TryParse(f[Column("stage")], out StageKind stage)) return null;
                    if (record == "stage_start")
                    {
                        summary.PreviousStarts++;
                        summary.OpenStage = stage;
                        continue;
                    }
                    summary.OpenStage = null;
                    if (f[Column("status")] != "complete") continue;
                    summary.PreviousStarts = 0;
                    int.TryParse(f[Column("correct")], NumberStyles.Integer, CultureInfo.InvariantCulture, out int correct);
                    int.TryParse(f[Column("question_count")], NumberStyles.Integer, CultureInfo.InvariantCulture, out int total);
                    summary.Completed.Add(new StageResult
                    {
                        Stage = stage,
                        ConfigId = f[Column("config_id")],
                        SessionFile = f[Column("session_file")],
                        Correct = correct,
                        Total = total,
                    });
                }
            }
            return summary.RunId.Length > 0 ? summary : null;
        }
    }
}
