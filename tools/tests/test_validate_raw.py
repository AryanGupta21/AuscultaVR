import pytest

import validate_dataset


def test_raw_validation_reports_problems(synthetic_dataset):
    problems, lines = validate_dataset.validate_raw(str(synthetic_dataset))
    text = "\n".join(problems)
    assert "unknown chest location" in text
    assert "missing annotation" in text
    assert "counts differ from the published dataset" in text
    assert any(line.startswith("recordings: 6") for line in lines)


def test_raw_cli_exits_nonzero_on_problems(synthetic_dataset):
    with pytest.raises(SystemExit) as e:
        validate_dataset.main(["--raw", str(synthetic_dataset)])
    assert e.value.code == 1


def test_raw_cli_missing_folder(tmp_path):
    with pytest.raises(SystemExit) as e:
        validate_dataset.main(["--raw", str(tmp_path / "nope")])
    assert "not found" in str(e.value)


def test_manifest_cli_missing_file(tmp_path):
    with pytest.raises(SystemExit) as e:
        validate_dataset.main(["--manifest", str(tmp_path / "clips_manifest.json")])
    assert "run build_manifest.py first" in str(e.value)
