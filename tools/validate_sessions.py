"""Check session CSV files written by the Unity app.

Reports missing or malformed values, incomplete sessions, inconsistent headers, duplicate
questions, answers whose correctness does not match the labels, and any clip whose subject
is outside the session's study group. Exits non-zero if any file has a problem.

Usage (from the repo root):
  tools/.venv/bin/python tools/validate_sessions.py --sessions <folder> --split data/processed/study_split.json
"""

import argparse
import csv
import glob
import json
import os
import re
import sys

from icbhi import LABELS

COLUMNS = [
    "record", "participant_code", "session_id", "condition", "session_type", "config_id", "pool_id",
    "seed", "software_version", "started_utc", "question_number", "question_count", "attempt",
    "clip_id", "subject_id", "position_id", "true_label", "chosen_label", "correct", "plays_used",
    "first_play_ms", "latency_ms", "elapsed_ms", "status",
]
SESSION_FIELDS = ["participant_code", "session_id", "condition", "session_type", "config_id",
                  "seed", "software_version", "started_utc", "question_count"]
CONDITIONS = {"Positioned3D", "AudioOnly"}
SESSION_TYPES = {"Training", "PreTest", "PostTest"}
STATUSES = {"complete", "cancelled"}
CODE = re.compile(r"^P\d{3}$")


def number(text):
    try:
        value = float(text)
    except ValueError:
        return None
    return value if value >= 0 else None


def check_answer(row, where, problems):
    for field in ("clip_id", "subject_id"):
        if not row[field]:
            problems.append(f"{where}: {field} is empty")
    for field in ("true_label", "chosen_label"):
        if row[field] not in LABELS:
            problems.append(f"{where}: invalid {field} '{row[field]}'")
    if row["correct"] not in ("true", "false"):
        problems.append(f"{where}: invalid correct '{row['correct']}'")
    elif (row["correct"] == "true") != (row["true_label"] == row["chosen_label"]):
        problems.append(f"{where}: correct does not match the labels")
    if row["condition"] == "AudioOnly" and row["position_id"]:
        problems.append(f"{where}: audio-only session names a position")
    if row["condition"] == "Positioned3D" and not row["position_id"]:
        problems.append(f"{where}: position_id is empty")
    for field in ("latency_ms", "elapsed_ms", "plays_used"):
        if number(row[field]) is None:
            problems.append(f"{where}: invalid {field} '{row[field]}'")
    if row["first_play_ms"] and number(row["first_play_ms"]) is None:
        problems.append(f"{where}: invalid first_play_ms '{row['first_play_ms']}'")
    if row["plays_used"] != "0" and not row["first_play_ms"]:
        problems.append(f"{where}: plays recorded without a first play time")


def check_rows(rows, name, split=None):
    """Return the problems in one session's rows."""
    problems = []
    if not rows:
        return [f"{name}: no rows"]

    first = rows[0]
    for row in rows:
        for field in SESSION_FIELDS + ["pool_id"]:
            if row[field] != first[field]:
                problems.append(f"{name}: {field} changes within the session")
    if not CODE.match(first["participant_code"]):
        problems.append(f"{name}: invalid participant code '{first['participant_code']}'")
    if first["condition"] not in CONDITIONS:
        problems.append(f"{name}: invalid condition '{first['condition']}'")
    if first["session_type"] not in SESSION_TYPES:
        problems.append(f"{name}: invalid session type '{first['session_type']}'")

    answers = [r for r in rows if r["record"] == "answer"]
    ends = [r for r in rows if r["record"] == "end"]
    other = [r for r in rows if r["record"] not in ("answer", "end")]
    if other:
        problems.append(f"{name}: unknown record '{other[0]['record']}'")

    numbers = [r["question_number"] for r in answers]
    if len(numbers) != len(set(numbers)):
        problems.append(f"{name}: duplicate question number")
    clips = [r["clip_id"] for r in answers]
    if len(clips) != len(set(clips)):
        problems.append(f"{name}: a clip appears twice")
    for index, row in enumerate(answers, start=1):
        check_answer(row, f"{name} question {row['question_number'] or index}", problems)

    if len(ends) != 1 or rows[-1]["record"] != "end":
        problems.append(f"{name}: incomplete, no end record (session was interrupted)")
    elif ends[0]["status"] not in STATUSES:
        problems.append(f"{name}: invalid status '{ends[0]['status']}'")
    elif ends[0]["status"] == "complete" and first["question_count"] != str(len(answers)):
        problems.append(f"{name}: complete but has {len(answers)} of {first['question_count']} answers")

    if split is not None and first["pool_id"]:
        group = split["groups"].get(first["pool_id"])
        if group is None:
            problems.append(f"{name}: unknown pool '{first['pool_id']}'")
        else:
            for row in answers:
                if row["subject_id"] not in group["subjects"]:
                    problems.append(f"{name}: subject {row['subject_id']} is not in {first['pool_id']}")
    return problems


def check_file(path, split=None):
    name = os.path.basename(path)
    try:
        with open(path, newline="", encoding="utf-8") as f:
            reader = csv.DictReader(f)
            if reader.fieldnames != COLUMNS:
                return [f"{name}: columns do not match the session format"]
            rows = list(reader)
    except (OSError, UnicodeDecodeError, csv.Error) as e:
        return [f"{name}: unreadable: {e}"]
    for row in rows:
        if None in row or None in row.values():
            return [f"{name}: a row has the wrong number of columns"]
    return check_rows(rows, name, split)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n", maxsplit=1)[0])
    parser.add_argument("--sessions", required=True, help="folder of session CSV files")
    parser.add_argument("--split", help="study_split.json, to check clips against their group")
    args = parser.parse_args(argv)

    if not os.path.isdir(args.sessions):
        print(f"Session folder not found: {args.sessions}", file=sys.stderr)
        return 1
    paths = sorted(glob.glob(os.path.join(args.sessions, "*.csv")))
    if not paths:
        print(f"No session files in {args.sessions}", file=sys.stderr)
        return 1
    split = None
    if args.split:
        with open(args.split, encoding="utf-8") as f:
            split = json.load(f)

    problems = []
    for path in paths:
        problems.extend(check_file(path, split))
    for problem in problems:
        print(problem, file=sys.stderr)
    print(f"{len(paths)} session files, {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
