"""Check session CSV files written by the Unity app.

Reports missing or malformed values, incomplete sessions, inconsistent headers, duplicate
questions, answers whose correctness does not match the labels, and any clip whose subject
is outside the session's study group. With --runs it also checks the study run files: stage
order, the session each stage used, and that each finished stage's score matches its session
file. Exits non-zero if any file has a problem.

Usage (from the repo root):
  tools/.venv/bin/python tools/validate_sessions.py --sessions <folder> --split data/processed/study_split.json
  tools/.venv/bin/python tools/validate_sessions.py --sessions <folder> --runs <runs folder>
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

RUN_COLUMNS = [
    "record", "run_id", "participant_code", "condition", "test_order", "software_version", "time_utc",
    "stage_number", "stage", "config_id", "session_file", "status", "correct", "question_count", "duration_ms",
]
RUN_FIELDS = ["run_id", "participant_code", "condition", "test_order"]
RUN_RECORDS = {"run_start", "run_resume", "run_end", "stage_start", "stage_end", "pause"}
STAGES = ["PreTest", "Training", "PostTest"]
ORDERS = {"AThenB": ("test_a", "test_b"), "BThenA": ("test_b", "test_a")}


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


def read_rows(path, columns, kind):
    """Return (rows, problem); rows is None when the file cannot be used."""
    name = os.path.basename(path)
    try:
        with open(path, newline="", encoding="utf-8") as f:
            reader = csv.DictReader(f)
            if reader.fieldnames != columns:
                return None, f"{name}: columns do not match the {kind} format"
            rows = list(reader)
    except (OSError, UnicodeDecodeError, csv.Error) as e:
        return None, f"{name}: unreadable: {e}"
    for row in rows:
        if None in row or None in row.values():
            return None, f"{name}: a row has the wrong number of columns"
    return rows, None


def check_file(path, split=None):
    rows, problem = read_rows(path, COLUMNS, "session")
    return [problem] if problem else check_rows(rows, os.path.basename(path), split)


def expected_session(stage, condition, order):
    """(session_type, condition, pool) a stage must use."""
    first, second = ORDERS[order]
    if stage == "PreTest":
        return "PreTest", "AudioOnly", first
    if stage == "PostTest":
        return "PostTest", "AudioOnly", second
    return "Training", condition, "training"


def check_run(rows, name, sessions):
    """Return the problems in one run file. `sessions` maps a session file name to its rows."""
    if not rows:
        return [f"{name}: no rows"]
    problems = []
    first = rows[0]
    if first["record"] != "run_start":
        problems.append(f"{name}: does not begin with run_start")
    for row in rows:
        for field in RUN_FIELDS:
            if row[field] != first[field]:
                problems.append(f"{name}: {field} changes within the run")
                break
    if not CODE.match(first["participant_code"]):
        problems.append(f"{name}: invalid participant code '{first['participant_code']}'")
    if first["condition"] not in CONDITIONS:
        return problems + [f"{name}: invalid condition '{first['condition']}'"]
    if first["test_order"] not in ORDERS:
        return problems + [f"{name}: invalid test order '{first['test_order']}'"]

    done, open_stage, resumed, finished = 0, None, False, None
    for number, row in enumerate(rows, start=2):
        where = f"{name} line {number}"
        record = row["record"]
        if record not in RUN_RECORDS:
            problems.append(f"{where}: unknown record '{record}'")
        elif record == "run_resume":
            resumed, finished = True, None
        elif record == "run_end":
            if row["status"] not in ("complete", "ended"):
                problems.append(f"{where}: invalid run status '{row['status']}'")
            elif row["status"] == "complete" and done != len(STAGES):
                problems.append(f"{where}: run complete after {done} of {len(STAGES)} stages")
            finished = row["status"]
        elif record == "pause":
            if number_or_none(row["duration_ms"]) is None:
                problems.append(f"{where}: invalid pause duration '{row['duration_ms']}'")
        elif record == "stage_start":
            if done >= len(STAGES) or row["stage"] != STAGES[done] or row["stage_number"] != str(done + 1):
                problems.append(f"{where}: stage '{row['stage']}' out of order")
            if open_stage is not None:
                problems.append(f"{where}: a stage starts while '{open_stage}' is still open")
            open_stage = row["stage"]
        elif record == "stage_end":
            status = row["status"]
            if status == "interrupted":
                if not resumed:
                    problems.append(f"{where}: interrupted stage outside a resume")
            elif open_stage != row["stage"]:
                problems.append(f"{where}: stage '{row['stage']}' ends without starting")
            open_stage = None
            if status not in ("complete", "cancelled", "interrupted"):
                problems.append(f"{where}: invalid stage status '{status}'")
            elif status == "complete":
                check_stage_session(row, first, where, sessions, problems)
                done += 1
    if finished is None:
        problems.append(f"{name}: no run_end record (run was interrupted)")
    return problems


def number_or_none(text):
    return number(text) if text else None


def check_stage_session(row, run, where, sessions, problems):
    session = sessions.get(row["session_file"])
    if session is None:
        problems.append(f"{where}: session file '{row['session_file']}' not found")
        return
    head, answers = session[0], [r for r in session if r["record"] == "answer"]
    ends = [r for r in session if r["record"] == "end"]
    session_type, condition, pool = expected_session(row["stage"], run["condition"], run["test_order"])
    if (head["session_type"], head["condition"], head["pool_id"]) != (session_type, condition, pool):
        problems.append(f"{where}: {row['stage']} used a {head['condition']} {head['session_type']} session "
                        f"from '{head['pool_id']}', expected {condition} {session_type} from '{pool}'")
    if head["participant_code"] != run["participant_code"] or head["config_id"] != row["config_id"]:
        problems.append(f"{where}: session file belongs to another participant or session")
    if not ends or ends[-1]["status"] != "complete":
        problems.append(f"{where}: stage complete but its session file is not")
    correct = sum(1 for r in answers if r["correct"] == "true")
    if row["correct"] != str(correct) or row["question_count"] != str(len(answers)):
        problems.append(f"{where}: score {row['correct']} of {row['question_count']} does not match "
                        f"the session file ({correct} of {len(answers)})")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n", maxsplit=1)[0])
    parser.add_argument("--sessions", required=True, help="folder of session CSV files")
    parser.add_argument("--split", help="study_split.json, to check clips against their group")
    parser.add_argument("--runs", help="folder of study run CSV files, checked against the sessions")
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
    summary = f"{len(paths)} session files"

    if args.runs:
        if not os.path.isdir(args.runs):
            print(f"Run folder not found: {args.runs}", file=sys.stderr)
            return 1
        sessions = {}
        for path in paths:
            rows, _ = read_rows(path, COLUMNS, "session")
            if rows:
                sessions[os.path.basename(path)] = rows
        run_paths = sorted(glob.glob(os.path.join(args.runs, "*.csv")))
        for path in run_paths:
            rows, problem = read_rows(path, RUN_COLUMNS, "run")
            problems.extend([problem] if problem else check_run(rows, os.path.basename(path), sessions))
        summary += f", {len(run_paths)} run files"

    for problem in problems:
        print(problem, file=sys.stderr)
    print(f"{summary}, {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
