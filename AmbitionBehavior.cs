using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.SaveSystem;

namespace VassalAmbitions
{
    /// <summary>
    /// Owns every vassal clan's ambition record: assigns ambitions, moves discontent, reviews weekly,
    /// saves and loads, and hands over to the petition (phase 3) and independence (phase 4) systems.
    /// </summary>
    internal sealed class AmbitionBehavior : CampaignBehaviorBase
    {
        public static AmbitionBehavior Instance { get; private set; }

        private const string SaveKey = "VassalAmbitions_Records_v1";
        private const string MovementsKey = "VassalAmbitions_Movements_v1";
        private const string CivilWarsKey = "VassalAmbitions_CivilWars_v1";
        private const string StatsKey = "VassalAmbitions_Stats_v1";
        private const string FormatHeader = "VA3";

        private readonly Dictionary<string, ClanAmbitionRecord> _records =
            new Dictionary<string, ClanAmbitionRecord>();

        public readonly PetitionSystem Petitions;
        public readonly IndependenceSystem Independence;
        public readonly CivilWarSystem CivilWars;
        public readonly DialogueSystem Dialogue;
        public readonly StatsTracker Stats;
        public readonly DiplomacySystem DiplomacyLink;

        private int _openPrompts;

        public AmbitionBehavior()
        {
            Instance = this;
            Petitions = new PetitionSystem(this);
            Independence = new IndependenceSystem(this);
            CivilWars = new CivilWarSystem(this);
            Dialogue = new DialogueSystem(this);
            Stats = new StatsTracker();
            DiplomacyLink = new DiplomacySystem(this);
        }

        public IEnumerable<ClanAmbitionRecord> Records
        {
            get { return _records.Values; }
        }

        public ClanAmbitionRecord GetRecord(string clanId)
        {
            ClanAmbitionRecord r;
            return _records.TryGetValue(clanId, out r) ? r : null;
        }

        public Clan GetClan(string clanId)
        {
            return Clan.All.FirstOrDefault(c => c.StringId == clanId);
        }

        // Only one prompt (inquiry) to the player may be open at a time.
        public bool TryReservePrompt()
        {
            if (_openPrompts > 0 || Mission.Current != null) return false;
            _openPrompts++;
            return true;
        }

        public void ReleasePrompt()
        {
            if (_openPrompts > 0) _openPrompts--;
        }

        // ---------------------------------------------------------------- events

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.WeeklyTickEvent.AddNonSerializedListener(this, OnWeeklyTick);
            CampaignEvents.OnClanDestroyedEvent.AddNonSerializedListener(this, OnClanDestroyed);
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            try
            {
                // Runs for new campaigns, loaded saves, and saves made before the mod was installed.
                string settingsProblem = AmbitionSettings.ManagedExternally ? null : SettingsFile.LoadOrCreate();
                Notifier.Audit("session launched (mod " + (AmbitionSettings.EnableMod != 0 ? "on" : "OFF") + ")");

                if (AmbitionSettings.EnableMod == 0)
                {
                    Notifier.Warn("Vassal Ambitions is switched off (EnableMod = 0 in settings.txt).");
                    return;
                }

                Dialogue.Register(starter);
                DiplomacyBridge.Reset();
                string diplomacyNote = null;
                if (AmbitionSettings.UseDiplomacyFactions != 0 && DiplomacyBridge.Detected)
                    diplomacyNote = DiplomacyBridge.Ready
                        ? "Diplomacy mod found: ambitious clans will join its rebel factions."
                        : "Diplomacy mod found, but this mod could not connect to it. Run vassal_ambitions.diplomacy.";

                int tracked = ReviewAll();
                Notifier.Say("Vassal Ambitions v" + AmbitionSettings.ModVersion + " loaded. Tracking " + tracked + " vassal clans.");
                if (settingsProblem != null) Notifier.Warn(settingsProblem);
                if (diplomacyNote != null) Notifier.Say(diplomacyNote);
            }
            catch (Exception e)
            {
                Notifier.Log("session launch", e);
            }
        }

        private readonly Dictionary<string, int> _failures = new Dictionary<string, int>();

