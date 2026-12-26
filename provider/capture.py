"""Manual, read-only save import and branch-scoped reconciliation."""
import argparse
from contextlib import closing
from collections import Counter, defaultdict
from datetime import date, datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import shutil
import sqlite3
import tempfile
import time

from fm_adapter import extract
import capture_integrity
from team_report_review import review_team_reports


def encode(value):
    return json.dumps(value, sort_keys=True, ensure_ascii=False, default=str, allow_nan=False)


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def db_open(path):
    if path.suffix.lower() != ".sqlite":
        raise ValueError("store_must_be_sqlite")
    conn = sqlite3.connect(path, timeout=60)
    conn.executescript("""
        CREATE TABLE IF NOT EXISTS captures (
            career TEXT NOT NULL, branch TEXT NOT NULL, sha TEXT NOT NULL,
            game_date TEXT NOT NULL, scope TEXT NOT NULL, observed_utc TEXT NOT NULL,
            payload TEXT NOT NULL, PRIMARY KEY(career, branch, sha),
            UNIQUE(career, branch, game_date)
        );
        CREATE TABLE IF NOT EXISTS failures (
            career TEXT NOT NULL, branch TEXT NOT NULL, sha TEXT,
            observed_utc TEXT NOT NULL, stage TEXT NOT NULL, error TEXT NOT NULL
        );
    """)
    capture_integrity.initialize(conn)
    return conn


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def prior(conn, career, branch, sha, scope, game_date=None):
    capture_integrity.verify(conn, career, branch)
    rows = conn.execute(
        "SELECT sha, scope, game_date FROM captures WHERE career=? AND branch=? ORDER BY game_date DESC",
        (career, branch)).fetchall()
    if any(row[1] != scope for row in rows):
        raise ValueError("branch_scope_changed")
    if any(row[0] == sha for row in rows):
        return "duplicate"
    if game_date and rows and game_date <= rows[0][2]:
        raise ValueError("same_date_or_rollback_requires_separate_branch")
    return None


def import_save(conn, file, expected, career, branch, scope, reader=extract, scratch=None):
    if file.suffix.lower() != ".fm" or not re.fullmatch(r"[a-fA-F0-9]{64}", expected):
        raise ValueError("save_extension_or_hash_invalid")
    expected = expected.lower()
    start = time.perf_counter()
    scope_text = encode(scope)
    stage = "source_hash"
    try:
        if digest(file) != expected:
            raise ValueError("source_hash_mismatch")
        if prior(conn, career, branch, expected, scope_text):
            return {"status": "duplicate", "sha256": expected}
        stage = "copy_and_parse"
        with tempfile.TemporaryDirectory(prefix="provider-", dir=scratch) as work:
            copy = Path(work) / "input.fm"
            shutil.copyfile(file, copy)
            if digest(copy) != expected or digest(file) != expected:
                raise ValueError("unstable_source")
            payload = reader(copy, scope)
            if digest(copy) != expected or digest(file) != expected:
                raise ValueError("source_or_copy_changed")
        game_date = date.fromisoformat(payload["date"]).isoformat()
        payload["schema"] = "potentialproject.provider.snapshot/1"
        stage = "publish"
        with conn:
            conn.execute("BEGIN IMMEDIATE")
            if prior(conn, career, branch, expected, scope_text, game_date):
                return {"status": "duplicate", "sha256": expected}
            payload_text = encode(payload)
            conn.execute("INSERT INTO captures VALUES (?,?,?,?,?,?,?)",
                         (career, branch, expected, game_date, scope_text, utc_now(), payload_text))
            capture_integrity.add(conn, career, branch, expected, game_date, scope_text, payload_text)
        return {"status": "imported", "sha256": expected, "date": game_date,
                "elapsed_seconds": round(time.perf_counter() - start, 3)}
    except Exception as error:
        code = str(error) if re.fullmatch(r"[a-z_]+", str(error)) else type(error).__name__
        with conn:
            conn.execute("INSERT INTO failures VALUES (?,?,?,?,?,?)",
                         (career, branch, expected, utc_now(), stage, code))
        raise


def fixture_key(f):
    if (not f or f["scope"] not in ("regular", "playoff") or not f["date"]
            or f["home"] == f["away"] or (f["round_index"] is None and f["kickoff"] is None)):
        return None
    return tuple(f[field] for field in ("year", "competition", "stage", "round_index",
                                        "date", "kickoff", "home", "away"))


