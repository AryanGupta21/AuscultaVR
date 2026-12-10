import csv
import json

import pytest

import build_split
import validate_sessions
from icbhi import LABELS

POSITIONS = ["trachea", "anterior-left"]


def synthetic_manifest(subjects=24):
    """Subjects 900+ with one clip per label, cycling through positions. No real data."""
    clips = []
    for s in range(subjects):
        for i, label in enumerate(LABELS):
            clips.append({"id": f"c{s}-{i}", "label": label, "subject_id": str(900 + s),
                          "position": POSITIONS[(s + i) % len(POSITIONS)]})
    return {"clips": clips}


def group_of(split, subject):
    return [g for g, d in split["groups"].items() if subject in d["subjects"]]


def test_each_subject_is_in_exactly_one_group():
    manifest = synthetic_manifest()
    split = build_split.build_split(manifest, trials=200)
    for clip in manifest["clips"]:
        assert len(group_of(split, clip["subject_id"])) == 1
    assert build_split.check_split(manifest, split) == []


def test_split_is_reproducible_and_seed_matters():
    manifest = synthetic_manifest()
    first = build_split.build_split(manifest, seed=1, trials=50)
    assert first == build_split.build_split(manifest, seed=1, trials=50)
    assert first != build_split.build_split(manifest, seed=2, trials=50)


def test_check_reports_a_subject_in_two_groups():
    manifest = synthetic_manifest()
    split = build_split.build_split(manifest, trials=200)
    subject = split["groups"]["training"]["subjects"][0]
    split["groups"]["test_a"]["subjects"].append(subject)
    assert any("in both" in p for p in build_split.check_split(manifest, split))


def test_check_reports_a_missing_subject_and_a_thin_label():
    manifest = synthetic_manifest()
    split = build_split.build_split(manifest, trials=200)
    split["groups"]["training"]["subjects"].pop()
    split["groups"]["test_b"]["label_counts"]["both"] = 2
    problems = build_split.check_split(manifest, split)
    assert any("in no group" in p for p in problems)
    assert any("only 2 'both'" in p for p in problems)


def test_check_rejects_training_without_a_label():
    manifest = synthetic_manifest()
    split = build_split.build_split(manifest, trials=200)
    split["groups"]["training"]["label_counts"]["normal"] = 0
    assert any("training has only 0 'normal'" in p for p in build_split.check_split(manifest, split))


def test_search_prefers_a_training_group_with_every_label():
    split = build_split.build_split(synthetic_manifest(), trials=500)
    assert min(split["groups"]["training"]["label_counts"].values()) >= 3


def test_main_refuses_a_pool_too_small_for_the_test(tmp_path):
    (tmp_path / "clips_manifest.json").write_text(json.dumps(synthetic_manifest(subjects=3)))
    assert build_split.main(["--processed", str(tmp_path), "--trials", "50"]) == 1
    assert not (tmp_path / "study_split.json").exists()


def test_main_writes_the_split(tmp_path):
    (tmp_path / "clips_manifest.json").write_text(json.dumps(synthetic_manifest()))
    assert build_split.main(["--processed", str(tmp_path), "--trials", "500"]) == 0
    assert set(json.loads((tmp_path / "study_split.json").read_text())["groups"]) == set(build_split.GROUPS)


def test_main_explains_a_missing_manifest(tmp_path, capsys):
    assert build_split.main(["--processed", str(tmp_path)]) == 1
    assert "build_manifest.py" in capsys.readouterr().err


SPLIT = {"groups": {"test_a": {"subjects": ["901", "902"]}}}


def row(**changes):
    base = dict.fromkeys(validate_sessions.COLUMNS, "")
    base.update(record="answer", participant_code="P001", session_id="s1", condition="AudioOnly",
                session_type="PreTest", config_id="pre-a", pool_id="test_a", seed="5",
                software_version="0.1.0", started_utc="2026-11-01T10:00:00Z", question_count="2",
                attempt="1", plays_used="1", first_play_ms="500", latency_ms="4000", elapsed_ms="4500")
    base.update(changes)
    return base