        /// <summary>
        /// Runs one part of the weekly update. If it throws, the error is logged and the other parts still run.
        /// A part that fails three times in one session is switched off until the game is restarted.
        /// </summary>
        private void RunStep(string name, Action step)
        {
            int failed;
            _failures.TryGetValue(name, out failed);
            if (failed >= 3) return;

            Notifier.Audit("weekly: " + name);
            try
            {
                step();
            }
            catch (Exception e)
            {
                _failures[name] = failed + 1;
                Notifier.Log("weekly " + name, e);
                if (failed + 1 >= 3) Notifier.Alert("Vassal Ambitions switched off its '" + name + "' step after repeated errors. See error.log.");
            }
        }

        private void OnWeeklyTick()
        {
            if (AmbitionSettings.EnableMod == 0) return;

            RunStep("review", () => ReviewAll());
            RunStep("petitions", () => Petitions.WeeklyUpdate());
            RunStep("diplomacy link", () => DiplomacyLink.WeeklyUpdate());
            RunStep("civil wars", () => CivilWars.WeeklyUpdate());
            RunStep("plots", () => Independence.WeeklyUpdate());
            Notifier.Audit("weekly: done");
        }

        private void OnClanDestroyed(Clan clan)
        {
            Notifier.Guard("clan destroyed", () => { if (clan != null) _records.Remove(clan.StringId); });
        }

        // ---------------------------------------------------------------- marriage ties

        // Clans seen to be tied to the ruling clan by marriage. Held in memory only: the first review after loading
        // fills it without giving relief, so only marriages that happen while playing soothe a clan.
        private readonly HashSet<string> _tied = new HashSet<string>();
        private bool _tiesKnown;

        /// <summary>The clan a hero was born into (a bride changes clan when she marries).</summary>
        private static Clan OriginClan(Hero hero)
        {
            if (hero == null) return null;
            if (hero.Father != null && hero.Father.Clan != null) return hero.Father.Clan;
            if (hero.Mother != null && hero.Mother.Clan != null) return hero.Mother.Clan;
            return hero.Clan;
        }

        internal static bool HasMarriageTie(Clan clan, Clan ruling)
        {
            foreach (Hero h in clan.Heroes)
            {
                if (h == null || h.Clan != clan) continue;
                if (OriginClan(h) == ruling) return true; // born into the ruling family, now in this clan

                Hero spouse = h.Spouse;
                if (spouse != null && (spouse.Clan == ruling || OriginClan(spouse) == ruling)) return true;
            }
            return false;
        }

        /// <summary>A new marriage tie to the ruling clan soothes a vassal clan.</summary>
        private void CheckMarriageTie(Clan clan, ClanAmbitionRecord r, bool fresh)
        {
            bool tie = HasMarriageTie(clan, clan.Kingdom.RulingClan);
            bool known = _tied.Contains(clan.StringId);

            if (!tie)
            {
                if (known) _tied.Remove(clan.StringId);
                return;
            }
            if (known) return;

            _tied.Add(clan.StringId);
            if (_tiesKnown && !fresh && !r.Frozen)
            {
                AdjustDiscontent(r, -AmbitionSettings.MarriageRelief);
                GameActions.ChangeRelation(clan.Leader, clan.Kingdom.Leader, AmbitionSettings.MarriageRelationGain);
            }
        }

        // ---------------------------------------------------------------- saving

        public override void SyncData(IDataStore dataStore)
        {
            // Everything is stored as strings under two keys. This avoids a custom save definer and loads
            // cleanly into campaigns saved before the mod existed (the keys are simply absent).
            string blob = "";
            string movements = "";
            string wars = "";
            string stats = "";
            if (dataStore.IsSaving)
            {
                blob = Serialize();
                movements = Independence.Serialize();
                wars = CivilWars.Serialize();
                stats = Stats.Serialize();
            }

            dataStore.SyncData(SaveKey, ref blob);
            dataStore.SyncData(MovementsKey, ref movements);
            dataStore.SyncData(CivilWarsKey, ref wars);
            dataStore.SyncData(StatsKey, ref stats);

            if (dataStore.IsLoading)
            {
                Deserialize(blob);
                Independence.Deserialize(movements);
                CivilWars.Deserialize(wars);
                Stats.Deserialize(stats);
            }
        }

