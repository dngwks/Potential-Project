"""Read the existing fmsave public model. No parser internals or game APIs."""
from collections import Counter, defaultdict
import warnings

VERSION = "fmsave/0.18.0"
SEASON_FIELDS = ("starts", "substitute_appearances", "minutes", "goals", "assists",
                 "average_rating", "expected_goals", "expected_assists", "passes_attempted",
                 "passes_completed")
MATCH_FIELDS = ("minutes", "goals", "assists", "rating", "passes_attempted", "passes_completed",
                "entered_at_minute", "left_at_minute")


def fields(row, names):
    return {name: getattr(row, name, None) for name in names}


def extract(path, scope):
    import fmsave
    if fmsave.__version__ != "0.18.0":
        raise ValueError("unsupported_parser_version")

    with warnings.catch_warnings(record=True) as caught:
        warnings.simplefilter("always")
        with fmsave.open(path, strict=True) as save:
            snapshot = collect(save, scope)
        snapshot["warnings"] = sorted({str(item.message) for item in caught})
    return snapshot


def collect_team_reports(save, scope, fixtures):
    # Public parser model only. This evidence describes team reports, never actual
    # player position or time. Keep it beside existing snapshot fields.
    report_fixtures = defaultdict(list)
    for f in fixtures:
        if f["played"] and f["date"]:
            report_fixtures[(f["date"], f["kickoff"], f["home"], f["away"])].append(f)
    team_reports = []
    try:
        report_rows = list(save.team_match_stats())
    except Exception as exc:
        # Optional diagnostic channel; preserve prior snapshot compatibility.
        return [], {"status": "unavailable", "error": type(exc).__name__}
    for row in report_rows:
        if row.competition_id != scope["competition"] or not scope["start"] <= str(row.date) <= scope["end"]:
            continue
        candidates = report_fixtures[(str(row.date), str(row.kick_off_time), row.home_team_id, row.away_team_id)]
        names = ("detailed_report", "shots", "shots_on_target", "passes_attempted", "passes_completed",
                 "progressive_passes", "expected_goals", "non_penalty_expected_goals",
                 "possession_percent", "ball_distribution_percent")
        team_reports.append({"fixture": candidates[0] if len(candidates)==1 else None,
                             "team": row.team_id, "facts": fields(row,names)})

    return team_reports, {"status": "available"}


