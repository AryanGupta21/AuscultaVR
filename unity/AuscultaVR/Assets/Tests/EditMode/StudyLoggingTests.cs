using System;
using System.IO;
using AuscultaVR.Study;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    public class StudyLoggingTests
    {
        string directory;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "AuscultaVRLogTest", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        static SessionInfo Info() => new SessionInfo
        {
            ParticipantCode = "P001",
            Condition = "AudioOnly",
            SessionType = "PreTest",
            ConfigId = "pretest-a-v1",
            PoolId = "test_a",
            Seed = 42,
            SoftwareVersion = "0.1.0",
            QuestionCount = 1,
            StartedUtc = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
        };

        static AnswerRecord Answer() => new AnswerRecord
        {
            QuestionNumber = 1,
            ClipId = "icbhi-1",
            SubjectId = "901",
            TrueLabel = "wheeze",
            ChosenLabel = "both",
            PlaysUsed = 2,
            FirstPlayMs = 500,
            LatencyMs = 4000,
            ElapsedMs = 4500,
        };

        static string[] Cells(string line) => line.Split(',');

        static string Cell(string[] lines, int row, string column)
        {
            return Cells(lines[row])[Array.IndexOf(SessionLogger.Columns, column)];
        }

        [TestCase("P001", true)]
        [TestCase("P999", true)]
        [TestCase("P01", false)]
        [TestCase("P0001", false)]
        [TestCase("p001", false)]
        [TestCase("Asha", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void CodeFormat(string code, bool valid)
        {
            Assert.AreEqual(valid, ParticipantCode.IsValid(code));
        }

        [TestCase("plain", "plain")]
        [TestCase("a,b", "\"a,b\"")]
        [TestCase("say \"hi\"", "\"say \"\"hi\"\"\"")]
        [TestCase("two\nlines", "\"two\nlines\"")]
        [TestCase("", "")]
        [TestCase(null, "")]
        public void CsvEscaping(string value, string expected)
        {
            Assert.AreEqual(expected, CsvWriter.Escape(value));
        }

        [Test]
        public void WritesHeaderAnswerAndEnd()
        {
            var logger = new SessionLogger(directory, Info());
            logger.LogAnswer(Answer());
            logger.Finish("complete", 5000);

            var lines = File.ReadAllLines(logger.FilePath);
            Assert.AreEqual(3, lines.Length);
            Assert.AreEqual(string.Join(",", SessionLogger.Columns), lines[0]);
            Assert.AreEqual(SessionLogger.Columns.Length, Cells(lines[1]).Length);
            Assert.AreEqual(SessionLogger.Columns.Length, Cells(lines[2]).Length);
            Assert.AreEqual("answer", Cell(lines, 1, "record"));
            Assert.AreEqual("P001", Cell(lines, 1, "participant_code"));
            Assert.AreEqual("false", Cell(lines, 1, "correct"));
            Assert.AreEqual("4000", Cell(lines, 1, "latency_ms"));
            Assert.AreEqual("42", Cell(lines, 1, "seed"));
            Assert.AreEqual("2026-11-01T10:00:00Z", Cell(lines, 1, "started_utc"));
            Assert.AreEqual("end", Cell(lines, 2, "record"));
            Assert.AreEqual("complete", Cell(lines, 2, "status"));
        }

        [Test]
        public void NeverPlayedLeavesFirstPlayBlank()
        {
            var answer = Answer();
            answer.PlaysUsed = 0;
            answer.FirstPlayMs = -1;
            var logger = new SessionLogger(directory, Info());
            logger.LogAnswer(answer);
            logger.Finish("complete", 1);
            Assert.AreEqual("", Cell(File.ReadAllLines(logger.FilePath), 1, "first_play_ms"));
        }

        [Test]
        public void ASecondSessionNeverOverwritesTheFirst()
        {
            var first = new SessionLogger(directory, Info());
            first.LogAnswer(Answer());
            first.Finish("complete", 1);
            string before = File.ReadAllText(first.FilePath);

            var second = new SessionLogger(directory, Info());
            second.Finish("cancelled", 1);

            Assert.AreNotEqual(first.FilePath, second.FilePath);
            Assert.AreNotEqual(first.SessionId, second.SessionId);
            Assert.AreEqual(before, File.ReadAllText(first.FilePath));
            Assert.AreEqual(2, Directory.GetFiles(directory).Length);
        }

        [Test]
        public void RowsReachTheDiskBeforeTheSessionEnds()
        {
            var logger = new SessionLogger(directory, Info());
            logger.LogAnswer(Answer());

            using (var stream = new FileStream(logger.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
                StringAssert.Contains("icbhi-1", reader.ReadToEnd());
            logger.Dispose();
        }

        [Test]
        public void FinishIsOnlyWrittenOnce()
        {
            var logger = new SessionLogger(directory, Info());
            logger.Finish("complete", 1);
            logger.Finish("cancelled", 2);
            logger.LogAnswer(Answer());
            Assert.AreEqual(2, File.ReadAllLines(logger.FilePath).Length);
        }

        [Test]
        public void UnwritableFolderIsReportedNotThrown()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(directory));
            File.WriteAllText(directory, "a file where the folder should be");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("not being saved"));
            var logger = new SessionLogger(directory, Info());
            Assert.IsTrue(logger.Failed);
            Assert.DoesNotThrow(() => logger.LogAnswer(Answer()));
            File.Delete(directory);
        }
    }
}