def good_rows():
    return [
        row(question_number="1", clip_id="a", subject_id="901", true_label="normal", chosen_label="normal", correct="true"),
        row(question_number="2", clip_id="b", subject_id="902", true_label="wheeze", chosen_label="both", correct="false"),
        row(record="end", status="complete", plays_used="", first_play_ms="", latency_ms=""),
    ]


def problems_after(change):
    rows = good_rows()
    change(rows)
    return validate_sessions.check_rows(rows, "f", SPLIT)


def test_good_session_has_no_problems():
    assert validate_sessions.check_rows(good_rows(), "f", SPLIT) == []


@pytest.mark.parametrize("change,expected", [
    (lambda r: r[0].update(true_label="rhonchi"), "invalid true_label"),
    (lambda r: r[1].update(correct="true"), "does not match the labels"),
    (lambda r: r[1].update(correct="yes"), "invalid correct"),
    (lambda r: r[1].update(question_number="1"), "duplicate question"),
    (lambda r: r[1].update(clip_id="a"), "a clip appears twice"),
    (lambda r: r[0].update(latency_ms="abc"), "invalid latency_ms"),
    (lambda r: r[0].update(first_play_ms=""), "without a first play time"),
    (lambda r: r[1].update(subject_id="999"), "not in test_a"),
    (lambda r: r[1].update(session_id="other"), "changes within the session"),
    (lambda r: r[1].update(position_id="trachea"), "names a position"),
    (lambda r: [x.update(participant_code="Asha") for x in r], "invalid participant code"),
    (lambda r: r.pop(), "incomplete"),
    (lambda r: r.pop(1), "1 of 2 answers"),
])
def test_bad_values_are_reported(change, expected):
    assert any(expected in p for p in problems_after(change))


def test_cancelled_session_may_be_short():
    rows = good_rows()
    rows.pop(1)
    rows[-1]["status"] = "cancelled"
    assert validate_sessions.check_rows(rows, "f", SPLIT) == []


def test_answer_without_listening_is_valid():
    rows = good_rows()
    rows[0].update(plays_used="0", first_play_ms="")
    assert validate_sessions.check_rows(rows, "f", SPLIT) == []


