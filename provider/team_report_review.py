"""Diagnostic team-report index derived from the existing capture rows."""
from collections import Counter, defaultdict
import json
def review_team_reports(captures, fixtures, fixture_conflicts, fixture_key):
    merged={}
    conflicts=set()
    quarantine=[]
    for sha, day, snapshot in captures:
        active=Counter(fixture_key(fixture) for fixture in snapshot['fixtures'] if fixture['played'])
        canonical={fixture_key(fixture):fixture for fixture in snapshot["fixtures"] if active[fixture_key(fixture)] == 1 and fixture["played"]}
        local=set()
        for row_index, report in enumerate(snapshot.get('team_reports', [])):
            match_key=fixture_key(report.get('fixture'))
            team=report['team']
            if not match_key or active[match_key] != 1 or match_key not in fixtures or match_key in fixture_conflicts or team not in (match_key[-2], match_key[-1]):
                quarantine.append(dict(sha=sha, index=row_index, reason='team_report_scope_unverified'))
                continue
            if any(report["fixture"].get(field) != canonical[match_key].get(field) for field in ("score", "neutral", "played")):
                conflicts.add(match_key)
                continue
            report_key=match_key, team
            if report_key in local:
                conflicts.add(match_key)
                continue
            local.add(report_key)
            facts=report['facts']
            if report_key not in merged:
                merged[report_key]=dict(facts=facts, sources=set())
            elif merged[report_key]['facts'] != facts:
                conflicts.add(match_key)
            merged[report_key]['sources'].add(sha)
    sides=defaultdict(set)
    for match_key, team_id in merged:
        if match_key not in conflicts:
            sides[match_key].add(team_id)
    complete={match_key for match_key, team_id in sides.items() if team_id == set(match_key[-2:])}
    return dict(usage='diagnostic_only', source_status='source_unverified', settlement_allowed=False,
                unique_sides=sum(match_key not in conflicts for match_key, team_id in merged), complete_fixtures=len(complete),
                conflicting_fixtures=sorted(conflicts, key=lambda x:json.dumps(x, default=str)), quarantine=quarantine,
                rows=[dict(fixture_key=match_key, team=team_id, facts=entry['facts'], source_hashes=sorted(entry['sources']))
                      for (match_key, team_id), entry in sorted(merged.items(), key=lambda x:json.dumps(x[0], default=str)) if match_key not in conflicts])
