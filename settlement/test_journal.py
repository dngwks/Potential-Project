from pathlib import Path
import unittest, tempfile, copy, sqlite3
from journal import Journal, SCHEMA
class JournalTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.path=Path(self.tmp.name)/'test.sqlite'
        self.j=Journal(self.path)
        self.p=dict(schema=SCHEMA, source='synthetic', career='c', player='12|2005-01-01', slot='2027', season='2026', branch='original', checkpoint='a'*64, date='2027-06-30', build='synthetic', policy='r3-pa-preview/1', preview_mode='combined_draft_preview', input='b'*64, ca=100, before=120, target=125, draws=dict(base=.1, streak=.2, softcap=.3), history_before=dict(baseline=120, streak=0, cumulative=0, last_settlement=''), history_after=dict(baseline=120, streak=1, cumulative=5, last_settlement='2027-06-30'))
        self.h=self.j.plan(self.p)
        self.actual=dict(self.p, pa=120)
    def tearDown(self):
        self.j.db.close()
        self.tmp.cleanup()
    def proof(self, h=None, p=None):
        p=p or self.p
        return dict(source='synthetic', id=h or self.h, branch=p['branch'], before_checkpoint=p['checkpoint'], saved_checkpoint='f'*64, reloaded_checkpoint='f'*64, reloaded_ca=p['ca'], reloaded_pa=p['target'])
    def readback(self):
        self.j.mark(self.h, self.actual, 'intent')
        self.actual['pa']=125
        self.j.mark(self.h, self.actual, 'readback')
    def reopen(self):
        self.j.db.close()
        self.j=Journal(self.path)
    def test_idempotent_restart(self):
        self.assertEqual(self.j.action(self.h, self.actual), 'same_plan')
        self.j.mark(self.h, self.actual, 'intent')
        self.reopen()
        self.assertEqual(self.j.action(self.h, self.actual), 'same_plan')
        self.actual['pa']=125
        self.reopen()
        self.assertEqual(self.j.action(self.h, self.actual), 'reconcile')
        self.j.mark(self.h, self.actual, 'readback')
        self.reopen()
        self.assertTrue(self.j.finalize(self.h, self.actual, self.proof()))
        self.reopen()
        self.assertFalse(self.j.finalize(self.h, self.actual, self.proof()))
        self.assertEqual(self.j.action(self.h, self.actual), 'done')
        self.assertEqual(self.j.db.execute('SELECT COUNT(*) FROM projections').fetchone()[0], 1)
    def test_atomic_failure(self):
        self.readback()
        self.j.db.executescript("CREATE TRIGGER fail_save BEFORE INSERT ON events WHEN NEW.stage='save' BEGIN SELECT RAISE(ABORT,'synthetic_failure'); END;")
        self.assertRaises(sqlite3.IntegrityError, self.j.finalize, self.h, self.actual, self.proof())
        self.assertEqual(self.j.db.execute('SELECT COUNT(*) FROM projections').fetchone()[0], 0)
        self.assertEqual(self.j.action(self.h, self.actual), 'reconcile')
        self.j.db.execute('DROP TRIGGER fail_save')
        self.assertTrue(self.j.finalize(self.h, self.actual, self.proof()))
    def test_invalid_transition(self):
        self.assertRaises(ValueError, self.j.mark, self.h, self.actual, 'readback')
        self.assertRaises(ValueError, self.j.mark, self.h, self.actual, 'save')
        self.j.mark(self.h, self.actual, 'intent')
        self.actual['pa']=125
        self.assertRaises(ValueError, self.j.finalize, self.h, self.actual, self.proof())
    def test_missing_projection(self):
        self.readback()
        self.j.finalize(self.h, self.actual, self.proof())
        self.j.db.execute('DELETE FROM projections')
        self.j.db.commit()
        self.assertEqual(self.j.action(self.h, self.actual), 'needs_recovery')
    def test_bad_save_proof(self):
        self.readback()
        self.assertRaises(ValueError, self.j.finalize, self.h, self.actual, dict(self.proof(), reloaded_checkpoint='e'*64))
        self.assertRaises(ValueError, self.j.finalize, self.h, self.actual, dict(self.proof(), reloaded_pa=124))
    def test_duplicate_pending(self):
        self.assertEqual(self.j.plan(self.p), self.h)
        p=copy.deepcopy(self.p)
        p['draws']['base']=.2
        self.assertRaisesRegex(ValueError, 'duplicate', self.j.plan, p)
        p=copy.deepcopy(self.p)
        p.update(slot='2028', season='2027', date='2028-06-30')
        p['history_after']['last_settlement']=p['date']
        self.assertRaisesRegex(ValueError, 'pending_plan', self.j.plan, p)
    def test_12_month_and_history(self):
        self.readback()
        self.j.finalize(self.h, self.actual, self.proof())
        p=copy.deepcopy(self.p)
        p.update(slot='2028', season='2027', date='2028-06-29', before=125, target=128)
        p['history_before']=self.p['history_after'].copy()
        p['history_after']=dict(baseline=120, streak=2, cumulative=8, last_settlement=p['date'])
        self.assertRaisesRegex(ValueError, '12_month_guard', self.j.plan, p)
        p['date']='2028-06-30'
        p['history_after']['last_settlement']=p['date']
        h=self.j.plan(p)
        a=dict(p, pa=125)
        self.j.mark(h, a, 'intent')
        a['pa']=128
        self.j.mark(h, a, 'readback')
        self.assertTrue(self.j.finalize(h, a, self.proof(h, p)))
        self.assertEqual(self.j.db.execute('SELECT COUNT(*) FROM projections').fetchone()[0], 2)
    def test_hold(self):
        p=copy.deepcopy(self.p)
        p.update(player='13|2005-01-01', target=120, preview_mode='hold_preview', draws=dict(base=None, streak=None, softcap=None))
        p['history_after']['cumulative']=0
        h=self.j.plan(p)
        a=dict(p, pa=120)
        self.j.mark(h, a, 'intent')
        self.j.mark(h, a, 'readback')
        self.assertTrue(self.j.finalize(h, a, self.proof(h, p)))
        self.assertEqual(self.j.action(h, a), 'done')
    def test_rollback_review(self):
        self.readback()
        self.j.finalize(self.h, self.actual, self.proof())
        a=dict(self.actual, branch='new', pa=120)
        proof=dict(source='synthetic', id=self.h, old_branch='original', new_branch='new', before_checkpoint='a'*64)
        r=self.j.rollback_candidate(self.h, a, proof)
        self.assertEqual(r['draws'], self.p['draws'])
        self.assertFalse(r['settlement_allowed'])
        self.assertIsNone(self.j.rollback_candidate(self.h, dict(a, ca=101), proof))
        self.assertEqual(self.j.db.execute('SELECT COUNT(*) FROM plans').fetchone()[0], 1)
    def test_batch_mismatch(self):
        x=self.j.batch_review([(self.h, self.actual), (self.h, dict(self.actual, pa=123))])
        self.assertEqual(x['actions'], ['needs_recovery', 'needs_recovery'])
        self.assertFalse(x['settlement_allowed'])
    def test_corrupt_payload(self):
        self.j.db.execute("UPDATE plans SET payload='{}'")
        self.j.db.commit()
        self.assertEqual(self.j.action(self.h, self.actual), 'needs_recovery')
    def test_source_and_type(self):
        self.assertRaises(ValueError, self.j.plan, dict(self.p, source='fm'))
        self.assertRaises(ValueError, self.j.plan, dict(self.p, ca=True))
    def test_early_target_and_dob(self):
        self.assertEqual(self.j.action(self.h, dict(self.actual, pa=125)), 'needs_recovery')
        self.assertEqual(self.j.action(self.h, dict(self.actual, player='12|2006-01-01')), 'needs_recovery')
    def test_noncanonical_uid_rejected(self):
        for uid in ('012', '00012', '１２', '0', '4294967296'):
            with self.subTest(uid=uid):
                p=dict(self.p, player=uid+'|2005-01-01')
                self.assertRaisesRegex(ValueError, 'plan_identity', self.j.plan, p)
        self.assertEqual(self.j.db.execute('SELECT COUNT(*) FROM plans').fetchone()[0], 1)
        self.assertEqual(self.j.plan(self.p), self.h)

    def test_legacy_uid_alias_fails_closed(self):
        from journal import digest, encode
        p=dict(self.p, player='012|2005-01-01')
        self.j.db.execute("INSERT INTO plans VALUES(?,?,?,?,?,?)",
                          (digest(p), encode(p), p['career'], p['player'], p['slot'], p['season']))
        self.j.db.commit()
        self.reopen()
        self.assertRaisesRegex(ValueError, 'journal_corrupt', self.j.plan, self.p)
        self.assertEqual(self.j.action(self.h, self.actual), 'needs_recovery')
        self.assertEqual(self.j.action(digest(p), dict(p, pa=120)), 'needs_recovery')

    def test_wrong_history_rejected_before_plan_insert(self):
        self.readback()
        self.j.finalize(self.h, self.actual, self.proof())
        p=copy.deepcopy(self.p)
        p.update(slot='2028', season='2027', date='2028-06-30', before=125, target=128)
        p['history_before']=dict(baseline=120, streak=99, cumulative=5, last_settlement='2027-06-30')
        p['history_after']=dict(baseline=120, streak=100, cumulative=8, last_settlement=p['date'])
        self.assertRaisesRegex(ValueError, 'history_conflict', self.j.plan, p)
        self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM plans").fetchone()[0], 1)
        self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM events").fetchone()[0], 3)
        self.reopen()
        p['history_before']=self.p['history_after'].copy()
        p['history_after']['streak']=2
        h=self.j.plan(p)
        a=dict(p, pa=125)
        self.j.mark(h, a, 'intent')
        a['pa']=128
        self.j.mark(h, a, 'readback')
        self.assertTrue(self.j.finalize(h, a, self.proof(h, p)))
        self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM projections").fetchone()[0], 2)

    def test_all_index_identity_columns_fail_closed(self):
        for column, value in (("player", "13|2005-01-01"), ("career", "other"),
                              ("slot", "2028"), ("season", "2027"), ("id", "f"*64)):
            with self.subTest(column=column):
                self.j.db.execute(f"UPDATE plans SET {column}=?", (value,))
                self.j.db.commit()
                self.reopen()
                self.assertEqual(self.j.open_status, "needs_recovery")
                self.assertEqual(self.j.integrity_status(), "needs_recovery")
                candidate = copy.deepcopy(self.p)
                candidate["draws"]["base"] = .9
                self.assertRaisesRegex(ValueError, "journal_corrupt", self.j.plan, candidate)
                self.assertEqual(self.j.action(self.h, self.actual), "needs_recovery")
                self.assertRaises(ValueError, self.j.mark, self.h, self.actual, "intent")
                self.assertRaises(ValueError, self.j.finalize, self.h, self.actual, self.proof())
                self.assertIsNone(self.j.rollback_candidate(self.h, self.actual, self.proof()))
                self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM plans").fetchone()[0], 1)
                self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM events").fetchone()[0], 0)
                # Restore only the test fixture for the next independent case.
                original = self.h if column == "id" else self.p[column]
                self.j.db.execute(f"UPDATE plans SET {column}=?", (original,))
                self.j.db.commit()
                self.assertEqual(self.j.integrity_status(), "consistent")

    def test_corrupt_completed_identity_blocks_unrelated_career(self):
        self.readback()
        self.j.finalize(self.h, self.actual, self.proof())
        self.j.db.execute("UPDATE plans SET career='wrong'")
        self.j.db.commit()
        other = copy.deepcopy(self.p)
        other["career"] = "unrelated"
        self.assertRaisesRegex(ValueError, "journal_corrupt", self.j.plan, other)
        self.assertEqual(self.j.batch_review([(self.h, self.actual)])["actions"], ["needs_recovery"])
        self.assertEqual(self.j.db.execute("SELECT COUNT(*) FROM projections").fetchone()[0], 1)

if __name__ == '__main__':
    unittest.main(verbosity=2)