def period_matches(day, scope):
    return scope["start"] <= day <= scope["end"]


def candidate(row, fixture_counts, known_teams):
    if row["person"] is None:
        return "unlinked_person", None
    if row["candidate_count"] != 1:
        return "fixture_missing_or_ambiguous", None
    f = row["fixture"]
    key = fixture_key(f)
    if not key or fixture_counts[key] != 1:
        return "fixture_key_unverified", None
    if not f.get("played") or row["opponent"] not in (f["home"], f["away"]):
        return "fixture_opponent_or_status_unverified", None
    own = f["away"] if row["opponent"] == f["home"] else f["home"]
    if own not in known_teams.get(tuple(row["person"]), ()) and own not in row["season_teams"]:
        return "historical_team_unverified", None
    if not row["has_stats"] or not row["stats_in_range"] or not row["metrics"].get("minutes"):
        return "stats_unavailable", None
    return None, (key, *row["person"], own)


def month_gaps(dates):
    observed = {d[:7] for d in dates}
    first, last = dates[0], dates[-1]
    i, end = int(first[:4]) * 12 + int(first[5:7]) - 1, int(last[:4]) * 12 + int(last[5:7]) - 1
    return [f"{x//12:04d}-{x%12+1:02d}" for x in range(i, end + 1)
            if f"{x//12:04d}-{x%12+1:02d}" not in observed]


def reconcile(conn, career, branch):
    # Verify and read all rows from one SQLite snapshot, including concurrent imports.
    if conn.in_transaction:
        return _reconcile(conn, career, branch)
    with conn:
        conn.execute("BEGIN")
        return _reconcile(conn, career, branch)


def reconcile_fixture_facts(previous, current):
    """A missing score is a loss of observation, not a contradictory observed score."""
    merged = dict(current)
    conflict = False
    a, b = previous.get("neutral"), current.get("neutral")
    if a is not None and b is not None and a != b:
        conflict = True
    if b is None:
        merged["neutral"] = a
    a, b = previous.get("score"), current.get("score")
    if isinstance(a, (list, tuple)) and isinstance(b, (list, tuple)) and len(a) == len(b) == 2:
        conflict |= any(x is not None and y is not None and x != y for x, y in zip(a, b))
        merged["score"] = [x if y is None else y for x, y in zip(a, b)]
    elif a is not None and b is not None and a != b:
        conflict = True
    elif b is None:
        merged["score"] = a
    return merged, conflict