def write(path, rows, columns=None):
    columns = columns or validate_sessions.COLUMNS
    with open(path, "w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=columns, extrasaction="ignore")
        writer.writeheader()
        writer.writerows(rows)


def test_main_passes_good_files_and_fails_bad_ones(tmp_path):
    split = tmp_path / "split.json"
    split.write_text(json.dumps(SPLIT))
    folder = tmp_path / "sessions"
    folder.mkdir()
    write(folder / "a.csv", good_rows())
    args = ["--sessions", str(folder), "--split", str(split)]
    assert validate_sessions.main(args) == 0

    write(folder / "b.csv", good_rows(), columns=validate_sessions.COLUMNS[:-1])
    assert validate_sessions.main(args) == 1


def test_main_reports_a_missing_folder(tmp_path, capsys):
    assert validate_sessions.main(["--sessions", str(tmp_path / "nope")]) == 1
    assert "not found" in capsys.readouterr().err




# ---------- Study run files (Phase 6) ----------

def session(file_type, condition, pool, config, correct_flags, status="complete"):
    rows = []
    for i, ok in enumerate(correct_flags, start=1):
        rows.append(row(session_type=file_type, condition=condition, pool_id=pool, config_id=config,
                        question_count=str(len(correct_flags)), question_number=str(i), clip_id=f"{config}{i}",
                        subject_id="901", true_label="normal", chosen_label="normal" if ok else "wheeze",
                        correct="true" if ok else "false",
                        position_id="trachea" if condition == "Positioned3D" else ""))
    rows.append(row(record="end", status=status, session_type=file_type, condition=condition, pool_id=pool,
                    config_id=config, question_count=str(len(correct_flags)),
                    plays_used="", first_play_ms="", latency_ms=""))
    return rows


def run_row(**changes):
    base = dict.fromkeys(validate_sessions.RUN_COLUMNS, "")
    base.update(run_id="P001-run-1", participant_code="P001", condition="Positioned3D", test_order="AThenB",
                software_version="0.1.0", time_utc="2026-11-30T10:00:00Z")
    base.update(changes)
    return base


def stage(number, name, config, file, correct, count):
    return [
        run_row(record="stage_start", stage_number=str(number), stage=name, config_id=config),
        run_row(record="stage_end", stage_number=str(number), stage=name, config_id=config, session_file=file,
                status="complete", correct=str(correct), question_count=str(count)),
    ]


def good_run():
    sessions = {
        "pre.csv": session("PreTest", "AudioOnly", "test_a", "pretest-a-v1", [True, False]),
        "train.csv": session("Training", "Positioned3D", "training", "training-positioned3d-v1", [True, True, False]),
        "post.csv": session("PostTest", "AudioOnly", "test_b", "posttest-b-v1", [True, True]),
    }
    rows = ([run_row(record="run_start")]
            + stage(1, "PreTest", "pretest-a-v1", "pre.csv", 1, 2)
            + [run_row(record="pause", stage_number="2", stage="Training", duration_ms="1200")]
            + stage(2, "Training", "training-positioned3d-v1", "train.csv", 2, 3)
            + stage(3, "PostTest", "posttest-b-v1", "post.csv", 2, 2)
            + [run_row(record="run_end", status="complete")])
    return rows, sessions


def run_problems(change=None):
    rows, sessions = good_run()
    if change:
        change(rows, sessions)
    return validate_sessions.check_run(rows, "r", sessions)


def test_good_run_has_no_problems():
    assert run_problems() == []


def test_resumed_run_with_an_interrupted_stage_is_valid():
    def change(rows, sessions):
        rows[1:1] = [run_row(record="stage_start", stage_number="1", stage="PreTest", config_id="pretest-a-v1"),
                     run_row(record="run_resume"),
                     run_row(record="stage_end", stage_number="1", stage="PreTest", status="interrupted")]
    assert run_problems(change) == []


@pytest.mark.parametrize("change,expected", [
    (lambda r, s: r.pop(), "no run_end"),
    (lambda r, s: r[1].update(stage="Training", stage_number="2"), "out of order"),
    (lambda r, s: r[2].update(correct="2"), "does not match the session file"),
    (lambda r, s: r[2].update(session_file="missing.csv"), "not found"),
    (lambda r, s: s["post.csv"][-1].update(status="cancelled"), "session file is not"),
    (lambda r, s: [x.update(pool_id="test_a") for x in s["post.csv"]], "expected AudioOnly PostTest from 'test_b'"),
    (lambda r, s: [x.update(condition="AudioOnly", position_id="") for x in s["train.csv"]], "expected Positioned3D Training"),
    (lambda r, s: r[3].update(condition="AudioOnly"), "changes within the run"),
    (lambda r, s: [x.update(test_order="AB") for x in r], "invalid test order"),
    (lambda r, s: r[3].update(duration_ms="soon"), "invalid pause duration"),
    (lambda r, s: r.insert(1, run_row(record="stage_end", stage="PreTest", status="interrupted")), "outside a resume"),
    (lambda r, s: r.insert(len(r) - 1, run_row(record="stage_start", stage_number="4", stage="PostTest")), "out of order"),
])
def test_bad_runs_are_reported(change, expected):
    problems = run_problems(change)
    assert any(expected in p for p in problems), problems


def test_main_checks_run_files(tmp_path):
    rows, sessions = good_run()
    session_folder, run_folder = tmp_path / "sessions", tmp_path / "runs"
    session_folder.mkdir()
    run_folder.mkdir()
    for name, session_rows in sessions.items():
        write(session_folder / name, session_rows)
    write(run_folder / "P001-run-1.csv", rows, columns=validate_sessions.RUN_COLUMNS)
    args = ["--sessions", str(session_folder), "--runs", str(run_folder)]
    assert validate_sessions.main(args) == 0
    rows[2]["correct"] = "0"
    write(run_folder / "P001-run-1.csv", rows, columns=validate_sessions.RUN_COLUMNS)
    assert validate_sessions.main(args) == 1