        private string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append(FormatHeader);
            foreach (ClanAmbitionRecord r in _records.Values)
            {
                sb.Append('\n');
                sb.Append(r.ToLine());
            }
            return sb.ToString();
        }

        private void Deserialize(string blob)
        {
            _records.Clear();
            if (string.IsNullOrEmpty(blob)) return;

            string[] lines = blob.Split('\n');
            if (lines.Length == 0 || (lines[0] != FormatHeader && lines[0] != "VA2" && lines[0] != "VA1")) return; // unknown format: start fresh

            for (int i = 1; i < lines.Length; i++)
            {
                ClanAmbitionRecord r = ClanAmbitionRecord.FromLine(lines[i]);
                if (r != null) _records[r.ClanId] = r;
            }
        }

        // ---------------------------------------------------------------- reviewing

        /// <summary>Reviews every eligible clan and drops records that no longer apply. Returns the record count.</summary>
        public int ReviewAll()
        {
            var seen = new HashSet<string>();
            var gains = new List<KeyValuePair<string, string>>(); // (kingdom id, clan id) for each fief a clan gained

            foreach (Clan clan in Clan.All.ToList())
            {
                if (!AmbitionEvaluator.IsEligible(clan)) continue;
                seen.Add(clan.StringId);
                ReviewClan(clan, gains);
            }

            // Destroyed clans, clans that left their kingdom, new rulers, dead leaders.
            List<string> stale = _records.Keys.Where(id => !seen.Contains(id)).ToList();
            foreach (string id in stale) _records.Remove(id);

            ApplyPassedOver(gains);
            _tiesKnown = true;
            return _records.Count;
        }

        private void ReviewClan(Clan clan, List<KeyValuePair<string, string>> gains)
        {
            int today = Today();
            AmbitionAssessment a = AmbitionEvaluator.Evaluate(clan);

            string leaderId = clan.Leader.StringId;
            string kingdomId = clan.Kingdom.StringId;
            int fiefs = clan.Fiefs.Count;
            int wars = GameActions.CountWars(clan.Kingdom);

            ClanAmbitionRecord r;
            bool fresh = !_records.TryGetValue(clan.StringId, out r)
                || r.LeaderId != leaderId
                || r.KingdomId != kingdomId;

            AmbitionStage oldStage = AmbitionStage.QuietWish;

            if (fresh)
            {
                // New clan, new leader or new kingdom: start over from the current situation.
                r = new ClanAmbitionRecord
                {
                    ClanId = clan.StringId,
                    LeaderId = leaderId,
                    KingdomId = kingdomId,
                    Ambition = a.Best,
                    AssignedDay = today,
                    Discontent = a.DiscontentTarget,
                    LastFiefCount = fiefs,
                    LastWarCount = wars
                };
                _records[clan.StringId] = r;
            }
            else
            {
                oldStage = r.Stage;
                ApplyEvents(r, clan, fiefs, wars, gains);

                if (!r.Frozen)
                {
                    // Hysteresis: only switch ambition when the new one is clearly stronger.
                    if (a.Best != r.Ambition
                        && a.ScoreOf(a.Best) >= a.ScoreOf(r.Ambition) + AmbitionSettings.SwitchMargin)
                    {
                        r.Ambition = a.Best;
                        r.AssignedDay = today;
                    }

                    // Loyalty overrides inclination: a clan tied closely enough to the ruler drops any wish for the crown
                    // or independence at once, without waiting for the usual margin.
                    if ((r.Ambition == AmbitionType.Crown || r.Ambition == AmbitionType.Independence)
                        && a.LoyaltyBond >= AmbitionSettings.LoyaltyStandDownBond)
                    {
                        AmbitionType dropped = r.Ambition;
                        r.Ambition = AmbitionType.Content;
                        r.AssignedDay = today;
                        r.Discontent -= AmbitionSettings.LoyaltyStandDownRelief;
                        Stats.Record("stood_down");
                        AnnounceStandDown(clan, dropped);
                    }

                    // Discontent drifts towards the target; events above and below nudge it directly.
                    r.Discontent += (a.DiscontentTarget - r.Discontent) * AmbitionSettings.DiscontentDrift;
                }
            }

            r.Bond = a.LoyaltyBond;
            CheckMarriageTie(clan, r, fresh);

            r.Discontent = Clamp100(r.Discontent);
            RefreshStage(r);
            r.LastReviewDay = today;

            if (!fresh && r.Stage > oldStage) AnnounceStage(clan, r);
        }

        /// <summary>Fief gains and losses, and new wars, seen since the last review.</summary>
        private static void ApplyEvents(ClanAmbitionRecord r, Clan clan, int fiefs, int wars, List<KeyValuePair<string, string>> gains)
        {
            if (r.LastFiefCount < 0) r.LastFiefCount = fiefs;
            int fiefChange = fiefs - r.LastFiefCount;
            if (fiefChange > 0 && !r.Frozen)
            {
                r.Discontent -= AmbitionSettings.FiefGainedRelief * fiefChange;
            }
            else if (fiefChange < 0 && !r.Frozen)
            {
                r.Discontent += AmbitionSettings.FiefLostPenalty * -fiefChange;
            }
            for (int i = 0; i < fiefChange; i++) gains.Add(new KeyValuePair<string, string>(r.KingdomId, r.ClanId));
            r.LastFiefCount = fiefs;

            if (r.LastWarCount < 0) r.LastWarCount = wars;
            int newWars = wars - r.LastWarCount;
            if (newWars > 0 && !r.Frozen) r.Discontent += AmbitionSettings.NewWarPenalty * newWars;
            r.LastWarCount = wars;
        }

        /// <summary>Clans short of land resent it when another clan in their kingdom gains a fief.</summary>
        private void ApplyPassedOver(List<KeyValuePair<string, string>> gains)
        {
            if (gains.Count == 0) return;

            foreach (ClanAmbitionRecord r in _records.Values)
            {
                if (r.Frozen) continue;
                int others = gains.Count(g => g.Key == r.KingdomId && g.Value != r.ClanId);
                if (others == 0) continue;

                Clan clan = GetClan(r.ClanId);
                if (clan == null || AmbitionEvaluator.FiefDeficit(clan) <= 0) continue;

                r.Discontent = Clamp100(r.Discontent + AmbitionSettings.PassedOverPenalty * Math.Min(others, 2));
                RefreshStage(r);
            }
        }

        // ---------------------------------------------------------------- discontent helpers

        public void AdjustDiscontent(ClanAmbitionRecord r, float delta)
        {
            r.Discontent = Clamp100(r.Discontent + delta);
            RefreshStage(r);
        }

        public void SetDiscontentValue(ClanAmbitionRecord r, float value)
        {
            r.Discontent = Clamp100(value);
            RefreshStage(r);
        }

        private static float Clamp100(float v)
        {
            return Math.Max(0f, Math.Min(100f, v));
        }

        private static void RefreshStage(ClanAmbitionRecord r)
        {
            r.Stage = r.Ambition == AmbitionType.Content ? AmbitionStage.QuietWish : StageFor(r.Discontent);
        }

        private static AmbitionStage StageFor(float discontent)
        {
            if (discontent >= AmbitionSettings.ActionAt) return AmbitionStage.Action;
            if (discontent >= AmbitionSettings.PlottingAt) return AmbitionStage.Plotting;
            if (discontent >= AmbitionSettings.OpenGrievanceAt) return AmbitionStage.OpenGrievance;
            return AmbitionStage.QuietWish;
        }

        private static int Today()
        {
            return (int)CampaignTime.Now.ToDays;
        }

        private static void AnnounceStandDown(Clan clan, AmbitionType dropped)
        {
            if (!Notifier.PlayerCares(clan.Kingdom)) return;
            string what = dropped == AmbitionType.Crown ? "the throne" : "breaking away";
            Notifier.Say(clan.Leader.Name + " of " + clan.Name + " has put aside any thought of " + what
                + ", out of loyalty to " + clan.Kingdom.Leader.Name + ".");
        }

        /// <summary>Warns the player, if they belong to the kingdom, as a clan's ambition escalates.</summary>
        private static void AnnounceStage(Clan clan, ClanAmbitionRecord r)
        {
            if (r.Ambition == AmbitionType.Content || !Notifier.PlayerCares(clan.Kingdom)) return;

            // Diplomacy keeps its plots secret, so do not announce crown or independence plots it is running.
            bool diplomacyPlot = DiplomacyBridge.Active
                && (r.Ambition == AmbitionType.Crown || r.Ambition == AmbitionType.Independence)
                && r.Stage >= AmbitionStage.Plotting;
            if (diplomacyPlot) return;

            string who = clan.Leader.Name + " of " + clan.Name;
            switch (r.Ambition)
            {
                case AmbitionType.MoreFiefs:
                    if (r.Stage == AmbitionStage.OpenGrievance) Notifier.Say(who + " grumbles that the clan holds too little land.");
                    else if (r.Stage == AmbitionStage.Plotting) Notifier.Warn(who + " is losing patience over land.");
                    else if (r.Stage == AmbitionStage.Action) Notifier.Warn(who + " is ready to change allegiance over land.");
                    break;
                case AmbitionType.Independence:
                    if (r.Stage == AmbitionStage.OpenGrievance) Notifier.Say(who + " talks of the freedom of the old days.");
                    else if (r.Stage == AmbitionStage.Plotting) Notifier.Warn(who + " is plotting to break away.");
                    else if (r.Stage == AmbitionStage.Action) Notifier.Warn(who + " is about to demand independence.");
                    break;
                case AmbitionType.Crown:
                    if (r.Stage == AmbitionStage.OpenGrievance) Notifier.Say(who + " speaks ill of the ruler's judgement.");
                    else if (r.Stage == AmbitionStage.Plotting) Notifier.Warn(who + " is courting allies for a claim to the throne.");
                    else if (r.Stage == AmbitionStage.Action) Notifier.Warn(who + " is ready to move on the throne.");
                    break;
            }
        }

        // ---------------------------------------------------------------- reporting and console

        private static string Describe(Clan clan, ClanAmbitionRecord r)
        {
            string kingdomName = clan.Kingdom != null ? clan.Kingdom.Name.ToString() : "no kingdom";
            string leaderName = clan.Leader != null ? clan.Leader.Name.ToString() : "no leader";
            return clan.Name + " (" + kingdomName + ", leader " + leaderName + "): "
                + r.Ambition + " | " + r.Stage + " | discontent " + r.Discontent.ToString("F0")
                + " | since day " + r.AssignedDay + (r.Frozen ? " | FROZEN" : "") + (r.PlayerBacked ? " | you promised to back them" : "")
                + (r.PromiseDeadlineDay > 0 ? " | promise due day " + r.PromiseDeadlineDay : "");
        }

        public string BuildListText()
        {
            if (_records.Count == 0) return "No vassal clans are being tracked.";

            Dictionary<string, Clan> clans = Clan.All.ToDictionary(c => c.StringId, c => c);
            var sb = new StringBuilder();
            sb.AppendLine("Vassal ambitions (" + _records.Count + " clans), highest discontent first:");

            foreach (ClanAmbitionRecord r in _records.Values.OrderByDescending(x => x.Discontent))
            {
                Clan clan;
                if (!clans.TryGetValue(r.ClanId, out clan)) continue;
                sb.AppendLine(Describe(clan, r));
            }
            return sb.ToString();
        }

        internal Clan FindClan(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            string q = query.Trim();
            return Clan.All.FirstOrDefault(c =>
                AmbitionEvaluator.IsEligible(c) && c.Name.ToString().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public string BuildExplainText(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return "Usage: vassal_ambitions.explain <part of a clan name>";

            Clan match = FindClan(query);
            if (match == null) return "No tracked vassal clan matches '" + query + "'.";

            AmbitionAssessment a = AmbitionEvaluator.Evaluate(match);
            ClanAmbitionRecord r = GetRecord(match.StringId);

            var sb = new StringBuilder();
            sb.AppendLine(match.Name + " (leader " + match.Leader.Name + ", " + match.Kingdom.Name + ")");
            sb.AppendLine("Inputs: " + a.Facts);
            float treason = Math.Max(0f, 1f - a.LoyaltyBond * AmbitionSettings.LoyaltyOverrideStrength);
            sb.AppendLine("Loyalty bond " + a.LoyaltyBond.ToString("F2") + " (" + a.LoyaltyDetail + "): the wish for the crown or independence is scaled to "
                + (treason * 100f).ToString("F0") + "%"
                + (a.LoyaltyBond >= AmbitionSettings.LoyaltyStandDownBond ? "; at this bond a clan stands down from such plans." : "."));
            sb.AppendLine("Ambition scores: content " + a.ScoreOf(AmbitionType.Content).ToString("F1")
                + ", more fiefs " + a.ScoreOf(AmbitionType.MoreFiefs).ToString("F1")
                + ", crown " + a.ScoreOf(AmbitionType.Crown).ToString("F1")
                + ", independence " + a.ScoreOf(AmbitionType.Independence).ToString("F1"));
            sb.AppendLine("Discontent target " + a.DiscontentTarget.ToString("F1") + " is made up of:");
            foreach (string line in a.DiscontentLines) sb.AppendLine("  " + line);
            if (r != null)
            {
                sb.AppendLine("Current: " + r.Ambition + ", stage " + r.Stage + ", discontent " + r.Discontent.ToString("F1")
                    + " (moves " + (AmbitionSettings.DiscontentDrift * 100f).ToString("F0") + "% of the way to the target each week)"
                    + (r.Frozen ? " [FROZEN by console command]" : ""));
                sb.AppendLine("Last petition: " + (r.LastPetitionDay > 0 ? "day " + r.LastPetitionDay : "never")
                    + "; promise: " + (r.PromiseDeadlineDay > 0 ? "due day " + r.PromiseDeadlineDay : "none"));
            }
            return sb.ToString();
        }

        public string BuildMovementsText()
        {
            return Independence.BuildText();
        }

        public string BuildDiplomacyReport()
        {
            return DiplomacyBridge.BuildReport();
        }

        public string BuildCivilWarText()
        {
            return CivilWars.BuildText();
        }

        public string BuildStatsText()
        {
            return Stats.BuildText();
        }

        public void ShowOverview()
        {
            Overview.Show(this);
        }

        public int ForceReview()
        {
            return ReviewAll();
        }

        public string SetAmbition(string clanName, string typeText)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";

            AmbitionType type;
            string t = (typeText ?? "").Trim().ToLowerInvariant();
            if (t == "fiefs" || t == "land") type = AmbitionType.MoreFiefs;
            else if (!Enum.TryParse(t, true, out type) || !Enum.IsDefined(typeof(AmbitionType), type))
                return "Ambition must be content, fiefs, crown or independence.";

            r.Ambition = type;
            r.AssignedDay = Today();
            r.Frozen = true;
            RefreshStage(r);
            return Describe(clan, r) + "  (frozen: use vassal_ambitions.unfreeze to let scoring take over again)";
        }

        public string SetDiscontent(string clanName, float value)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";

            SetDiscontentValue(r, value);
            r.Frozen = true;
            return Describe(clan, r) + "  (frozen: use vassal_ambitions.unfreeze to let scoring take over again)";
        }

        public string Unfreeze(string clanName)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";

            r.Frozen = false;
            return clan.Name + " is no longer frozen.";
        }

        public string ForcePetition(string clanName)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";
            return Petitions.ForcePetition(clan, r);
        }

        public string ForceRebel(string clanName)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";
            if (DiplomacyBridge.Active) return DiplomacyLink.Force(clan, r, MovementGoal.Independence);
            return Independence.ForceRebel(clan, r);
        }

        public string ForceCoup(string clanName)
        {
            Clan clan = FindClan(clanName);
            ClanAmbitionRecord r = clan != null ? GetRecord(clan.StringId) : null;
            if (r == null) return "No tracked vassal clan matches '" + clanName + "'.";
            if (DiplomacyBridge.Active) return DiplomacyLink.Force(clan, r, MovementGoal.Crown);
            return Independence.ForceCoup(clan, r);
        }

        /// <summary>Hotkey fallback: shows the top clans in the message log when the console is unavailable.</summary>
        public void ShowSummaryInMessages()
        {
            Dictionary<string, Clan> clans = Clan.All.ToDictionary(c => c.StringId, c => c);
            Notifier.Say("Vassal ambitions: " + _records.Count + " clans tracked. Top discontent:");
            foreach (ClanAmbitionRecord r in _records.Values.OrderByDescending(x => x.Discontent).Take(8))
            {
                Clan clan;
                if (clans.TryGetValue(r.ClanId, out clan)) Notifier.Say(Describe(clan, r));
            }
        }
    }
}