def _reconcile(conn, career, branch):
    provenance = capture_integrity.verify(conn, career, branch)
    records = conn.execute("SELECT sha, game_date, scope, payload FROM captures WHERE career=? AND branch=? ORDER BY game_date",
                           (career, branch)).fetchall()
    if not records:
        raise ValueError("no_captures")
    scope = json.loads(records[0][2])
    merged, contested = {}, set()
    missing_scores = set()
    fixtures, fixture_conflicts, quarantined, metadata = {}, set(), [], []
    membership, snapshot_report = {}, {}
    latest_keys, latest_contested = set(), set()
    captures = [(sha, day, json.loads(raw)) for sha, day, _, raw in records]
    known_teams = defaultdict(set)
    for _, _, snapshot in captures:
        for row in snapshot["season_rows"]:
            if row["person"] and row["source"] == "history" and row["competition_reference"] == scope["competition"]:
                known_teams[tuple(row["person"])].add(row["team"])
    for sha, day, snapshot in captures:
        counts = Counter(fixture_key(f) for f in snapshot["fixtures"] if f["played"])
        valid_fixtures = set()
        fixture_conflicts.update(k for k, n in counts.items() if k and n != 1)
        for f in snapshot["fixtures"]:
            key = fixture_key(f)
            expected_kind = "regular" if f["stage"] in scope["regular"] else "playoff" if f["stage"] in scope["playoff"] else None
            if key and (f["competition"] != scope["competition"] or f["year"] != scope["year"] or f["scope"] != expected_kind):
                fixture_conflicts.add(key)
                continue
            if key and f["played"] and counts[key] == 1:
                valid_fixtures.add(key)
                if not isinstance(f.get("score"), (list, tuple)) or any(x is None for x in f["score"]):
                    missing_scores.add((sha, key))
                if key in fixtures:
                    merged_fixture, conflict = reconcile_fixture_facts(fixtures[key], f)
                    if conflict:
                        fixture_conflicts.add(key)
                    fixtures[key] = merged_fixture
                else:
                    fixtures[key] = f
        source_fixtures = {fixture_key(f): f for f in snapshot["fixtures"] if fixture_key(f) in valid_fixtures}
        matches, reasons = set(), Counter()
        local_keys = set()
        current_facts, current_contested = {}, set()
        for index, row in enumerate(snapshot["matches"]):
            reason, key = candidate(row, counts, known_teams)
            if reason:
                reasons[reason] += 1
                quarantined.append({"sha": sha, "collection": "matches", "index": index, "reason": reason})
                continue
            if key[0] not in valid_fixtures:
                quarantined.append({"sha": sha, "collection": "matches", "index": index, "reason": "fixture_scope_unverified"})
                continue
            if any(row["fixture"].get(field) != source_fixtures[key[0]].get(field) for field in ("score", "neutral", "played")):
                fixture_conflicts.add(key[0])
                quarantined.append({"sha": sha, "collection": "matches", "index": index, "reason": "fixture_fact_conflict"})
                continue
            matches.add(key)
            if key[3] in row["season_teams"]:
                local_keys.add(key)
            facts = {"position_slot": row["position_slot"], **row["metrics"]}
            local = current_facts.setdefault(key, {})
            previous = merged.setdefault(key, {"facts": {}, "sources": set()})
            previous["sources"].add(sha)
            for name, value in facts.items():
                if value is None:
                    continue
                if name in local and local[name] != value:
                    current_contested.add(key)
                else:
                    local[name] = value
                if name in previous["facts"] and previous["facts"][name] != value:
                    contested.add(key)
                else:
                    previous["facts"][name] = value
        for index, row in enumerate(snapshot["season_rows"]):
            if row["person"] is None:
                quarantined.append({"sha": sha, "collection": "season_rows", "index": index,
                                    "reason": "unlinked_season_owner"})
        for row in snapshot["players"]:
            if not row["person"]:
                continue
            key = tuple(row["person"])
            current = (row["team_id"], row["club_uid"], row["on_loan"], row["contract_club_uid"],
                       row["loan_parent_club_uid"])
            history = membership.setdefault(key, [])
            if not history or history[-1]["state"] != current:
                history.append({"observed_on": day, "state": current})
        latest_keys, latest_contested = local_keys, current_contested
        snapshot_report[day] = {"sha": sha, "fixtures": len(valid_fixtures), "linked_match_rows": len(matches),
                                "raw_match_rows": len(snapshot["matches"]), "players": len(snapshot["players"]),
                                "season_rows": len(snapshot["season_rows"]), "match_quarantine": dict(reasons),
                                "build": snapshot["build"], "parser": snapshot["parser"],
                                "parser_warning_count": len(snapshot["warnings"])}
        metadata.append((day, snapshot))
    # A purported reschedule with the same round/team slot but different keys remains ambiguous.
    slots = defaultdict(set)
    for key in fixtures:
        if key[3] is not None:
            slots[(key[0], key[1], key[2], key[3], key[6], key[7])].add(key)
    for group in slots.values():
        if len(group) > 1:
            fixture_conflicts.update(group)
    usable = {key for key in merged if key not in contested and key[0] not in fixture_conflicts}
    baseline = latest_keys - latest_contested
    coverage = {}
    for kind in ("regular", "playoff"):
        def only(keys):
            return {key for key in keys if fixtures[key[0]]["scope"] == kind}
        many, single = only(usable), only(baseline)
        coverage[kind] = {"latest_linked_rows": len(single), "all_linked_rows": len(many),
                          "added_rows": len(many - single), "excluded_after_merge": len(single - many),
                          "net_change_rows": len(many) - len(single),
                          "latest_covered_fixtures": len({key[0] for key in single}),
                          "all_covered_fixtures": len({key[0] for key in many}),
                          "played_verified_key_fixtures": sum(f["scope"] == kind for k, f in fixtures.items()
                                                              if k not in fixture_conflicts)}
    latest_regular = [f for f in metadata[-1][1]["fixtures"] if f["scope"] == "regular" and f["played"]]
    expected_starts = 22 * len(latest_regular)
    archive = archive_reconciliation(metadata, scope)
    identities = [{tuple(row["person"]) for row in snap["players"] if row["person"]}
                  for _, snap in metadata]
    earlier_only_people = len(set().union(*identities[:-1]) - identities[-1])
    if "linked_history_starts" in archive:
        archive["expected_minus_linked_history_starts"] = expected_starts - archive["linked_history_starts"]
    staging = regular_candidates(usable, merged, fixtures)
    return {"schema": "potentialproject.provider.review/1", "usage": "diagnostic_only",
            "source_status": "source_unverified", "settlement_allowed": False,
            "career": career, "branch": branch, "scope": scope, "observed_dates": list(snapshot_report),
            "missing_months_between_captures": month_gaps(list(snapshot_report)),
            "snapshots": snapshot_report, "capture_integrity": provenance, "coverage": coverage,
            "team_report_review": review_team_reports(captures, fixtures, fixture_conflicts, fixture_key), "expected_regular_starts_candidate": expected_starts,
            "archive_comparison": archive, "season_transition_review": transition_review(metadata, scope),
            "missing_score_observations": len(missing_scores), "regular_rows_in_latest_schedule": len(latest_regular),
            "regular_candidate_rows": staging, "earlier_only_identities": earlier_only_people, "fixture_conflict_count": len(fixture_conflicts),
            "match_conflict_count": len(contested),
            "quarantine_counts": dict(Counter(row["reason"] for row in quarantined)),
            "membership_changes_observed": sum(len(h) > 1 for h in membership.values()),
            "core_candidate_schema": "potentialproject.evaluation/1",
            "core_blockers": ["provider_source_unverified", "regular_metric_range_unverified",
                              "cohort_completeness_unverified", "actual_position_minutes_unverified",
                              "fixture_player_team_link_provisional", "xgp_unverified"],
            "review_records": [{"fixture_key": key[0], "person": key[1:3], "team": key[3],
                                "facts": merged[key]["facts"], "source_hashes": sorted(merged[key]["sources"])}
                               for key in sorted(usable, key=encode)],
            "quarantine": quarantined,
            "conflicts": {"fixtures": sorted(fixture_conflicts, key=encode),
                          "matches": sorted(contested, key=encode)},
            "membership_observations": [{"person": person, "states": states}
                                        for person, states in sorted(membership.items()) if len(states) > 1]}


