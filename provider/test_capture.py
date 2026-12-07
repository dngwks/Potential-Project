from pathlib import Path
import tempfile
import unittest

from capture import db_open, digest, import_save, reconcile

SCOPE = {"competition": 10, "year": 2026, "regular": [213], "playoff": [3589],
         "start": "2026-07-01", "end": "2027-06-30"}


def fixture(day, round_index, playoff=False):
    return {"competition": 10, "year": 2026, "stage": 3589 if playoff else 213,
            "scope": "playoff" if playoff else "regular", "round_index": round_index,
            "date": day, "kickoff": "15:00", "home": 7, "away": 8, "played": True,
            "neutral": False, "score": [1, 0]}


def match(f, person=(10, "2005-01-01"), minutes=90):
    return {"person": person, "opponent": 8, "candidate_count": 1, "fixture": f,
            "season_teams": [7], "has_stats": True, "stats_in_range": True,
            "position_slot": "MC", "metrics": {"minutes": minutes, "goals": 0}}


def snapshot(day, matches):
    return {"date": day, "build": "synthetic", "parser": "synthetic", "warnings": [],
            "players": [], "clubs": [], "fixtures": [row["fixture"] for row in matches],
            "matches": matches, "season_rows": []}


class CaptureTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.conn = db_open(self.root / "test.sqlite")

    def tearDown(self):
        self.conn.close()
        self.temp.cleanup()

    def source(self, name):
        p = self.root / (name + ".fm")
        p.write_text(name, encoding="utf-8")
        return p

    def add(self, name, data, branch="main"):
        p = self.source(name)
        return import_save(self.conn, p, digest(p), "career", branch, SCOPE,
                           lambda copy, scope: data)

    def test_duplicate_does_not_parse_twice(self):
        p = self.source("one")
        reader = lambda copy, scope: snapshot("2027-06-14", [])
        self.assertEqual(import_save(self.conn, p, digest(p), "career", "main", SCOPE, reader)["status"], "imported")
        def unexpected(*_):
            self.fail("already imported")
        self.assertEqual(import_save(self.conn, p, digest(p), "career", "main", SCOPE, unexpected)["status"], "duplicate")

    def test_branch_same_day_and_rollback_isolation(self):
        self.add("first", snapshot("2027-06-14", []))
        for day in ("2027-06-14", "2027-06-13"):
            with self.assertRaisesRegex(ValueError, "separate_branch"):
                self.add(day, snapshot(day, []))
        self.add("fork", snapshot("2027-06-13", []), "fork")
        self.assertEqual(reconcile(self.conn, "career", "fork")["observed_dates"], ["2027-06-13"])

    def test_atomic_failure_and_retry(self):
        p = self.source("retry")
        def broken(*_):
            raise RuntimeError("synthetic failure")
        with self.assertRaises(RuntimeError):
            import_save(self.conn, p, digest(p), "career", "main", SCOPE, broken)
        self.assertEqual(self.conn.execute("SELECT count(*) FROM captures").fetchone()[0], 0)
        self.assertEqual(self.conn.execute("SELECT stage FROM failures").fetchone()[0], "copy_and_parse")
        self.assertEqual(import_save(self.conn, p, digest(p), "career", "main", SCOPE,
                                    lambda *_: snapshot("2027-06-14", []))["status"], "imported")
        self.assertEqual(p.read_text(encoding="utf-8"), "retry")

    def test_modified_copy_is_rejected(self):
        p = self.source("stable")
        expected = digest(p)
        def modifies(copy, _):
            copy.write_text("modified")
            return snapshot("2027-06-14", [])
        with self.assertRaisesRegex(ValueError, "source_or_copy_changed"):
            import_save(self.conn, p, expected, "career", "main", SCOPE, modifies)
        self.assertEqual(digest(p), expected)

    def test_merge_coverage_conflicts_and_missing_month(self):
        f1, f2, f3 = (fixture("2027-03-07", 30), fixture("2027-05-07", 35),
                      fixture("2027-05-31", 1, True))
        self.add("march", snapshot("2027-03-20", [match(f1)]))
        self.add("may", snapshot("2027-05-31", [match(f2), match(f3)]))
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(report["missing_months_between_captures"], ["2027-04"])
        self.assertEqual(report["coverage"]["regular"]["added_rows"], 1)
        self.assertEqual(report["coverage"]["playoff"]["all_linked_rows"], 1)
        self.add("june", snapshot("2027-06-05", [match(f2, minutes=89)]))
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(report["match_conflict_count"], 1)
        self.assertEqual(report["coverage"]["regular"]["all_linked_rows"], 1)
        self.assertFalse(report["settlement_allowed"])

    def test_unlinked_and_ambiguous_are_quarantined(self):
        f1, f2 = fixture("2027-06-01", 30), fixture("2027-06-02", 31)
        unknown = match(f1, person=None)
        ambiguous = match(f2)
        ambiguous["candidate_count"] = 2
        self.add("one", snapshot("2027-06-14", [unknown, ambiguous]))
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(report["quarantine_counts"], {"unlinked_person": 1, "fixture_missing_or_ambiguous": 1})
        self.assertEqual(report["review_records"], [])

    def test_later_exact_competition_teams_require_same_identity(self):
        f = fixture("2027-06-01", 20)
        pending = match(f)
        pending["season_teams"] = []
        self.add("early", snapshot("2027-06-14", [pending]))
        latest = snapshot("2027-06-30", [])
        latest["season_rows"] = [{"person": [10, "2005-01-01"], "source": "history",
                                 "competition_reference": 10, "team": 7, "metrics": {"starts": 1}}]
        self.add("later", latest)
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(report["coverage"]["regular"]["added_rows"], 1)
        self.assertEqual(report["archive_comparison"]["linked_history_starts"], 1)
        self.assertFalse(report["settlement_allowed"])
        # An older row for another DOB with no local association cannot borrow this team.
        other = match(f, person=(10, "2006-01-01"))
        other["season_teams"] = []
        self.add("other", snapshot("2027-06-14", [other]), "fork")
        self.add("fork-later", latest, "fork")
        fork = reconcile(self.conn, "career", "fork")
        self.assertEqual(fork["quarantine_counts"]["historical_team_unverified"], 1)

    def test_fixture_score_conflict_excludes_prior_matches(self):
        f = fixture("2027-06-01", 20)
        self.add("first", snapshot("2027-06-14", [match(f)]))
        updated = f | {"score": [2, 0]}
        self.add("second", snapshot("2027-06-30", [match(updated)]))
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(report["fixture_conflict_count"], 1)
        self.assertEqual(report["coverage"]["regular"]["excluded_after_merge"], 1)
        self.assertEqual(report["review_records"], [])

    def test_position_slot_not_minutes_and_provenance(self):
        f = fixture("2027-06-01", 30)
        self.add("one", snapshot("2027-06-14", [match(f)]))
        self.add("two", snapshot("2027-06-21", [match(f)]))
        report = reconcile(self.conn, "career", "main")
        self.assertEqual(len(report["review_records"]), 1)
        row = report["review_records"][0]
        self.assertEqual(len(row["source_hashes"]), 2)
        self.assertIn("position_slot", row["facts"])
        self.assertNotIn("position_minutes", row["facts"])
        self.assertEqual(report["source_status"], "source_unverified")


if __name__ == "__main__":
    unittest.main()
