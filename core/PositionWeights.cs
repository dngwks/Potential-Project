using System;
using System.Collections.Generic;
using System.Linq;

namespace PotentialProject.Core
{
    internal sealed record Area(string Name, int Base, int Core, IReadOnlyDictionary<string, int> Weights);

    internal static class PositionWeights
    {
        public static readonly IReadOnlyDictionary<Position, Area[]> Tables = new Dictionary<Position, Area[]>
        {
            [Position.GK] = new[] {
                Row("save",55,70,"xgp90:50 xgp_per_shot:30 save_rate:20"),
                Row("distribution",20,0,"progressive_pass:35 long_pass_rate:30 pass_rate:25 pass_volume:10"),
                Row("space",15,20,"cross_aerial:40 sweeper_action:35 interception_recovery:25"),
                Row("stability",10,10,"goal_error:45 shot_error:25 risky_loss:20 foul_card_pk:10") },
            [Position.CB] = new[] {
                Row("defence",35,45,"tackles:20 tackle_rate:15 interception:25 recovery:15 block:15 clearance:10"),
                Row("aerial",25,30,"aerial_rate:55 aerial_wins:35 key_header_rate:10"),
                Row("distribution",25,0,"progressive_pass:40 pass_rate:25 long_pass_rate:20 dribbles:10 pass_volume:5"),
                Row("stability",15,25,"goal_error:40 shot_error:25 risky_loss:20 foul_card_pk:15") },
            [Position.FB_WB] = new[] {
                Row("defence",35,50,"tackles:25 tackle_rate:20 interception:20 recovery:15 block:10 aerial_wins:5 clearance:5"),
                Row("distribution",25,25,"progressive_pass:45 pass_rate:30 long_pass_rate:15 pass_volume:10"),
                Row("creation",20,15,"xa:35 op_key_pass:25 big_chance:15 op_cross:10 cross_rate:10 assists:5"),
                Row("dribble",10,0,"dribbles:50 dribble_rate:25 carry:20 fouls_won:5"),
                Row("stability",10,10,"adjusted_loss:40 goal_error:25 shot_error:20 foul_card_pk:15") },
            [Position.DM] = new[] {
                Row("defence",35,40,"recovery:25 interception:20 tackles:15 tackle_rate:15 pressure:10 pressure_rate:5 block:5 aerial_wins:5"),
                Row("distribution",30,35,"progressive_pass:40 long_pass_rate:25 pass_volume:15 carry:15 dribbles:5"),
                Row("retention",25,25,"risk_pass:35 adjusted_loss:35 goal_error:15 shot_error:10 foul_card_pk:5"),
                Row("creation",10,0,"xa:40 op_key_pass:35 big_chance:20 assists:5") },
            [Position.CM] = new[] {
                Row("distribution",30,35,"progressive_pass:35 long_pass_rate:20 pass_volume:15 carry:20 dribbles:10"),
                Row("creation",25,25,"xa:40 op_key_pass:30 big_chance:20 assists:10"),
                Row("defence",20,20,"recovery:25 interception:15 tackles:15 tackle_rate:10 pressure:20 pressure_rate:10 block_aerial:5"),
                Row("retention",20,20,"risk_pass:40 adjusted_loss:40 goal_error:10 shot_error:5 foul_card:5"),
                Row("scoring",5,0,"npxg:45 npg:40 finishing:15") },
            [Position.AMC] = new[] {
                Row("creation",40,45,"op_xa:40 op_key_pass:30 big_chance:20 op_assists:10"),
                Row("scoring",25,25,"npxg:40 npg:40 finishing:15 np_shot_on_rate:5"),
                Row("distribution",20,20,"progressive_pass:35 dribbles:25 carry:25 dribble_rate:10 fouls_won:5"),
                Row("retention",10,10,"risk_pass:45 adjusted_loss:45 pass_volume:10"),
                Row("defence",5,0,"pressure:40 pressure_rate:20 recovery:25 tackle_interception:15") },
            [Position.WG] = new[] {
                Row("creation",35,35,"op_xa:35 op_key_pass:25 big_chance:15 op_cross:10 cross_rate:5 op_assists:10"),
                Row("scoring",30,30,"npxg:40 npg:40 finishing:15 np_shot_on_rate:5"),
                Row("dribble",25,30,"dribbles:35 dribble_rate:20 carry:25 progressive_pass:15 fouls_won:5"),
                Row("retention",5,5,"adjusted_loss:55 risk_pass:35 pass_volume:10"),
                Row("defence",5,0,"pressure:35 pressure_rate:15 recovery:25 tackles:15 interception:10") },
            [Position.ST] = new[] {
                Row("scoring",50,60,"npg:40 npxg:35 finishing:20 np_shot_on_rate:5"),
                Row("link",25,30,"op_xa:25 op_key_pass:20 adjusted_loss:20 risk_pass:15 big_chance:10 progressive_pass:5 op_assists:5"),
                Row("aerial",15,10,"aerial_rate:45 aerial_wins:40 key_header_rate:15"),
                Row("defence",10,0,"pressure:40 pressure_rate:25 recovery:20 tackles:10 interception:5") }
        };

        private static Area Row(string name, int basis, int core, string weights) =>
            new Area(name, basis, core, weights.Split(' ').Select(pair => pair.Split(':'))
                .ToDictionary(pair => pair[0], pair => int.Parse(pair[1], System.Globalization.CultureInfo.InvariantCulture)));
    }
}