def regular_candidates(keys, merged, fixtures):
    """Review-only projection. Missing match populations cannot supply valid season totals."""
    players = {}
    for key in sorted(keys, key=encode):
        fixture, uid, dob, team = key
        if fixtures[fixture]["scope"] != "regular":
            continue
        output = players.setdefault((uid, dob, team), {
            "player": {"uid": uid, "birth_date": dob}, "team": team,
            "observed_matches": 0, "observed_minutes": 0, "actual_position": None,
            "available_minutes": None, "position_slot_counts": Counter(), "metric_observations": {}
        })
        output["observed_matches"] += 1
        facts = merged[key]["facts"]
        output["observed_minutes"] += facts["minutes"]
        if "position_slot" in facts:
            output["position_slot_counts"][facts["position_slot"]] += 1
        for field in ("goals", "assists", "rating", "passes_attempted", "passes_completed"):
            if field in facts:
                metric = output["metric_observations"].setdefault(field, {"sum": 0, "rows": 0})
                metric["sum"] += facts[field]
                metric["rows"] += 1
    return list(players.values())


SEASON_TOTAL_FIELDS = ("starts", "substitute_appearances", "minutes")


def season_groups(snapshot, scope, source):
    groups = defaultdict(list)
    for row in snapshot["season_rows"]:
        if row["source"] != source or row["person"] is None:
            continue
        if source == "history" and (row["competition_reference"] != scope["competition"]
                                     or row.get("season_year") != scope["year"]):
            continue
        groups[(*row["person"], row["team"])].append(row["metrics"])
    return groups


def season_totals(metrics):
    values = tuple(metrics.get(field) for field in SEASON_TOTAL_FIELDS)
    if all(type(value) is int and value >= 0 for value in values):
        return values
    return None


