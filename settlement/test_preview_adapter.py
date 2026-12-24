import unittest, copy
from preview_adapter import from_core_preview
class PreviewAdapterTests(unittest.TestCase):
    def bundle(self, mode, draws, target):
        return dict(source="synthetic", scenario=dict(Career="test", Player=dict(Uid=42, BirthDate="2005-01-01"), Pa=120, Ca=90, AnnualSlot="2027"), preview=dict(Status=mode, Before=120, Candidate=target, BaseDraw=draws[0], StreakDraw=draws[1], SoftcapDraw=draws[2], PolicyVersion="r3-pa-preview/1", SettlementAllowed=False))
    def build(self, b, target):
        return from_core_preview(b, "a"*64, "2026", "2027-06-30", "branch", dict(baseline=120, streak=0, cumulative=0, last_settlement=""), dict(baseline=120, streak=0, cumulative=target-120, last_settlement="2027-06-30"))
    def test_nullable_draws(self):
        for mode, draws, target in [("hold_preview", (None, None, None), 120), ("base_only_preview", (.1, None, None), 121), ("combined_draft_preview", (.1, .2, .3), 122)]:
            p=self.build(self.bundle(mode, draws, target), target)
            self.assertEqual(tuple(p["draws"][k] for k in ("base", "streak", "softcap")), draws)
            self.assertEqual(p["target"], target)
    def test_deferred_and_forged(self):
        b=self.bundle("base_only_preview", (.1, None, None), 121)
        for changes in [dict(SettlementAllowed=True), dict(Status="eligibility_deferred"), dict(PolicyVersion="unknown"), dict(StreakDraw=.3), dict(Before=119)]:
            c=copy.deepcopy(b)
            c["preview"].update(changes)
            self.assertRaises(ValueError, self.build, c, 121)
        b["source"]="fm"
        self.assertRaises(ValueError, self.build, b, 121)
if __name__ == "__main__":
    unittest.main()
