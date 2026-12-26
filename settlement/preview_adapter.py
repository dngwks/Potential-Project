"""Map an explicitly synthetic Core PA preview to the synthetic journal contract."""
from journal import SCHEMA, digest, validate_plan
def from_core_preview(bundle, checkpoint, season, settled_on, branch, history_before, history_after):
    if bundle.get("source") != "synthetic":
        raise ValueError("synthetic_only")
    scenario=bundle["scenario"]
    value=bundle["preview"]
    if value["SettlementAllowed"] is not False or value["PolicyVersion"] != "r3-pa-preview/1":
        raise ValueError("unchecked_preview")
    if value["Status"] not in ("hold_preview", "base_only_preview", "combined_draft_preview") or value["Candidate"] is None or value["Before"] != scenario["Pa"]:
        raise ValueError("deferred_preview")
    p=dict(schema=SCHEMA, source="synthetic", career=scenario["Career"],
           player=str(scenario["Player"]["Uid"])+"|"+scenario["Player"]["BirthDate"],
           slot=scenario["AnnualSlot"], season=season, branch=branch, checkpoint=checkpoint, date=settled_on, build="synthetic",
           policy=value["PolicyVersion"], preview_mode=value["Status"], input=digest(bundle), ca=scenario["Ca"],
           before=value["Before"], target=value["Candidate"],
           draws=dict(base=value["BaseDraw"], streak=value["StreakDraw"], softcap=value["SoftcapDraw"]),
           history_before=history_before, history_after=history_after)
    validate_plan(p)
    return p