def unique_season_totals(groups):
    """Resolve identical observed totals only; preserve conflicting or missing groups."""
    resolved = {}
    counts = Counter()
    for key, rows in groups.items():
        totals = [season_totals(row) for row in rows]
        if None in totals:
            counts["missing"] += 1
        elif len(set(totals)) != 1:
            counts["conflicting_duplicates"] += 1
        else:
            resolved[key] = totals[0]
            if len(rows) > 1:
                counts["identical_duplicates"] += 1
    return resolved, counts


def next_season_observed(snapshot, scope):
    years = snapshot.get("fixture_year_observations") or {}
    current = [row["metrics"] for row in snapshot["season_rows"] if row["source"] == "current"]
    return (bool(years.get(str(scope["year"] + 1))) and bool(current)
            and all(season_totals(row) == (0, 0, 0) for row in current))


def transition_review(metadata, scope):
    """Separate old-season totals from new-season current rows; diagnostic only."""
    day, snapshot = metadata[-1]
    years = snapshot.get("fixture_year_observations")
    current = [row for row in snapshot["season_rows"] if row["source"] == "current"]
    live = season_groups(snapshot, scope, "current")
    archive = season_groups(snapshot, scope, "history")
    new_schedule_seen = day > scope["end"] and bool((years or {}).get(str(scope["year"] + 1)))
    rollover_observed = new_schedule_seen and next_season_observed(snapshot, scope)
    history_totals, history_quality = unique_season_totals(archive)
    live_totals, live_quality = unique_season_totals(live)
    # Preserve the legacy partial-start diagnostic separately. When rollover is
    # observed, current rows belong to the new season candidate, never the old.
    live_candidates = {} if new_schedule_seen else {
        key: rows[0] for key, rows in live.items() if len(rows) == 1}
    archive_candidates = {
        key: rows[0] for key, rows in archive.items()
        if len(rows) == 1 and (new_schedule_seen or key not in live)}
    def starts(rows):
        return sum(row["starts"] for row in rows if type(row.get("starts")) is int and row["starts"] >= 0)
    candidate_starts = starts((*live_candidates.values(), *archive_candidates.values()))
    expected_starts = 22 * sum(f["played"] and f["scope"] == "regular" and
                               f["competition"] == scope["competition"] and f["year"] == scope["year"]
                               for f in snapshot["fixtures"])
    # Use the last pre-boundary observation as a separately retained baseline.
    prior = [(date, snap) for date, snap in metadata if period_matches(date, scope)]
    boundary = None
    if prior:
        baseline_day, baseline = prior[-1]
        baseline_live, _ = unique_season_totals(season_groups(baseline, scope, "current"))
        baseline_history, _ = unique_season_totals(season_groups(baseline, scope, "history"))
        baseline_totals = {**baseline_history, **baseline_live}
        positive = {key: totals for key, totals in baseline_totals.items() if totals[2] > 0}
        matched = {key for key, totals in positive.items()
                   if totals in [season_totals(row) for row in archive.get(key, [])]}
        earlier_matches = set()
        earlier_sources = {}
        for date, snap in metadata:
            if baseline_day < date < day:
                earlier = season_groups(snap, scope, "history")
                observed = {key for key in positive.keys() - matched
                            if positive[key] in [season_totals(row) for row in earlier.get(key, [])]}
                earlier_sources[date] = len(observed)
                earlier_matches.update(observed)
        def summarize(keys):
            return dict(keys=len(keys), **{field: sum(positive[key][index] for key in keys)
                                              for index, field in enumerate(SEASON_TOTAL_FIELDS)})
        boundary = {
            "baseline_date": baseline_day,
            "baseline_positive": summarize(positive),
            "latest_history_exact_candidates": summarize(matched),
            "earlier_history_only_exact_candidates": summarize(earlier_matches),
            "earlier_history_match_dates": earlier_sources,
            "unmatched_baseline": summarize(positive.keys() - matched - earlier_matches),
        }
    return {"status": "season_rollover_unverified" if day > scope["end"] else "scope_end_not_passed",
            "latest_date": day, "schedule_year_observations": years,
            "rollover_observed": rollover_observed,
            "current_season_attribution": ("next_season_candidate" if rollover_observed else
                                           "ambiguous_new_schedule" if new_schedule_seen else "unverified"),
            "current_positive_rows": sum((row["metrics"].get("minutes") or 0) > 0 for row in current),
            "current_missing_totals": live_quality["missing"],
            "history_rows": sum(row["source"] == "history" for row in snapshot["season_rows"]),
            "current_history_overlap_keys": len(live.keys() & archive.keys()),
            "duplicate_current_keys": sum(len(rows) != 1 for rows in live.values()),
            "duplicate_history_keys": sum(len(rows) != 1 for rows in archive.values()),
            "history_totals_quality": dict(history_quality),
            "history_resolved_starts_candidate": sum(totals[0] for totals in history_totals.values()),
            "nonoverlap_start_sum_candidate": candidate_starts,
            "expected_starts_candidate": expected_starts,
            "start_gap_candidate": expected_starts - candidate_starts,
            "boundary_comparison": boundary,
            "rollover_verified": False}


