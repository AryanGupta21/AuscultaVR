# Study protocol

> **PROPOSED — not finalised.** No participant data may be collected before RVCE ethics approval,
> an approved consent procedure, and an agreed data-handling plan.

## Research question

Does training with anatomically positioned, spatially presented lung sounds improve novices'
lung-sound identification accuracy compared with listening to the same sounds as ordinary audio?

The platform is currently a desktop 3D simulation (no VR headset). Until a headset study is run,
results speak to "3D positioned" vs. "audio-only" presentation, not to immersive VR.

## Conditions (proposed)

| | Positioned condition | Audio-only baseline |
|---|---|---|
| Clips | same training pool | same training pool |
| Labels | normal / crackle / wheeze / both | same |
| Presentation | sound at the chest zone on a 3D patient, stethoscope, stereo panning and distance | plain 2D audio with a Play button, no body, no position named |
| Quiz and feedback rules | identical | identical |

## Procedure (proposed)

1. Consent and pseudonymous participant code.
2. Pre-test — audio-only for both groups, feedback off, so the test format does not favour either
   condition.
3. Training in the assigned condition: quiz rounds with feedback on (16 questions). Free listening
   shows no labels, so it is an optional warm-up and outside the study data.
4. Post-test — audio-only, feedback off, with the other test set.
5. Short usability questionnaire.

Half the participants take set A first and half set B, which balances any difference in difficulty
between the sets. How participants are assigned to groups is not decided yet.

### How the app runs it (Phase 6)

The researcher opens **Start study run**, types the code, picks the condition and the test order,
and plays the level-check tone to set the headphone volume, which then stays fixed. The app runs
steps 2 to 4 in order: each part opens with an introduction for the participant, and a part cannot
be skipped or retaken. Free listening and practice are on the home screen and are not part of a
run; if they are used as a warm-up, that must be the same for both groups. The results screen shows
both test scores and the training score, then asks the participant to tell the researcher. The
questionnaire (step 5) is on paper.

- **Esc** pauses (sound off, stethoscope and camera locked). Pauses are logged in the run file;
  the time of a pause is included in that question's `latency_ms`.
- **End run**, closing the app or a crash stop the run. Typing the same code on the setup screen
  offers **Resume at <part>**, with the run's own condition and order. The stopped part starts
  again with a new session file and new questions drawn from the same pool, so the participant may
  hear some clips twice. The run file records the restart; decide before analysis how to treat it.
- A blank code is a **demo run**: the same flow, nothing saved.

## Clip groups

`tools/build_split.py` assigns whole subjects to one group, so no test clip comes from a training
patient. Current result (seed 2026, 22 subjects, 55 clips):

| Group | Used by | Subjects | Clips | Normal / crackle / wheeze / both |
|---|---|---|---|---|
| `training` | training, both conditions | 7 | 17 | 4 / 4 / 5 / 4 |
| `test_a` | pre-test or post-test | 8 | 17 | 4 / 4 / 4 / 5 |
| `test_b` | pre-test or post-test | 7 | 21 | 6 / 6 / 5 / 4 |

All groups cover all 7 positions. The margin is thin: excluding a clip after the listening check
may leave a group short, which the session's warning and `StudyContentTests` will show. Re-run the
split and import if so, but only before any data is collected. A test round may use two clips from
one subject, because 12 questions come from 7 or 8 subjects.

## Session files

One CSV per session, in `Application.persistentDataPath/sessions/`. On this Mac:
`~/Library/Application Support/DefaultCompany/AuscultaVR/sessions/`. Files are never overwritten.
Check them with `tools/validate_sessions.py`.

| Column | Meaning |
|---|---|
| `record` | `answer`, or `end` for the last row. A file with no `end` row was interrupted |
| `participant_code` | `P` + 3 digits; a blank code is practice and saves nothing |
| `session_id`, `config_id`, `pool_id`, `seed`, `software_version`, `started_utc` | identify the session; the seed reproduces its clip order |
| `condition`, `session_type` | how this session was presented. The participant's group is not recorded here: it comes from their training session |
| `question_number`, `question_count`, `attempt` | position in the round; `attempt` is always 1 |
| `clip_id`, `subject_id`, `position_id` | the clip; position is blank in audio-only sessions |
| `true_label`, `chosen_label`, `correct` | the answer |
| `plays_used`, `first_play_ms` | listening. Plays count when they start, so 0 plays and a blank time mean an answer given without listening |
| `latency_ms` | question appearing to Submit, from a monotonic clock |
| `elapsed_ms` | session start to this row |
| `status` | `complete` or `cancelled`, on the `end` row |

## Run files (Phase 6)

One CSV per study run, in `Application.persistentDataPath/runs/` (on this Mac
`~/Library/Application Support/DefaultCompany/AuscultaVR/runs/`), named `<code>-run-<UTC start>.csv`.
Rows are appended as things happen, and a resumed run continues in the same file. Check with
`tools/validate_sessions.py --sessions <sessions folder> --runs <runs folder>`.

| `record` | Meaning |
|---|---|
| `run_start` | the run began; `condition` (training condition) and `test_order` (`AThenB` or `BThenA`) |
| `stage_start` | a part began; `status` is `restart` if it was started before |
| `stage_end` | a part ended: `complete` (with `session_file`, `correct`, `question_count`), `cancelled` (End run or app closed) or `interrupted` (written on resume when the app stopped without an end row) |
| `pause` | a pause during a part; `duration_ms` |
| `run_end` | `complete` after all three parts, or `ended` early |
| `run_resume` | the run was continued from the setup screen |

Every row repeats `run_id`, `participant_code`, `condition`, `test_order`, `software_version` and
`time_utc`; `stage_number` and `stage` name the part. The validator checks stage order, that each
part used the right kind of session and clip group, and that each completed part's score matches
its session file.

## Known differences between conditions

- **Loudness:** at the start view the 3D source is 1.6 m from the listener, about 4 dB quieter than
  the 2D clip, and it changes with zoom. Not measured on real headphones.
- **Time to listen:** the 3D condition needs the stethoscope placed and has a 0.2 s settle, so
  training latency is not comparable between conditions. Test latency is, as both are audio-only.
- **Answering without listening** is allowed, so check `plays_used` before analysis.
- **Pauses** count towards `latency_ms`; the run file's `pause` rows give each pause's length.

## Outcome measures

Accuracy (overall and per class), change from pre- to post-test, response latency, usability score.

## Participant coding

Pseudonymous codes only; no names or contact details in session files. Session logs stay out of git.

## Confounders and controls

- **Recording device timbre:** all clips from one microphone (AKG C417L).
- **Subject leakage:** pre/post-test clips must come from different patients than training clips.
  The official ICBHI split is not subject-disjoint (subjects 156 and 218 are in both), so the study
  split must be built per subject.
- **Repeated exposure and order effects:** counterbalance clip order; limit repeats.
- **Class balance:** "both" is scarce at some positions (trachea has one usable patient).

## Planned analysis

To be agreed: e.g. compare accuracy gain between groups (non-parametric test given small samples),
report per-class results and effect sizes. No causal claims from a pilot.

## Decisions so far

- The "both" class stays, keeping the four-class task.

## Open decisions

- Sample size, recruitment and how participants are assigned to groups.
- Whether a headset study follows.
