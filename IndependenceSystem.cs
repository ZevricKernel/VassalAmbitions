using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    internal enum MovementGoal
    {
        Independence = 0,
        Crown = 1
    }

    /// <summary>A group of vassals working together against one kingdom: to leave it, or to take its throne.</summary>
    internal sealed class IndependenceMovement
    {
        public string LeaderClanId;
        public string KingdomId;
        public int StartDay;
        public int UltimatumDay;    // independence only; 0 = no ultimatum sent yet
        public MovementGoal Goal;
        public bool PlayerBacks;    // the player promised to stand with the leader
        public List<string> Members = new List<string>();
    }

    /// <summary>
    /// Phases 4 and 5 share this faction code. A discontented clan gathers like-minded clans.
    /// Independence: it sends an ultimatum and, if refused, leaves with its fiefs and founds a new kingdom at war with the old one.
    /// Crown: after a warning period it starts a civil war (see CivilWarSystem).
    /// </summary>
    internal sealed class IndependenceSystem
    {
        private const string HeaderV1 = "IN1";
        private const string HeaderV2 = "IN2";

        private readonly AmbitionBehavior _owner;
        private readonly List<IndependenceMovement> _movements = new List<IndependenceMovement>();
        private readonly Dictionary<string, int> _cooldowns = new Dictionary<string, int>(); // kingdom id -> day of last breakaway
        private readonly HashSet<string> _awaitingPlayer = new HashSet<string>();            // leader clan ids with an open prompt (not saved)

        public IndependenceSystem(AmbitionBehavior owner)
        {
            _owner = owner;
        }

        private static int Today()
        {
            return (int)CampaignTime.Now.ToDays;
        }

        private static AmbitionType AmbitionFor(MovementGoal goal)
        {
            return goal == MovementGoal.Crown ? AmbitionType.Crown : AmbitionType.Independence;
        }

        // ------------------------------------------------------------ saving

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append(HeaderV2);
            foreach (IndependenceMovement m in _movements)
            {
                sb.Append("\nM|").Append(m.LeaderClanId).Append('|').Append(m.KingdomId).Append('|')
                  .Append(m.StartDay.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.UltimatumDay.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append((int)m.Goal).Append('|')
                  .Append(m.PlayerBacks ? "1" : "0").Append('|')
                  .Append(string.Join(",", m.Members));
            }
            foreach (KeyValuePair<string, int> c in _cooldowns)
            {
                sb.Append("\nC|").Append(c.Key).Append('|').Append(c.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public void Deserialize(string blob)
        {
            _movements.Clear();
            _cooldowns.Clear();
            _awaitingPlayer.Clear();
            if (string.IsNullOrEmpty(blob)) return;

            string[] lines = blob.Split('\n');
            if (lines.Length == 0 || (lines[0] != HeaderV1 && lines[0] != HeaderV2)) return;

            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('|');
                int a, b;
                if (p[0] == "M" && p.Length == 6
                    && int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out a)
                    && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                {
                    // first-version line: independence only
                    var m = new IndependenceMovement { LeaderClanId = p[1], KingdomId = p[2], StartDay = a, UltimatumDay = b };
                    if (p[5].Length > 0) m.Members.AddRange(p[5].Split(','));
                    _movements.Add(m);
                }
                else if (p[0] == "M" && p.Length == 8
                    && int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out a)
                    && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                {
                    int goal;
                    if (!int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out goal)
                        || !Enum.IsDefined(typeof(MovementGoal), goal)) continue;
                    var m = new IndependenceMovement
                    {
                        LeaderClanId = p[1], KingdomId = p[2], StartDay = a, UltimatumDay = b,
                        Goal = (MovementGoal)goal, PlayerBacks = p[6] == "1"
                    };
                    if (p[7].Length > 0) m.Members.AddRange(p[7].Split(','));
                    _movements.Add(m);
                }
                else if (p[0] == "C" && p.Length == 3
                    && int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out a))
                {
                    _cooldowns[p[1]] = a;
                }
            }
        }

        // ------------------------------------------------------------ lookups

        private IndependenceMovement FindByLeader(string clanId)
        {
            return _movements.FirstOrDefault(m => m.LeaderClanId == clanId);
        }

        private IndependenceMovement FindByKingdom(string kingdomId)
        {
            return _movements.FirstOrDefault(m => m.KingdomId == kingdomId);
        }

        private bool IsInAnyMovement(string clanId)
        {
            return _movements.Any(m => m.LeaderClanId == clanId || m.Members.Contains(clanId));
        }

        internal static Kingdom GetKingdom(string id)
        {
            return Kingdom.All.FirstOrDefault(k => k.StringId == id);
        }

        private static int CountClans(Kingdom kingdom)
        {
            return kingdom.Clans.Count(c => !c.IsEliminated);
        }

        private bool OnCooldown(string kingdomId, int today)
        {
            int day;
            return _cooldowns.TryGetValue(kingdomId, out day) && today - day < AmbitionSettings.RebellionCooldownDays;
        }

        /// <summary>The player told this leader they would stand with them; remember it on the plot too.</summary>
        public void SetPlayerBacks(string leaderClanId)
        {
            IndependenceMovement m = FindByLeader(leaderClanId);
            if (m != null) m.PlayerBacks = true;
        }

        // ------------------------------------------------------------ weekly

        public void WeeklyUpdate()
        {
            int today = Today();
            Prune();
            StartMovements(today);

            foreach (IndependenceMovement m in _movements.ToList())
            {
                if (!_movements.Contains(m)) continue;
                Recruit(m);
                Escalate(m, today);
            }
        }

        /// <summary>Drops plots whose leader changed their mind, died, left, or whose kingdom changed.</summary>
        private void Prune()
        {
            foreach (IndependenceMovement m in _movements.ToList())
            {
                Clan leader = _owner.GetClan(m.LeaderClanId);
                ClanAmbitionRecord lr = _owner.GetRecord(m.LeaderClanId);

                bool dead = leader == null || lr == null || !AmbitionEvaluator.IsEligible(leader)
                    || leader.Kingdom.StringId != m.KingdomId
                    || (m.UltimatumDay == 0
                        && (lr.Ambition != AmbitionFor(m.Goal) || lr.Stage < AmbitionStage.OpenGrievance));

                if (dead)
                {
                    Disband(m);
                    continue;
                }

                m.Members.RemoveAll(id =>
                {
                    Clan c = _owner.GetClan(id);
                    return c == null || !AmbitionEvaluator.IsEligible(c) || c.Kingdom.StringId != m.KingdomId;
                });
            }
        }

        private void Disband(IndependenceMovement m)
        {
            _movements.Remove(m);
            _awaitingPlayer.Remove(m.LeaderClanId);

            Kingdom kingdom = GetKingdom(m.KingdomId);
            Clan leader = _owner.GetClan(m.LeaderClanId);
            if (leader != null && Notifier.PlayerCares(kingdom))
                Notifier.Say($"The plot led by {leader.Name} seems to have fizzled out.");
        }

        private void StartMovements(int today)
        {
            if (DiplomacyBridge.Active) return; // Diplomacy runs the plots and civil wars instead

            foreach (ClanAmbitionRecord r in _owner.Records.ToList())
            {
                if (_movements.Count >= AmbitionSettings.MaxActiveMovements) break;
                if (r.Stage < AmbitionStage.Plotting) continue;

                MovementGoal goal;
                if (r.Ambition == AmbitionType.Independence && AmbitionSettings.EnableIndependence != 0) goal = MovementGoal.Independence;
                else if (r.Ambition == AmbitionType.Crown && AmbitionSettings.EnableCivilWar != 0) goal = MovementGoal.Crown;
                else continue;

                Clan clan = _owner.GetClan(r.ClanId);
                if (clan == null || !AmbitionEvaluator.IsEligible(clan) || clan.Fiefs.Count < 1) continue;

                Kingdom kingdom = clan.Kingdom;
                if (FindByKingdom(kingdom.StringId) != null) continue;
                if (IsInAnyMovement(clan.StringId)) continue;
                if (Kingdom.All.Count >= AmbitionSettings.MaxKingdoms) continue;

                if (goal == MovementGoal.Independence)
                {
                    if (OnCooldown(kingdom.StringId, today)) continue;
                    if (CountClans(kingdom) < AmbitionSettings.MinKingdomClans) continue;
                }
                else
                {
                    if (AmbitionSettings.CivilWarsAgainstPlayerRuler == 0 && kingdom.RulingClan == Clan.PlayerClan) continue;
                    if (_owner.CivilWars.OnCooldown(kingdom.StringId, today)) continue;
                    if (CountClans(kingdom) < AmbitionSettings.CrownMinKingdomClans) continue;
                }

                _movements.Add(new IndependenceMovement
                {
                    LeaderClanId = clan.StringId,
                    KingdomId = kingdom.StringId,
                    StartDay = today,
                    Goal = goal,
                    PlayerBacks = r.PlayerBacked
                });
                _owner.Stats.Record("plot");

                if (Notifier.PlayerCares(kingdom))
                {
                    if (goal == MovementGoal.Independence)
                        Notifier.Warn($"Rumours: {clan.Leader.Name} of {clan.Name} is secretly sounding out other clans against {kingdom.Leader.Name}.");
                    else
                        Notifier.Warn($"Rumours: {clan.Leader.Name} of {clan.Name} is gathering backers for a claim on the throne.");
                }
            }
        }

        private void Recruit(IndependenceMovement m)
        {
            int cap = m.Goal == MovementGoal.Crown ? AmbitionSettings.CrownMaxBackers : AmbitionSettings.MaxMovementMembers;
            if (m.UltimatumDay > 0 || m.Members.Count >= cap) return;

            Clan leaderClan = _owner.GetClan(m.LeaderClanId);
            Kingdom kingdom = GetKingdom(m.KingdomId);
            if (leaderClan == null || kingdom == null) return;

            foreach (Clan candidate in kingdom.Clans.ToList())
            {
                if (m.Members.Count >= cap) break;
                if (candidate == leaderClan || !AmbitionEvaluator.IsEligible(candidate)) continue;
                if (IsInAnyMovement(candidate.StringId)) continue;

                ClanAmbitionRecord cr = _owner.GetRecord(candidate.StringId);
                if (cr == null) continue;

                if (m.Goal == MovementGoal.Independence)
                {
                    if (cr.Discontent < AmbitionSettings.RecruitMinDiscontent) continue;
                    if (cr.Ambition == AmbitionType.Content || cr.Ambition == AmbitionType.Crown) continue;
                    if (cr.Bond >= AmbitionSettings.LoyaltyNoPlotBond) continue; // loyal to the ruler: will not join a plot
                    if (leaderClan.Leader.GetRelation(candidate.Leader) < AmbitionSettings.RecruitMinRelation) continue;
                    if (MBRandom.RandomFloat >= AmbitionSettings.RecruitChance) continue;
                }
                else
                {
                    // Backing a claim is weighed by relations and by how strong the claim looks next to the ruling clan.
                    if (cr.Bond >= AmbitionSettings.LoyaltyNoPlotBond) continue; // loyal to the ruler: will not back a claim
                    float claimPower = AmbitionEvaluator.Power(leaderClan);
                    foreach (string id in m.Members)
                    {
                        Clan member = _owner.GetClan(id);
                        if (member != null) claimPower += AmbitionEvaluator.Power(member);
                    }
                    float ratio = claimPower / Math.Max(1f, AmbitionEvaluator.Power(kingdom.RulingClan));

                    if (AmbitionEvaluator.BackerScore(leaderClan, candidate, cr.Discontent, ratio, cr.Bond) < AmbitionSettings.CrownBackerThreshold) continue;
                    if (MBRandom.RandomFloat >= AmbitionSettings.CrownBackerChance) continue;
                }

                m.Members.Add(candidate.StringId);
                if (Notifier.PlayerCares(kingdom))
                    Notifier.Warn($"Rumours: {candidate.Leader.Name} of {candidate.Name} has been seen meeting with {leaderClan.Leader.Name}.");
            }
        }

        private void Escalate(IndependenceMovement m, int today)
        {
            if (m.UltimatumDay == 0)
            {
                ClanAmbitionRecord lr = _owner.GetRecord(m.LeaderClanId);
                int minDays = m.Goal == MovementGoal.Crown ? AmbitionSettings.CivilWarMinPlotDays : AmbitionSettings.MinPlotDays;
                if (lr == null || lr.Stage != AmbitionStage.Action || today - m.StartDay < minDays) return;

                if (m.Goal == MovementGoal.Independence) SendUltimatum(m, today, false);
                else LaunchCivilWar(m, false);
            }
            else if (!_awaitingPlayer.Contains(m.LeaderClanId) && today - m.UltimatumDay >= AmbitionSettings.UltimatumGraceDays)
            {
                // An ultimatum nobody answered (for example, left over from a reload) counts as refused.
                Resolve(m, false);
            }
        }

        private bool LaunchCivilWar(IndependenceMovement m, bool force)
        {
            if (!_owner.CivilWars.Launch(m, force)) return false;
            _movements.Remove(m);
            return true;
        }

        // ------------------------------------------------------------ ultimatum (independence)

        /// <summary>Returns false if it could not be sent now (another prompt is open, or the yearly cap is reached).</summary>
        private bool SendUltimatum(IndependenceMovement m, int today, bool force)
        {
            Clan leader = _owner.GetClan(m.LeaderClanId);
            if (leader == null || !AmbitionEvaluator.IsEligible(leader)) return false;
            if (!force && _owner.Stats.CountThisYear("secession") >= AmbitionSettings.MaxBreakawaysPerYear) return false;
            Kingdom kingdom = leader.Kingdom;

            if (kingdom.RulingClan == Clan.PlayerClan)
            {
                if (!_owner.TryReservePrompt()) return false; // try again next week
                m.UltimatumDay = today;
                _awaitingPlayer.Add(m.LeaderClanId);
                _owner.Stats.Record("ultimatum");
                ShowPlayerUltimatum(m, leader, kingdom);
                return true;
            }

            // An AI ruler refuses; the vassals leave at once.
            m.UltimatumDay = today;
            _owner.Stats.Record("ultimatum");
            if (Notifier.PlayerCares(kingdom))
                Notifier.Warn($"{leader.Leader.Name} of {leader.Name} has sent an ultimatum to {kingdom.Leader.Name}, and been refused.");
            Resolve(m, false);
            return true;
        }

        private void ShowPlayerUltimatum(IndependenceMovement m, Clan leader, Kingdom kingdom)
        {
            int others = m.Members.Count;
            string who = others > 0
                ? $"{leader.Leader.Name} of the {leader.Name}, with {others} other clan(s),"
                : $"{leader.Leader.Name} of the {leader.Name}";

            string text = $"{who} demand independence from {kingdom.Name}. They will take their fiefs with them.\n\n"
                + "If you refuse, they will leave anyway, found a kingdom of their own and make war on you. "
                + "If you let them go, they leave in peace.";

            string leaderId = m.LeaderClanId;
            InformationManager.ShowInquiry(new InquiryData(
                "Ultimatum",
                text,
                true,
                true,
                "Grant independence",
                "Refuse",
                () => Notifier.Guard("ultimatum grant", () => OnPlayerAnswer(leaderId, true)),
                () => Notifier.Guard("ultimatum refuse", () => OnPlayerAnswer(leaderId, false))), true);
        }

        private void OnPlayerAnswer(string leaderClanId, bool accepted)
        {
            _owner.ReleasePrompt();
            _awaitingPlayer.Remove(leaderClanId);
            IndependenceMovement m = FindByLeader(leaderClanId);
            if (m != null) Resolve(m, accepted);
        }

        private void Resolve(IndependenceMovement m, bool peaceful)
        {
            _awaitingPlayer.Remove(m.LeaderClanId);
            _movements.Remove(m);
            Secede(m, peaceful);
        }

        // ------------------------------------------------------------ secession

        private void Secede(IndependenceMovement m, bool peaceful)
        {
            try
            {
                Clan leaderClan = _owner.GetClan(m.LeaderClanId);
                Kingdom oldKingdom = GetKingdom(m.KingdomId);
                if (leaderClan == null || oldKingdom == null || !AmbitionEvaluator.IsEligible(leaderClan)
                    || leaderClan.Kingdom != oldKingdom) return;

                if (Kingdom.All.Count >= AmbitionSettings.MaxKingdoms)
                {
                    Notifier.Warn("A breakaway was called off: the realm has too many kingdoms already.");
                    return;
                }

                List<Clan> members = m.Members
                    .Select(id => _owner.GetClan(id))
                    .Where(c => c != null && AmbitionEvaluator.IsEligible(c) && c.Kingdom == oldKingdom)
                    .ToList();

                Clan playerClan = Clan.PlayerClan;
                bool playerJoins = m.PlayerBacks && playerClan != null
                    && playerClan.Kingdom == oldKingdom && oldKingdom.RulingClan != playerClan;

                // Never turn the old kingdom into a husk: keep a minimum of clans and fiefs behind.
                int clansBefore = CountClans(oldKingdom);
                while (members.Count > 0 && clansBefore - 1 - members.Count - (playerJoins ? 1 : 0) < AmbitionSettings.BreakawayMinClansLeft)
                    members.RemoveAt(members.Count - 1);

                int clansLeft = clansBefore - 1 - members.Count - (playerJoins ? 1 : 0);
                int fiefsLeaving = leaderClan.Fiefs.Count + members.Sum(c => c.Fiefs.Count) + (playerJoins ? playerClan.Fiefs.Count : 0);
                int fiefsLeft = oldKingdom.Clans.Sum(c => c.Fiefs.Count) - fiefsLeaving;

                if (clansLeft < AmbitionSettings.BreakawayMinClansLeft || fiefsLeft < AmbitionSettings.BreakawayMinFiefsLeft)
                {
                    _cooldowns[oldKingdom.StringId] = Today();
                    Notifier.Audit("breakaway of " + leaderClan.Name + " called off: it would leave " + oldKingdom.Name + " with " + clansLeft + " clan(s) and " + fiefsLeft + " fief(s)");
                    if (Notifier.PlayerCares(oldKingdom))
                        Notifier.Say("The plans of " + leaderClan.Leader.Name + " of " + leaderClan.Name + " to break away have come to nothing.");
                    return;
                }

                Hero oldRuler = oldKingdom.Leader;
                string oldName = oldKingdom.Name.ToString();
                string leaderName = leaderClan.Leader.Name.ToString();
                string clanName = leaderClan.Name.ToString();

                Kingdom newKingdom = GameActions.CreateKingdom(leaderClan, clanName + " Realm");
                if (newKingdom == null || newKingdom == oldKingdom) return;

                foreach (Clan member in members) GameActions.JoinKingdom(member, newKingdom);
                if (playerJoins && GameActions.JoinKingdom(playerClan, newKingdom, true))
                    Notifier.Say("As you promised, your clan stands with " + leaderName + " in the new kingdom.");

                _cooldowns[oldKingdom.StringId] = Today();
                _owner.Stats.Record("secession");

                if (!peaceful)
                {
                    GameActions.DeclareWar(newKingdom, oldKingdom);
                    GameActions.ChangeRelation(leaderClan.Leader, oldRuler, -AmbitionSettings.WarRelationPenalty);
                    foreach (Clan member in members)
                        GameActions.ChangeRelation(member.Leader, oldRuler, -AmbitionSettings.WarRelationPenalty / 2);
                }

                string joined = members.Count > 0 ? " with " + members.Count + " other clan(s)" : "";
                Notifier.Alert(peaceful
                    ? $"{leaderName} of {clanName} has been allowed to leave {oldName}{joined} and founded {newKingdom.Name}."
                    : $"{leaderName} of {clanName} has declared independence from {oldName}{joined} and founded {newKingdom.Name}. War follows.");

                _owner.ReviewAll(); // records for the clans that left are dropped or rebuilt
            }
            catch (Exception e)
            {
                Notifier.Log("Secede", e);
            }
        }

        // ------------------------------------------------------------ console helpers

        /// <summary>Testing aid: makes this clan lead an independence plot and send its ultimatum right now.</summary>
        public string ForceRebel(Clan clan, ClanAmbitionRecord record)
        {
            Kingdom kingdom = clan.Kingdom;
            IndependenceMovement existing = FindByKingdom(kingdom.StringId);
            if (existing != null && existing.LeaderClanId != clan.StringId)
                return "That kingdom already has a plot led by another clan.";
            if (existing != null && existing.UltimatumDay > 0)
                return "That plot has already sent its ultimatum.";
            if (clan.Fiefs.Count < 1)
                return clan.Name + " has no fiefs to take with it. Pick a clan that holds land.";

            record.Ambition = AmbitionType.Independence;
            record.Frozen = true;
            _owner.SetDiscontentValue(record, 90f);

            IndependenceMovement m = existing;
            if (m == null)
            {
                m = new IndependenceMovement
                {
                    LeaderClanId = clan.StringId, KingdomId = kingdom.StringId, StartDay = Today(),
                    Goal = MovementGoal.Independence, PlayerBacks = record.PlayerBacked
                };
                _movements.Add(m);
            }
            m.Goal = MovementGoal.Independence;

            if (!SendUltimatum(m, Today(), true))
                return "Another prompt is already open; answer it first.";
            return "Ultimatum sent by " + clan.Name + ".";
        }

        /// <summary>Testing aid: makes this clan claim the throne now, with whichever friendly clans it can find as backers.</summary>
        public string ForceCoup(Clan clan, ClanAmbitionRecord record)
        {
            Kingdom kingdom = clan.Kingdom;
            if (CivilWarSystem.IsAtCivilWar(kingdom)) return "That kingdom is already in a civil war.";

            IndependenceMovement existing = FindByKingdom(kingdom.StringId);
            if (existing != null && existing.LeaderClanId != clan.StringId)
                return "That kingdom already has a plot led by another clan.";
            if (existing != null && existing.UltimatumDay > 0)
                return "That clan's plot has already sent an ultimatum.";
            if (clan.Fiefs.Count < 1)
                return clan.Name + " has no fiefs to fight with. Pick a clan that holds land.";

            record.Ambition = AmbitionType.Crown;
            record.Frozen = true;
            _owner.SetDiscontentValue(record, 90f);

            IndependenceMovement m = existing;
            if (m == null)
            {
                m = new IndependenceMovement
                {
                    LeaderClanId = clan.StringId, KingdomId = kingdom.StringId, StartDay = Today(),
                    Goal = MovementGoal.Crown, PlayerBacks = record.PlayerBacked
                };
                _movements.Add(m);
            }
            m.Goal = MovementGoal.Crown;

            foreach (Clan c in kingdom.Clans.ToList())
            {
                if (m.Members.Count >= AmbitionSettings.CrownMaxBackers) break;
                if (c == clan || !AmbitionEvaluator.IsEligible(c) || IsInAnyMovement(c.StringId) || m.Members.Contains(c.StringId)) continue;
                if (clan.Leader.GetRelation(c.Leader) >= 0) m.Members.Add(c.StringId);
            }

            if (!LaunchCivilWar(m, true)) return "The civil war could not start (see error.log).";
            return "Civil war started by " + clan.Name + ".";
        }

        public string BuildText()
        {
            if (_movements.Count == 0 && _cooldowns.Count == 0) return "No plots are active.";

            var sb = new StringBuilder();
            int today = Today();
            foreach (IndependenceMovement m in _movements)
            {
                Clan leader = _owner.GetClan(m.LeaderClanId);
                Kingdom kingdom = GetKingdom(m.KingdomId);
                if (leader == null || kingdom == null) continue;

                string members = m.Members.Count == 0
                    ? "none yet"
                    : string.Join(", ", m.Members.Select(id => { Clan c = _owner.GetClan(id); return c != null ? c.Name.ToString() : id; }));
                string goal = m.Goal == MovementGoal.Crown ? "Claim on the throne of " : "Independence plot against ";
                sb.AppendLine($"{goal}{kingdom.Name}: led by {leader.Name} for {today - m.StartDay} day(s); members: {members}; "
                    + (m.Goal == MovementGoal.Independence ? (m.UltimatumDay > 0 ? "ultimatum sent" : "no ultimatum yet") : "war not yet declared")
                    + (m.PlayerBacks ? "; you promised to back them" : ""));
            }
            foreach (KeyValuePair<string, int> c in _cooldowns)
            {
                Kingdom k = GetKingdom(c.Key);
                if (k == null) continue;
                int left = AmbitionSettings.RebellionCooldownDays - (today - c.Value);
                if (left > 0) sb.AppendLine($"{k.Name}: breakaway cooldown, {left} day(s) left");
            }
            string text = sb.ToString();
            return text.Length == 0 ? "No plots are active." : text;
        }
    }
}