def archive_reconciliation(metadata, scope):
    def rows(snapshot, source):
        grouped = defaultdict(list)
        for row in snapshot["season_rows"]:
            if row["source"] == source and row["person"]:
                if source == "history" and (row["competition_reference"] != scope["competition"]
                                            or row.get("season_year") not in (None, scope["year"])):
                    continue
                grouped[(*row["person"], row["team"])].append(row["metrics"])
        return grouped

    last_day, latest = metadata[-1]
    prior = [(day, snapshot) for day, snapshot in metadata[:-1] if period_matches(day, scope)]
    if not prior:
        return {"status": "no_prior_snapshot_for_comparison"}
    before_day, before = prior[-1]
    live_groups, archive_groups = rows(before, "current"), rows(latest, "history")
    live = {key: values[0] for key, values in live_groups.items() if len(values) == 1}
    archive = {key: values[0] for key, values in archive_groups.items() if len(values) == 1}
    duplicate_groups = [values for values in archive_groups.values() if len(values) > 1]
    common = live.keys() & archive.keys()
    measured, unequal = Counter(), Counter()
    for key in common:
        for metric, value in live[key].items():
            other = archive[key].get(metric)
            if value is not None and other is not None:
                measured[metric] += 1
                unequal[metric] += value != other
    return {"status": "descriptive_unverified_scope", "current_date": before_day, "history_date": last_day,
            "joined_player_team_rows": len(common), "current_only": len(live.keys() - archive.keys()),
            "history_only": len(archive.keys() - live.keys()), "compared_fields": dict(measured),
            "unequal_fields": dict(unequal), "current_starts": sum(m.get("starts") or 0 for m in live.values()),
            "linked_history_starts": sum(m.get("starts") or 0 for m in archive.values()),
            "history_duplicate_player_team_keys": len(duplicate_groups),
            "starts_in_excluded_duplicate_groups":
                sum(m.get("starts") or 0 for group in duplicate_groups for m in group)}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--store", required=True, type=Path)
    p.add_argument("--career", required=True)
    p.add_argument("--branch", required=True)
    sub = p.add_subparsers(dest="action", required=True)
    imp = sub.add_parser("import")
    imp.add_argument("file", type=Path)
    imp.add_argument("--sha256", required=True)
    imp.add_argument("--competition", required=True, type=int)
    imp.add_argument("--year", required=True, type=int)
    imp.add_argument("--regular", required=True, nargs="+", type=int)
    imp.add_argument("--playoff", nargs="*", type=int, default=[])
    imp.add_argument("--start", required=True, type=date.fromisoformat)
    imp.add_argument("--end", required=True, type=date.fromisoformat)
    report = sub.add_parser("report")
    report.add_argument("--output", required=True, type=Path)
    args = p.parse_args()
    with closing(db_open(args.store)) as conn:
        if args.action == "import":
            if set(args.regular) & set(args.playoff) or args.start > args.end or args.start.year != args.year:
                p.error("invalid scope")
            scope = {"competition": args.competition, "year": args.year, "regular": sorted(set(args.regular)),
                     "playoff": sorted(set(args.playoff)), "start": str(args.start), "end": str(args.end)}
            print(encode(import_save(conn, args.file, args.sha256, args.career, args.branch, scope,
                                     scratch=args.store.resolve().parent)))
        else:
            if args.output.suffix.lower() != ".json":
                p.error("output must end in .json")
            result = reconcile(conn, args.career, args.branch)
            with args.output.open("x", encoding="utf-8") as out:
                out.write(encode(result) + "\n")


if __name__ == "__main__":
    main()
