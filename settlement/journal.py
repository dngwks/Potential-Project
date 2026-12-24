"""Synthetic settlement journal. No FM adapter or write authority."""
from datetime import date
import calendar, hashlib, json, math, re, sqlite3
from pathlib import Path
SCHEMA="potentialproject.settlement.synthetic-plan/1"
def encode(x):
    return json.dumps(x, sort_keys=True, separators=(",", ":"), allow_nan=False)
def digest(x):
    return hashlib.sha256(encode(x).encode()).hexdigest()
def hexhash(x):
    return isinstance(x, str) and re.fullmatch(r"[0-9a-fA-F]{64}", x) is not None
def valid_date(x):
    return isinstance(x, str) and date.fromisoformat(x).isoformat() == x
def valid_history(x):
    return (isinstance(x, dict) and set(x) == {"baseline", "streak", "cumulative", "last_settlement"}
            and all(type(x[k]) is int and x[k] >= 0 for k in ("baseline", "streak", "cumulative"))
            and (x["last_settlement"] == "" or valid_date(x["last_settlement"])))
def valid_player_key(key):
    if not isinstance(key, str):
        return False
    parts=key.split("|")
    if len(parts) != 2:
        return False
    uid, dob=parts
    return re.fullmatch(r"[1-9][0-9]{0,9}", uid) is not None and int(uid) < 2**32 and valid_date(dob)

def validate_plan(p):
    if p.get("schema") != SCHEMA or p.get("source") != "synthetic":
        raise ValueError("synthetic_only")
    required=("career", "player", "slot", "season", "branch", "checkpoint", "date", "build", "policy", "input")
    if any(not isinstance(p.get(k), str) or not p[k] for k in required):
        raise ValueError("plan_identity")
    if not valid_player_key(p["player"]) or not valid_date(p["date"]):
        raise ValueError("plan_identity")
    if not hexhash(p["checkpoint"]) or not hexhash(p["input"]):
        raise ValueError("plan_fingerprint")
    if any(type(p.get(k)) is not int for k in ("ca", "before", "target")) or not 1 <= p["ca"] <= p["before"] <= p["target"] <= 200:
        raise ValueError("plan_pa")
    draws=p.get("draws")
    if not isinstance(draws, dict) or set(draws) != {"base", "streak", "softcap"}:
        raise ValueError("plan_draws")
    mode=p.get("preview_mode")
    required={"base_only_preview":{"base"}, "combined_draft_preview":{"base", "streak", "softcap"}, "hold_preview":set()}.get(mode)
    if required is None or set(k for k, v in draws.items() if v is not None) != required:
        raise ValueError("plan_draws")
    if any(type(draws[k]) not in (int, float) or not math.isfinite(draws[k]) or not 0 <= draws[k] < 1 for k in required):
        raise ValueError("plan_draws")
    if mode == "hold_preview" and p["before"] != p["target"]:
        raise ValueError("hold_target")
    b, a=p.get("history_before"), p.get("history_after")
    if not valid_history(b) or not valid_history(a):
        raise ValueError("plan_history")
    if a["baseline"] != b["baseline"] or a["last_settlement"] != p["date"] or a["cumulative"]-b["cumulative"] != p["target"]-p["before"]:
        raise ValueError("plan_history")
def next_year(s):
    d=date.fromisoformat(s)
    return d.replace(year=d.year+1, day=min(d.day, calendar.monthrange(d.year+1, d.month)[1]))
