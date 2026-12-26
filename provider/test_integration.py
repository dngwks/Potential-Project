from pathlib import Path
import unittest, tempfile, sqlite3, json
from unittest.mock import patch
from capture import db_open, digest, import_save, reconcile
from test_capture import SCOPE, fixture, match, snapshot
from evidence_review import inspect_artifact, review_references
class IntegrationTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.root=Path(self.temp.name)
        self.path=self.root/'test.sqlite'
        self.conn=db_open(self.path)
    def tearDown(self):
        self.conn.close()
        self.temp.cleanup()
    def add(self, name, data, branch='main'):
        path=self.root/(name+'.fm')
        path.write_text(name, 'utf8')
        return import_save(self.conn, path, digest(path), 'career', branch, SCOPE, lambda *_:data)
    def test_tamper_and_orphan(self):
        self.add('one', snapshot('2027-06-01', []))
        self.conn.execute("UPDATE captures SET payload='{}'")
        self.conn.commit()
        self.assertRaisesRegex(ValueError, 'capture_integrity_conflict', reconcile, self.conn, 'career', 'main')
    def test_missing_seal(self):
        self.add('one', snapshot('2027-06-01', []))
        self.conn.execute('DELETE FROM capture_integrity')
        self.conn.commit()
        self.assertRaisesRegex(ValueError, 'capture_integrity_conflict', reconcile, self.conn, 'career', 'main')
    def test_duplicate_seal_and_reopen(self):
        data=snapshot('2027-06-01', [])
        self.add('one', data)
        self.conn.close()
        self.conn=db_open(self.path)
        self.assertEqual(self.add('one', data)['status'], 'duplicate')
        self.assertEqual(reconcile(self.conn, 'career', 'main')['capture_integrity'], {'captured':1, 'legacy_baseline':0})
    def test_atomic_seal_failure(self):
        with patch('capture.capture_integrity.add', side_effect=RuntimeError('seal')):
            self.assertRaises(RuntimeError, self.add, 'one', snapshot('2027-06-01', []))
        self.assertEqual(self.conn.execute('SELECT COUNT(*) FROM captures').fetchone()[0], 0)
        self.assertEqual(self.conn.execute('SELECT COUNT(*) FROM capture_integrity').fetchone()[0], 0)
        self.assertEqual(self.add('one', snapshot('2027-06-01', []))['status'], 'imported')
    def test_migrate_legacy(self):
        self.add('one', snapshot('2027-06-01', []))
        self.conn.execute('DROP TABLE capture_integrity')
        self.conn.execute('DROP TABLE capture_store_meta')
        self.conn.commit()
        self.conn.close()
        self.conn=db_open(self.path)
        r=reconcile(self.conn, 'career', 'main')
        self.assertEqual(r['capture_integrity'], {'captured':0, 'legacy_baseline':1})
        self.assertFalse(r['settlement_allowed'])
    def test_opponent_mismatch(self):
        f=fixture('2027-06-01', 1)
        r=match(f)
        r['opponent']=99
        self.add('one', snapshot('2027-06-02', [r]))
        a=reconcile(self.conn, 'career', 'main')
        self.assertEqual(a['quarantine_counts']['fixture_opponent_or_status_unverified'], 1)
    def test_cross_capture_duplicate_quarantine(self):
        f=fixture('2027-06-01', 1)
        self.add('one', snapshot('2027-06-02', [match(f)]))
        data=snapshot('2027-06-03', [match(f)])
        data['fixtures'].append(f)
        self.add('two', data)
        a=reconcile(self.conn, 'career', 'main')
        self.assertEqual(a['fixture_conflict_count'], 1)
        self.assertEqual(a['review_records'], [])
    def test_wrong_stage(self):
        f=fixture('2027-06-01', 1)
        f['stage']=123
        self.add('one', snapshot('2027-06-02', [match(f)]))
        a=reconcile(self.conn, 'career', 'main')
        self.assertEqual(a['quarantine_counts']['fixture_scope_unverified'], 1)
    def test_report_dedupe_conflict(self):
        f=fixture('2027-06-01', 1)
        def snap(day, shots):
            a=snapshot(day, [match(f)])
            a['team_reports']=[dict(fixture=f, team=t, facts=dict(shots=shots if t == 7 else 4)) for t in (7, 8)]
            return a
        self.add('one', snap('2027-06-02', 10))
        self.add('two', snap('2027-06-03', 10))
        r=reconcile(self.conn, 'career', 'main')['team_report_review']
        self.assertEqual(r['complete_fixtures'], 1)
        self.assertEqual(len(r['rows'][0]['source_hashes']), 2)
        self.add('three', snap('2027-06-04', 11))
        r=reconcile(self.conn, 'career', 'main')['team_report_review']
        self.assertEqual(r['complete_fixtures'], 0)
        self.assertEqual(len(r['conflicting_fixtures']), 1)
    def test_artifact_scope_and_integrity(self):
        p=self.root/'a.json'
        p.write_text('{}', 'utf8')
        r=dict(artifact=p.name, sha256=digest(p), scope='offline')
        self.assertEqual(inspect_artifact(self.root, r, 'offline'), 'artifact_integrity_only')
        self.assertEqual(inspect_artifact(self.root, r, 'runtime'), 'scope_mismatch')
        self.assertEqual(inspect_artifact(self.root, dict(r, artifact=str(p)), 'offline'), 'outside_root')
        self.assertEqual(review_references(self.root, [r, r], 'offline')['checks'], ['artifact_integrity_only', 'duplicate_reference'])
        p.write_text('tamper', 'utf8')
        self.assertEqual(inspect_artifact(self.root, r, 'offline'), 'hash_mismatch')
    def test_optional_report_reader(self):
        from fm_adapter import collect_team_reports
        class Unsupported:
            def team_match_stats(self):
                raise RuntimeError("unsupported")
        rows, status=collect_team_reports(Unsupported(), SCOPE, [fixture("2027-06-01", 1)])
        self.assertEqual(rows, [])
        self.assertEqual(status, {"status":"unavailable", "error":"RuntimeError"})
    def test_score_missing_vs_contradiction(self):
        f=fixture("2027-06-01", 1)
        self.add("first", snapshot("2027-06-02", [match(f)]))
        unavailable=f|{"score":[None, None]}
        self.add("missing", snapshot("2027-06-03", [match(unavailable)]))
        r=reconcile(self.conn, "career", "main")
        self.assertEqual(r["fixture_conflict_count"], 0)
        self.assertEqual(r["missing_score_observations"], 1)
        self.assertEqual(len(r["review_records"]), 1)
        changed=f|{"score":[3, 0]}
        self.add("changed", snapshot("2027-06-04", [match(changed)]))
        r=reconcile(self.conn, "career", "main")
        self.assertEqual(r["fixture_conflict_count"], 1)
        self.assertEqual(r["review_records"], [])
    def test_season_rollover_not_date_based(self):
        s=snapshot("2027-07-01", [])
        s["fixture_year_observations"]={"2026":380}
        s["season_rows"]=[dict(person=[10, "2005-01-01"], source="current", team=7, metrics=dict(minutes=900))]
        self.add("after", s)
        report=reconcile(self.conn, "career", "main")["season_transition_review"]
        self.assertEqual(report["status"], "season_rollover_unverified")
        self.assertEqual(report["current_positive_rows"], 1)
        self.assertFalse(report["rollover_verified"])
    def test_rollover_nonoverlap_and_year(self):
        f=fixture("2027-06-01", 1)
        s=snapshot("2027-07-01", [match(f)])
        def row(uid, source, starts, year=2026):
            return dict(person=[uid, "2005-01-01"], source=source, team=7, competition_reference=10,
                        season_year=year, metrics=dict(starts=starts, minutes=90*starts))
        s["season_rows"]=[row(10, "current", 5), row(10, "history", 5), row(11, "history", 2),
                          row(12, "history", 7, 2025), row(13, "history", 1), row(13, "history", 1)]
        self.add("after", s)
        r=reconcile(self.conn, "career", "main")["season_transition_review"]
        self.assertEqual(r["nonoverlap_start_sum_candidate"], 7)
        self.assertEqual(r["current_history_overlap_keys"], 1)
        self.assertEqual(r["duplicate_history_keys"], 1)
        self.assertEqual(r["start_gap_candidate"], 15)
        self.assertFalse(r["rollover_verified"])
    def test_invalid_evidence_shape_is_quarantined(self):
        p=self.root/'evidence.json'
        p.write_text('{}', 'utf8')
        good=dict(artifact=p.name, sha256=digest(p), scope='offline')
        records=[dict(good, artifact=['x']), dict(good, sha256={'hash':good['sha256']}),
                 good, dict(good, sha256=good['sha256'].upper()), dict(good, scope='other')]
        result=review_references(self.root, records, 'offline')
        self.assertEqual(result['checks'], ['missing_or_invalid', 'hash_invalid',
                         'artifact_integrity_only', 'duplicate_reference', 'scope_mismatch'])
        self.assertFalse(result['settlement_allowed'])

    def _downgrade_to_v1(self):
        from capture_integrity import _legacy_seal
        for row in self.conn.execute('SELECT career,branch,sha,game_date,scope,payload FROM captures').fetchall():
            self.conn.execute('UPDATE capture_integrity SET content_sha=? WHERE career=? AND branch=? AND sha=?',
                              (_legacy_seal(*row), *row[:3]))
        self.conn.execute("UPDATE capture_store_meta SET value='1' WHERE key='integrity_schema'")
        self.conn.commit()

    def test_origin_tamper_rejected_in_both_directions(self):
        self.add('one', snapshot('2027-06-01', []))
        self.conn.execute("UPDATE capture_integrity SET origin='legacy_baseline'")
        self.conn.commit()
        self.assertRaisesRegex(ValueError, 'capture_integrity_conflict', reconcile, self.conn, 'career', 'main')
        # Recreate a genuinely legacy baseline, then attempt to upgrade it.
        self.conn.execute('DROP TABLE capture_integrity')
        self.conn.execute('DROP TABLE capture_store_meta')
        self.conn.commit()
        self.conn.close()
        self.conn=db_open(self.path)
        self.conn.execute("UPDATE capture_integrity SET origin='captured'")
        self.conn.commit()
        self.assertRaisesRegex(ValueError, 'capture_integrity_conflict', reconcile, self.conn, 'career', 'main')

    def test_v1_migration_preserves_content_but_not_unauthenticated_origin(self):
        self.add('one', snapshot('2027-06-01', []))
        self.add('two', snapshot('2027-06-02', []), branch='other')
        original=self.conn.execute('SELECT * FROM captures ORDER BY branch').fetchall()
        self._downgrade_to_v1()
        self.conn.execute("UPDATE capture_integrity SET origin='legacy_baseline' WHERE branch='other'")
        self.conn.commit()
        self.conn.close()
        self.conn=db_open(self.path)
        self.assertEqual(self.conn.execute('SELECT * FROM captures ORDER BY branch').fetchall(), original)
        for branch in ('main', 'other'):
            self.assertEqual(reconcile(self.conn, 'career', branch)['capture_integrity'], {'captured':0, 'legacy_baseline':1})
        self.assertEqual(self.conn.execute("SELECT value FROM capture_store_meta WHERE key='integrity_schema'").fetchone(), ('2',))
        self.assertEqual(self.add('one', snapshot('2027-06-01', []))['status'], 'duplicate')
        self.add('three', snapshot('2027-06-03', []))
        self.conn.close()
        self.conn=db_open(self.path)
        self.assertEqual(reconcile(self.conn, 'career', 'main')['capture_integrity'], {'captured':1, 'legacy_baseline':1})

    def test_v1_corruption_rejects_migration_atomically(self):
        from capture_integrity import initialize
        self.add('one', snapshot('2027-06-01', []))
        self.add('two', snapshot('2027-06-02', []), branch='other')
        self._downgrade_to_v1()
        self.conn.execute("UPDATE captures SET payload='{}' WHERE branch='other'")
        self.conn.commit()
        old=self.conn.execute('SELECT * FROM capture_integrity ORDER BY branch').fetchall()
        self.assertRaisesRegex(ValueError, 'capture_integrity_migration_conflict', initialize, self.conn)
        self.assertEqual(self.conn.execute('SELECT * FROM capture_integrity ORDER BY branch').fetchall(), old)
        self.assertEqual(self.conn.execute("SELECT value FROM capture_store_meta WHERE key='integrity_schema'").fetchone(), ('1',))

    def test_post_rollover_zero_current_does_not_mask_history(self):
        first = snapshot("2027-06-03", [])
        first["fixture_year_observations"] = {"2026": 380}
        def row(uid, source, starts, subs, minutes):
            return dict(person=[uid, "2005-01-01"], source=source, team=7,
                        competition_reference=10, season_year=2026,
                        metrics=dict(starts=starts, substitute_appearances=subs, minutes=minutes))
        first["season_rows"] = [row(10, "current", 5, 1, 460), row(11, "current", 2, 0, 180),
                                row(12, "current", 1, 0, 90)]
        self.add("before", first)
        intermediate = snapshot("2027-07-01", [])
        intermediate["season_rows"] = [row(12, "history", 1, 0, 90)]
        self.add("mid", intermediate)
        after = snapshot("2027-07-13", [])
        after["fixture_year_observations"] = {"2026":380, "2027":380}
        after["season_rows"] = [row(10, "current", 0, 0, 0), row(11, "current", 0, 0, 0),
                               row(10, "history", 5, 1, 460), row(10, "history", 5, 1, 460),
                               row(11, "history", 2, 0, 180), row(11, "history", 2, 0, 179),
                               row(13, "history", 0, 0, None)]
        self.add("after", after)
        result = reconcile(self.conn, "career", "main")["season_transition_review"]
        self.assertTrue(result["rollover_observed"])
        self.assertFalse(result["rollover_verified"])
        self.assertEqual(result["history_totals_quality"],
                         {"identical_duplicates":1, "conflicting_duplicates":1, "missing":1})
        self.assertEqual(result["history_resolved_starts_candidate"], 5)
        boundary = result["boundary_comparison"]
        self.assertEqual(boundary["baseline_positive"]["starts"], 8)
        self.assertEqual(boundary["latest_history_exact_candidates"]["starts"], 7)
        self.assertEqual(boundary["earlier_history_only_exact_candidates"]["starts"], 1)
        self.assertEqual(boundary["unmatched_baseline"]["starts"], 0)

    def test_missing_current_minutes_cannot_confirm_rollover(self):
        data = snapshot("2027-07-13", [])
        data["fixture_year_observations"] = {"2026":380, "2027":380}
        data["season_rows"] = [dict(person=[10, "2005-01-01"], source="current", team=7,
                                    metrics=dict(starts=0, substitute_appearances=0, minutes=None))]
        self.add("missing", data)
        review = reconcile(self.conn, "career", "main")["season_transition_review"]
        self.assertFalse(review["rollover_observed"])
        self.assertEqual(review["current_missing_totals"], 1)

    def test_new_schedule_with_positive_current_is_ambiguous(self):
        data = snapshot("2027-07-13", [])
        data["fixture_year_observations"] = {"2026": 380, "2027": 380}
        def row(source, starts, minutes):
            return dict(person=[10,"2005-01-01"], source=source, team=7,
                        competition_reference=10, season_year=2026,
                        metrics=dict(starts=starts, substitute_appearances=0, minutes=minutes))
        data["season_rows"] = [row("current",1,90), row("history",8,720)]
        self.add("ambiguous",data)
        report = reconcile(self.conn,"career","main")["season_transition_review"]
        self.assertFalse(report["rollover_observed"])
        self.assertEqual(report["current_season_attribution"],"ambiguous_new_schedule")
        self.assertEqual(report["nonoverlap_start_sum_candidate"],8)

if __name__ == '__main__':
    unittest.main(verbosity=2)