def collect(save, scope):
    competition, year = scope["competition"], scope["year"]
    classifications = {**{stage: "regular" for stage in scope["regular"]},
                       **{stage: "playoff" for stage in scope["playoff"]}}
    fixtures = []
    roster_teams = set()
    all_fixtures = list(save.fixtures())
    observed_years = Counter(str(f.season_start_year) for f in all_fixtures if f.competition_id == competition)
    for f in all_fixtures:
        if f.competition_id != competition or f.season_start_year != year:
            continue
        stage = classifications.get(f.stage_id, "unclassified")
        row = {"year": year, "competition": competition, "stage": f.stage_id, "scope": stage,
               "round_index": f.round_index, "date": str(f.date) if f.date else None,
               "kickoff": str(f.kick_off_time) if f.kick_off_time else None,
               "home": f.home_team_id, "away": f.away_team_id,
               "neutral": f.is_neutral_venue, "played": f.played,
               "score": [f.home_goals, f.away_goals]}
        fixtures.append(row)
        if stage == "regular":
            roster_teams.update((f.home_team_id, f.away_team_id))
    if not roster_teams:
        raise ValueError("regular_fixture_scope_unavailable")

    players = list(save.players())
    uid_counts = Counter(p.uid for p in players)
    db_counts = Counter(p.unique_id for p in players if p.unique_id)
    people = {}
    for p in players:
        if (uid_counts[p.uid] == 1 and p.unique_id and db_counts[p.unique_id] == 1
                and p.birth_date):
            people[p.uid] = (p.unique_id, str(p.birth_date))

    season = []
    historical_teams = defaultdict(set)
    relevant = set()
    for source, rows in (("current", save.player_season_stats()), ("history", save.player_season_history())):
        for r in rows:
            if r.kind != "league" or r.team_id not in roster_teams:
                continue
            ref = getattr(r, "competition_reference", None)
            if source == "history" and r.season_year != year:
                continue
            # Current rows carry no verified season-instance or competition-stage attribution.
            if source == "history" and ref == competition and r.player_uid in people:
                historical_teams[r.player_uid].add(r.team_id)
            relevant.add(r.player_uid)
            season.append({"source": source, "internal_uid": r.player_uid, "person": people.get(r.player_uid),
                           "team": r.team_id, "competition_reference": ref,
                           "season_year": getattr(r, "season_year", None),
                           "scope_status": "regular_range_unverified", "metrics": fields(r, SEASON_FIELDS),
                           "xgp_unverified": getattr(r, "expected_goals_prevented", None)})

    fixtures_by_day = defaultdict(list)
    for f in fixtures:
        if f["played"] and f["date"]:
            for team in (f["home"], f["away"]):
                fixtures_by_day[(f["date"], team)].append(f)
    matches = []
    for m in save.player_match_stats():
        if m.competition_id != competition or not scope["start"] <= str(m.date) <= scope["end"]:
            continue
        relevant.add(m.player_uid)
        candidates = fixtures_by_day[(str(m.date), m.opponent_team_id)]
        matches.append({"internal_uid": m.player_uid, "person": people.get(m.player_uid),
                        "date": str(m.date), "opponent": m.opponent_team_id,
                        "candidate_count": len(candidates), "fixture": candidates[0] if len(candidates) == 1 else None,
                        "season_teams": sorted(historical_teams[m.player_uid]),
                        "position_slot": str(m.position) if m.position is not None else None,
                        "has_stats": m.has_stats, "stats_in_range": m.stats_in_range,
                        "metrics": fields(m, MATCH_FIELDS)})

    team_reports, team_report_status = collect_team_reports(save, scope, fixtures)

    player_rows = []
    roster_ca = defaultdict(list)
    roster_counts = Counter()
    for p in players:
        if p.team_id in roster_teams:
            roster_counts[p.team_id] += 1
            if p.uid in people and p.ability and 1 <= p.ability.current <= 200:
                roster_ca[p.team_id].append(p.ability.current)
        if p.team_id in roster_teams or p.uid in relevant:
            player_rows.append({"internal_uid": p.uid, "person": people.get(p.uid),
                                **fields(p, ("team_id", "club_uid", "on_loan", "contract_club_uid",
                                             "loan_parent_club_uid", "loan_start", "loan_end", "club_join_date")),
                                "ca": getattr(p.ability, "current", None),
                                "pa": getattr(p.ability, "potential", None),
                                "pa_range_code": getattr(p.ability, "potential_range_code", None),
                                "professionalism": getattr(p.personality, "professionalism", None),
                                "attribute_status": "parser_observed_unverified"})
    club_rows = []
    for club in save.clubs():
        for team in club.teams:
            if team.team_id in roster_teams:
                ca = roster_ca[team.team_id]
                club_rows.append({"team": team.team_id, "club_uid": club.uid, "club_db_uid": club.unique_id,
                                  "reputation": club.reputation, "ca_count": len(ca),
                                  "roster_count": roster_counts[team.team_id],
                                  "mean_ca": sum(ca) / len(ca) if ca else None,
                                  "roster_rule": "same_team_current_player_unique_identity_ca_1_to_200",
                                  "attribute_status": "parser_observed_unverified"})
    return {"date": str(save.info.game_date), "build": str(save.info.build), "parser": VERSION,
            "players": player_rows, "clubs": club_rows, "fixtures": fixtures, "matches": matches,
            "season_rows": season, "team_reports": team_reports, "team_report_status": team_report_status, "fixture_year_observations": dict(observed_years)}