class Journal:
    def __init__(self, path):
        if Path(path).suffix.lower() != ".sqlite":
            raise ValueError("journal_must_be_sqlite")
        self.db=sqlite3.connect(path, timeout=60)
        self.db.execute("PRAGMA foreign_keys=ON")
        self.db.execute("PRAGMA synchronous=FULL")
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS plans(id TEXT PRIMARY KEY,payload TEXT NOT NULL,career TEXT NOT NULL,player TEXT NOT NULL,slot TEXT NOT NULL,season TEXT NOT NULL,
          UNIQUE(career,player,slot),UNIQUE(career,player,season));
        CREATE TABLE IF NOT EXISTS events(id TEXT NOT NULL,stage TEXT NOT NULL, PRIMARY KEY(id,stage),FOREIGN KEY(id) REFERENCES plans(id));
        CREATE TABLE IF NOT EXISTS projections(id TEXT PRIMARY KEY,payload TEXT NOT NULL,proof TEXT NOT NULL,FOREIGN KEY(id) REFERENCES plans(id));
        """)
        self.open_status = self.integrity_status()

    @staticmethod
    def _decode_plan(row):
        if row is None:
            return None
        plan_id, payload, career, player, slot, season = row
        try:
            plan = json.loads(payload)
            validate_plan(plan)
            identity = (plan["career"], plan["player"], plan["slot"], plan["season"])
            if digest(plan) != plan_id or identity != (career, player, slot, season):
                return None
            return plan
        except (ValueError, TypeError, KeyError, AttributeError):
            return None

    def load(self, plan_id):
        row = self.db.execute(
            "SELECT id,payload,career,player,slot,season FROM plans WHERE id=?",
            (plan_id,)).fetchone()
        return self._decode_plan(row)

    def integrity_status(self):
        """Scan every plan before trusting any indexed identity or lineage."""
        if self.db.in_transaction:
            return self._integrity_status()
        with self.db:
            self.db.execute("BEGIN")
            return self._integrity_status()

    def _integrity_status(self):
        if self.db.execute("PRAGMA foreign_key_check").fetchone():
            return "needs_recovery"
        rows = self.db.execute("SELECT id,payload,career,player,slot,season FROM plans")
        for row in rows:
            plan = self._decode_plan(row)
            if plan is None or not self._journal_valid(row[0], plan):
                return "needs_recovery"
        return "consistent"

    def _stages(self, h):
        return {r[0] for r in self.db.execute("SELECT stage FROM events WHERE id=?", (h,))}
    def _projection(self, h):
        return self.db.execute("SELECT payload,proof FROM projections WHERE id=?", (h,)).fetchone()
    def _proof_valid(self, h, proof, p):
        return (isinstance(proof, dict) and set(proof) == {"source", "id", "branch", "before_checkpoint", "saved_checkpoint", "reloaded_checkpoint", "reloaded_ca", "reloaded_pa"}
                and proof["source"] == "synthetic" and proof["id"] == h and proof["branch"] == p["branch"]
                and proof["before_checkpoint"] == p["checkpoint"] and hexhash(proof["saved_checkpoint"])
                and proof["saved_checkpoint"] == proof["reloaded_checkpoint"] and proof["saved_checkpoint"] != p["checkpoint"]
                and type(proof["reloaded_ca"]) is int and proof["reloaded_ca"] == p["ca"]
                and type(proof["reloaded_pa"]) is int and proof["reloaded_pa"] == p["target"])
    def _journal_valid(self, h, p):
        s=self._stages(h)
        projection=self._projection(h)
        if s not in (set(), {"intent"}, {"intent", "readback"}, {"intent", "readback", "save"}):
            return False
        if ("save" in s) != (projection is not None):
            return False
        if projection:
            try:
                return json.loads(projection[0]) == p["history_after"] and self._proof_valid(h, json.loads(projection[1]), p)
            except (ValueError, TypeError, KeyError):
                return False
        return True
    def plan(self, p):
        validate_plan(p)
        h=digest(p)
        with self.db:
            self.db.execute("BEGIN IMMEDIATE")
            if self._integrity_status() != "consistent":
                raise ValueError("journal_corrupt")
            if self.load(h):
                if not self._journal_valid(h, p):
                    raise ValueError("journal_corrupt")
                return h
            if p["history_before"]["last_settlement"] and date.fromisoformat(p["date"]) < next_year(p["history_before"]["last_settlement"]):
                raise ValueError("12_month_guard")
            latest=None
            for (old_id,) in self.db.execute("SELECT id FROM plans WHERE career=? AND player=?", (p["career"], p["player"])):
                old=self.load(old_id)
                if old is None or not self._journal_valid(old_id, old):
                    raise ValueError("journal_corrupt")
                if old["slot"] == p["slot"] or old["season"] == p["season"]:
                    raise ValueError("duplicate_slot_or_season")
                if old["branch"] != p["branch"]:
                    raise ValueError("branch_review_required")
                if "save" not in self._stages(old_id):
                    raise ValueError("pending_plan")
                if date.fromisoformat(p["date"]) < next_year(old["date"]):
                    raise ValueError("12_month_guard")
                if latest is None or old["date"] > latest["date"]:
                    latest=old
            if latest is not None and latest["history_after"] != p["history_before"]:
                raise ValueError("history_conflict")
            self.db.execute("INSERT INTO plans VALUES(?,?,?,?,?,?)", (h, encode(p), p["career"], p["player"], p["slot"], p["season"]))
        return h
    def _identity(self, p, actual):
        return all(actual.get(k) == p[k] for k in ("career", "player", "branch", "checkpoint", "date", "build", "ca", "input", "policy")) and type(actual.get("ca")) is int and type(actual.get("pa")) is int
    def action(self, h, actual):
        if self.db.in_transaction:
            return self._action(h, actual)
        with self.db:
            self.db.execute("BEGIN")
            return self._action(h, actual)

    def _action(self, h, actual):
        if self._integrity_status() != "consistent":
            return "needs_recovery"
        p=self.load(h)
        if not p or not self._identity(p, actual) or not self._journal_valid(h, p):
            return "needs_recovery"
        stages=self._stages(h)
        pa=actual["pa"]
        if pa == p["before"] == p["target"]:
            return "hold" if "readback" not in stages else ("done" if "save" in stages else "reconcile")
        if pa == p["target"] and "intent" in stages:
            return "done" if "save" in stages else "reconcile"
        if pa == p["before"] and "readback" not in stages:
            return "same_plan"
        return "needs_recovery"
    def mark(self, h, actual, stage):
        with self.db:
            self.db.execute("BEGIN IMMEDIATE")
            action=self.action(h, actual)
            allowed={"intent":("same_plan", "hold"), "readback":("reconcile", "hold")}
            if stage not in allowed or action not in allowed[stage]:
                raise ValueError("invalid_transition")
            if stage == "readback" and "intent" not in self._stages(h):
                raise ValueError("missing_intent")
            self.db.execute("INSERT OR IGNORE INTO events VALUES(?,?)", (h, stage))
    def finalize(self, h, actual, proof):
        with self.db:
            self.db.execute("BEGIN IMMEDIATE")
            if self._integrity_status() != "consistent":
                raise ValueError("journal_corrupt")
            p=self.load(h)
            if not p or not self._identity(p, actual) or not self._journal_valid(h, p):
                raise ValueError("identity_or_journal_conflict")
            if not self._proof_valid(h, proof, p) or actual["pa"] != p["target"]:
                raise ValueError("save_proof_invalid")
            old=self._projection(h)
            if old:
                if old != (encode(p["history_after"]), encode(proof)):
                    raise ValueError("projection_conflict")
                return False
            if self._stages(h) != {"intent", "readback"}:
                raise ValueError("readback_missing")
            # Compare with last completed validated projection in this branch.
            prior=[]
            for (oid,) in self.db.execute("SELECT id FROM plans WHERE career=? AND player=? AND id!=?", (p["career"], p["player"], h)):
                op=self.load(oid)
                if not op or not self._journal_valid(oid, op):
                    raise ValueError("journal_corrupt")
                if op["branch"] == p["branch"] and self._projection(oid):
                    prior.append(op)
            if prior and max(prior, key=lambda x:x["date"])["history_after"] != p["history_before"]:
                raise ValueError("history_conflict")
            self.db.execute("INSERT INTO projections VALUES(?,?,?)", (h, encode(p["history_after"]), encode(proof)))
            self.db.execute("INSERT INTO events VALUES(?,?)", (h, "save"))
        return True
    def batch_review(self, items):
        if self.db.in_transaction:
            return self._batch_review(items)
        with self.db:
            self.db.execute("BEGIN")
            return self._batch_review(items)

    def _batch_review(self, items):
        actions=[self.action(h, a) for h, a in items]
        if "needs_recovery" in actions:
            actions=["needs_recovery"]*len(actions)
        return {"actions":actions, "settlement_allowed":False}
    def rollback_candidate(self, h, actual, proof):
        if self.db.in_transaction:
            return self._rollback_candidate(h, actual, proof)
        with self.db:
            self.db.execute("BEGIN")
            return self._rollback_candidate(h, actual, proof)

    def _rollback_candidate(self, h, actual, proof):
        if self._integrity_status() != "consistent":
            return None
        p=self.load(h)
        if not p or not self._journal_valid(h, p) or self._stages(h) != {"intent", "readback", "save"}:
            return None
        if proof != {"source":"synthetic", "id":h, "old_branch":p["branch"], "new_branch":actual.get("branch"), "before_checkpoint":p["checkpoint"]}:
            return None
        if not actual.get("branch") or actual["branch"] == p["branch"] or actual.get("pa") != p["before"]:
            return None
        if not self._identity(p, dict(actual, branch=p["branch"])):
            return None
        return {"action":"same_plan_requires_review", "plan_id":h, "target":p["target"], "draws":p["draws"], "history_before":p["history_before"], "history_after":p["history_after"], "settlement_allowed":False}
