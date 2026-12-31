using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;

namespace VassalAmbitions
{
    /// <summary>
    /// Addon for the Diplomacy mod. When Diplomacy is loaded, clans no longer run this mod's own plots and civil wars:
    /// instead each week the ones that want the crown, want out, or do not want their ruler are put into Diplomacy's matching
    /// rebel factions (or start one), and Diplomacy's own rebellion and civil war take it from there.
    /// Everything this mod already does for land petitions, discontent, conversation and notices carries on as before.
    /// </summary>
    internal sealed class DiplomacySystem
    {
        private readonly AmbitionBehavior _owner;
        private readonly Dictionary<string, int> _lastTry = new Dictionary<string, int>(); // clan id -> day, memory only

        public DiplomacySystem(AmbitionBehavior owner)
        {
            _owner = owner;
        }

        private static int Today()
        {
            return (int)CampaignTime.Now.ToDays;
        }

        /// <summary>What faction, if any, this clan's state calls for.</summary>
        private static DemandKind? Desire(Clan clan, ClanAmbitionRecord r)
        {
            if (r.Stage < AmbitionStage.OpenGrievance) return null;
            if (r.Bond >= AmbitionSettings.LoyaltyNoPlotBond) return null; // loyal to the ruler: no faction against him

            switch (r.Ambition)
            {
                case AmbitionType.Crown:
                    return DemandKind.Throne;
                case AmbitionType.Independence:
                    return DemandKind.Secession;
                default:
                    // Does not want the ruler: bitter and on bad terms, whatever else it wanted.
                    int relation = clan.Leader.GetRelation(clan.Kingdom.Leader);
                    if (r.Discontent >= AmbitionSettings.DiplomacyHostileMinDiscontent
                        && relation <= AmbitionSettings.DiplomacyAbdicateRelation)
                        return DemandKind.Abdication;
                    return null;
            }
        }

        public void WeeklyUpdate()
        {
            if (!DiplomacyBridge.Active) return;

            int today = Today();
            int actions = 0;

            // The most discontented clans go first, so the weekly limit goes to the ones that matter.
            foreach (ClanAmbitionRecord r in _owner.Records.OrderByDescending(x => x.Discontent).ToList())
            {
                if (actions >= AmbitionSettings.DiplomacyMaxActionsPerWeek) break;

                Clan clan = _owner.GetClan(r.ClanId);
                if (clan == null || !AmbitionEvaluator.IsEligible(clan)) continue;

                DemandKind? want = Desire(clan, r);
                if (want == null) continue;

                int last;
                if (_lastTry.TryGetValue(clan.StringId, out last) && today - last < AmbitionSettings.DiplomacyJoinCooldownDays) continue;
                _lastTry[clan.StringId] = today;

                string note;
                bool done = DiplomacyBridge.TryJoinOrCreate(clan, want.Value, out note);
                Notifier.Trace(clan.Name + " (" + r.Ambition + ", " + r.Stage + ", discontent " + r.Discontent.ToString("F0") + ") wants "
                    + want.Value + ": " + (done ? "" : "not done - ") + note);

                if (done)
                {
                    actions++;
                    _owner.Stats.Record("dip_join");
                }
            }
        }

        /// <summary>Testing aid for `rebel` and `coup` when Diplomacy is connected: the clan and some friends go into a faction.</summary>
        public string Force(Clan clan, ClanAmbitionRecord record, MovementGoal goal)
        {
            DemandKind kind = goal == MovementGoal.Crown ? DemandKind.Throne : DemandKind.Secession;

            record.Ambition = goal == MovementGoal.Crown ? AmbitionType.Crown : AmbitionType.Independence;
            record.Frozen = true;
            _owner.SetDiscontentValue(record, 90f);

            var sb = new StringBuilder();
            string note;
            bool leaderIn = DiplomacyBridge.TryJoinOrCreate(clan, kind, out note);
            sb.AppendLine(clan.Name + ": " + (leaderIn ? note : "not done - " + note));
            _lastTry[clan.StringId] = Today();

            int added = 0;
            foreach (Clan other in clan.Kingdom.Clans.ToList())
            {
                if (added >= 3) break;
                if (other == clan || !AmbitionEvaluator.IsEligible(other)) continue;
                if (clan.Leader.GetRelation(other.Leader) < 0) continue;

                string otherNote;
                if (DiplomacyBridge.TryJoinOrCreate(other, kind, out otherNote))
                {
                    sb.AppendLine(other.Name + ": " + otherNote);
                    added++;
                }
            }

            sb.Append("Diplomacy decides when the rebellion starts. To force it, run vassal_ambitions.dip_start " + clan.Name + ".");
            Notifier.Trace("forced " + kind + " for " + clan.Name + ": " + sb.ToString().Replace(Environment.NewLine, " | "));
            return sb.ToString();
        }

        public string StartRebellion(string clanName)
        {
            Clan clan = _owner.FindClan(clanName);
            if (clan == null) return "No tracked vassal clan matches '" + clanName + "'.";
            return DiplomacyBridge.StartRebellion(clan);
        }
    }
}
