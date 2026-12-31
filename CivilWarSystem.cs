using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    internal sealed class CivilWar
    {
        public string OldKingdomId;     // the loyalists
        public string RebelKingdomId;   // the claimant's kingdom, which exists only for the war
        public string ClaimantClanId;
        public int StartDay;
        public List<string> Backers = new List<string>();

        // Set once the war is decided. It stays on the books until the temporary kingdom is empty.
        public bool Resolved;
        public bool RebelsWon;
        public int CleanupTries;    // memory only
    }

    /// <summary>
    /// Phase 5. A claimant and its backers split away into a temporary kingdom and fight the loyalists.
    /// The war is decided by who holds the fiefs. Rebel victory: everyone merges back into the old kingdom,
    /// the claimant becomes its ruler, and the temporary kingdom is destroyed. Rebel defeat: the backers
    /// return with a penalty, the claimant is exiled, and the temporary kingdom is destroyed.
    /// Either way no extra kingdom and no war is left behind.
    /// </summary>
    internal sealed class CivilWarSystem
    {
        private const string Header = "CW1";

        private readonly AmbitionBehavior _owner;
        private readonly List<CivilWar> _wars = new List<CivilWar>();
        private readonly Dictionary<string, int> _cooldowns = new Dictionary<string, int>(); // old kingdom id -> day the last civil war ended

        public CivilWarSystem(AmbitionBehavior owner)
        {
            _owner = owner;
        }

        private static int Today()
        {
            return (int)CampaignTime.Now.ToDays;
        }

        /// <summary>True while the kingdom is either side of a civil war. Such kingdoms are left alone by the rest of the mod.</summary>
        public static bool IsAtCivilWar(Kingdom kingdom)
        {
            AmbitionBehavior b = AmbitionBehavior.Instance;
            return b != null && kingdom != null && b.CivilWars.Involves(kingdom.StringId);
        }

        public bool Involves(string kingdomId)
        {
            return _wars.Any(w => w.OldKingdomId == kingdomId || w.RebelKingdomId == kingdomId);
        }

        public int ActiveCount
        {
            get { return _wars.Count; }
        }

        public bool OnCooldown(string kingdomId, int today)
        {
            int day;
            return _cooldowns.TryGetValue(kingdomId, out day) && today - day < AmbitionSettings.CivilWarCooldownDays;
        }

        // ------------------------------------------------------------ saving

        public string Serialize()
        {
            var sb = new StringBuilder(Header);
            foreach (CivilWar w in _wars)
            {
                sb.Append("\nW|").Append(w.OldKingdomId).Append('|').Append(w.RebelKingdomId).Append('|').Append(w.ClaimantClanId)
                  .Append('|').Append(w.StartDay.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(string.Join(",", w.Backers))
                  .Append('|').Append(w.Resolved ? "1" : "0").Append('|').Append(w.RebelsWon ? "1" : "0");
            }
            foreach (KeyValuePair<string, int> c in _cooldowns)
                sb.Append("\nC|").Append(c.Key).Append('|').Append(c.Value.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public void Deserialize(string blob)
        {
            _wars.Clear();
            _cooldowns.Clear();
            if (string.IsNullOrEmpty(blob)) return;

            string[] lines = blob.Split('\n');
            if (lines[0] != Header) return;

            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('|');
                int day;
                if (p[0] == "W" && (p.Length == 6 || p.Length == 8) && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out day))
                {
                    var w = new CivilWar { OldKingdomId = p[1], RebelKingdomId = p[2], ClaimantClanId = p[3], StartDay = day };
                    if (p[5].Length > 0) w.Backers.AddRange(p[5].Split(','));
                    if (p.Length == 8) { w.Resolved = p[6] == "1"; w.RebelsWon = p[7] == "1"; }
                    _wars.Add(w);
                }
                else if (p[0] == "C" && p.Length == 3 && int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out day))
                {
                    _cooldowns[p[1]] = day;
                }
            }
        }

        // ------------------------------------------------------------ launching

        /// <summary>Splits the kingdom and starts the war. Returns false if it could not start.</summary>
        public bool Launch(IndependenceMovement m, bool force)
        {
            try
            {
                Clan claimant = _owner.GetClan(m.LeaderClanId);
                Kingdom oldKingdom = IndependenceSystem.GetKingdom(m.KingdomId);
                if (claimant == null || oldKingdom == null || !AmbitionEvaluator.IsEligible(claimant) || claimant.Kingdom != oldKingdom)
                    return false;

                if (!force)
                {
                    if (_wars.Count >= AmbitionSettings.MaxActiveCivilWars) return false;
                    if (_owner.Stats.CountThisYear("civilwar") >= AmbitionSettings.MaxCivilWarsPerYear) return false;
                    if (Kingdom.All.Count >= AmbitionSettings.MaxKingdoms) return false;
                }

                List<Clan> backers = m.Members
                    .Select(id => _owner.GetClan(id))
                    .Where(c => c != null && AmbitionEvaluator.IsEligible(c) && c.Kingdom == oldKingdom)
                    .ToList();

                Clan playerClan = Clan.PlayerClan;
                bool playerIsVassal = playerClan != null && playerClan.Kingdom == oldKingdom && oldKingdom.RulingClan != playerClan;
                bool playerIsRuler = playerClan != null && oldKingdom.RulingClan == playerClan;

                Hero oldRuler = oldKingdom.Leader;
                string oldName = oldKingdom.Name.ToString();
                string claimantName = claimant.Leader.Name.ToString();
                string clanName = claimant.Name.ToString();

                Kingdom rebel = GameActions.CreateKingdom(claimant, "Host of " + clanName);
                if (rebel == null || rebel == oldKingdom) return false;

                foreach (Clan b in backers) GameActions.JoinKingdom(b, rebel);
                if (playerIsVassal && m.PlayerBacks && GameActions.JoinKingdom(playerClan, rebel, true))
                    Notifier.Say("As you promised, your clan joins " + claimantName + " in the civil war.");

                GameActions.DeclareWar(rebel, oldKingdom);
                GameActions.ChangeRelation(claimant.Leader, oldRuler, -AmbitionSettings.WarRelationPenalty);

                var war = new CivilWar
                {
                    OldKingdomId = oldKingdom.StringId,
                    RebelKingdomId = rebel.StringId,
                    ClaimantClanId = claimant.StringId,
                    StartDay = Today()
                };
                war.Backers.AddRange(backers.Select(c => c.StringId));
                _wars.Add(war);
                _owner.Stats.Record("civilwar");

                string with = backers.Count > 0 ? " backed by " + backers.Count + " other clan(s)" : "";
                Notifier.Alert($"Civil war! {claimantName} of {clanName}{with} claims the throne of {oldName}.");

                if (playerIsRuler) InformRuler(claimantName, clanName, oldName);
                else if (playerIsVassal && !m.PlayerBacks) AskPlayerSide(war, claimantName, oldName);

                _owner.ReviewAll();
                return true;
            }
            catch (Exception e)
            {
                Notifier.Log("Launch civil war", e);
                return false;
            }
        }

        private void InformRuler(string claimantName, string clanName, string kingdomName)
        {
            if (!_owner.TryReservePrompt()) return;
            InformationManager.ShowInquiry(new InquiryData(
                "Civil war",
                $"{claimantName} of the {clanName} has raised their banner against you and taken part of your realm with them. "
                + $"The war will be decided by who holds the land of {kingdomName}.",
                true,
                false,
                "To arms",
                "",
                () => _owner.ReleasePrompt(),
                null), true);
        }

        private void AskPlayerSide(CivilWar war, string claimantName, string kingdomName)
        {
            if (!_owner.TryReservePrompt())
            {
                Notifier.Say("Your clan stays loyal for now.");
                return;
            }

            InformationManager.ShowInquiry(new InquiryData(
                "Civil war",
                $"{claimantName} has claimed the throne of {kingdomName} and the realm is splitting in two. Which side is your clan on?",
                true,
                true,
                "Stay loyal",
                "Join " + claimantName,
                () => _owner.ReleasePrompt(),
                () => Notifier.Guard("civil war side", () => JoinRebelsAsPlayer(war.RebelKingdomId))), true);
        }

        private void JoinRebelsAsPlayer(string rebelKingdomId)
        {
            _owner.ReleasePrompt();
            CivilWar war = _wars.FirstOrDefault(w => w.RebelKingdomId == rebelKingdomId);
            Kingdom rebel = IndependenceSystem.GetKingdom(rebelKingdomId);
            Clan playerClan = Clan.PlayerClan;
            if (war == null || rebel == null || playerClan == null) return;

            if (GameActions.JoinKingdom(playerClan, rebel, true))
                Notifier.Say("Your clan has joined the rebels.");
        }

        // ------------------------------------------------------------ weekly

        public void WeeklyUpdate()
        {
            foreach (CivilWar w in _wars.ToList())
            {
                try
                {
                    Evaluate(w);
                }
                catch (Exception e)
                {
                    Notifier.Log("civil war update", e);
                }
            }
        }

        private static int FiefCount(Kingdom kingdom)
        {
            return kingdom.Clans.Sum(c => c.Fiefs.Count);
        }

        private void Evaluate(CivilWar w)
        {
            Kingdom oldKingdom = IndependenceSystem.GetKingdom(w.OldKingdomId);
            Kingdom rebel = IndependenceSystem.GetKingdom(w.RebelKingdomId);
            Clan claimant = _owner.GetClan(w.ClaimantClanId);

            if (w.Resolved)
            {
                CleanUp(w);
                return;
            }

            // One side is gone: clean up without a fight.
            if (rebel == null || rebel.IsEliminated || claimant == null || claimant.IsEliminated || claimant.Kingdom != rebel)
            {
                Finish(w, false, oldKingdom, rebel, claimant);
                return;
            }
            if (oldKingdom == null || oldKingdom.IsEliminated || oldKingdom.RulingClan == null)
            {
                // The loyalist kingdom no longer exists: the rebel kingdom simply stands as it is.
                Notifier.Audit("civil war ended: the old kingdom no longer exists");
                _wars.Remove(w);
                _owner.Stats.Record("coup_won");
                Notifier.Alert($"{claimant.Name} has won the civil war; nothing is left of the old kingdom.");
                return;
            }

            int days = Today() - w.StartDay;
            if (days < AmbitionSettings.CivilWarMinDays) return;

            int rebelFiefs = FiefCount(rebel);
            int loyalFiefs = FiefCount(oldKingdom);
            int total = rebelFiefs + loyalFiefs;
            float share = total > 0 ? rebelFiefs / (float)total : 0.5f;

            // A player ruler is never lost merely for holding no fiefs: only the share of land decides.
            bool rulerBroken = oldKingdom.RulingClan != Clan.PlayerClan && oldKingdom.RulingClan.Fiefs.Count == 0;
            bool rebelsWin = rulerBroken || share >= AmbitionSettings.CivilWarDecisiveShare;
            bool loyalistsWin = claimant.Fiefs.Count == 0 || share <= AmbitionSettings.CivilWarCollapseShare;

            if (!rebelsWin && !loyalistsWin && days >= AmbitionSettings.CivilWarMaxDays)
            {
                // Stalemate: the side holding more land prevails; a tie favours the loyalists.
                rebelsWin = share > 0.5f;
                loyalistsWin = !rebelsWin;
            }

            if (rebelsWin && !GameActions.IsFree(claimant)) return; // wait until the claimant can be seated

            if (rebelsWin) Finish(w, true, oldKingdom, rebel, claimant);
            else if (loyalistsWin) Finish(w, false, oldKingdom, rebel, claimant);
        }

        // ------------------------------------------------------------ resolution

        private void Finish(CivilWar w, bool rebelsWon, Kingdom oldKingdom, Kingdom rebel, Clan claimant)
        {
            // The war stays on the books until the temporary kingdom is empty, so that anyone whose move was
            // postponed (a leader who is a prisoner or in an army) is moved later and never left without a kingdom.
            w.Resolved = true;
            w.RebelsWon = rebelsWon;
            _cooldowns[w.OldKingdomId] = Today();
            Notifier.Audit("civil war decided in " + w.OldKingdomId + ": " + (rebelsWon ? "the rebels won" : "the loyalists won"));

            try
            {
                if (oldKingdom != null && !oldKingdom.IsEliminated)
                {
                    if (rebelsWon && claimant != null) RebelVictory(oldKingdom, rebel, claimant);
                    else LoyalistVictory(oldKingdom, rebel, claimant);
                }
                _owner.ReviewAll();
            }
            catch (Exception e)
            {
                Notifier.Log("civil war resolution", e);
            }

            CleanUp(w);
        }

        /// <summary>Moves anyone still in the temporary kingdom home, then removes that kingdom once it is empty.</summary>
        private void CleanUp(CivilWar w)
        {
            try
            {
                Kingdom rebel = IndependenceSystem.GetKingdom(w.RebelKingdomId);
                Kingdom oldKingdom = IndependenceSystem.GetKingdom(w.OldKingdomId);
                Clan claimant = _owner.GetClan(w.ClaimantClanId);

                if (rebel == null || rebel.IsEliminated)
                {
                    _wars.Remove(w);
                    return;
                }

                bool homeExists = oldKingdom != null && !oldKingdom.IsEliminated;
                w.CleanupTries++;

                foreach (Clan c in rebel.Clans.Where(x => !x.IsEliminated).ToList())
                {
                    if (!homeExists) break;
                    if (c == claimant && !w.RebelsWon) ExileClaimant(c, oldKingdom, oldKingdom.Leader);
                    else GameActions.JoinKingdom(c, oldKingdom, true);
                }

                rebel = IndependenceSystem.GetKingdom(w.RebelKingdomId);
                if (rebel == null || rebel.IsEliminated || !rebel.Clans.Any(c => !c.IsEliminated))
                {
                    GameActions.DestroyKingdom(rebel); // a no-op if it is already gone
                    _wars.Remove(w);
                    return;
                }

                if (w.CleanupTries >= 8)
                {
                    Notifier.Audit("could not empty the temporary kingdom " + rebel.Name + " after 8 tries; leaving it alone");
                    Notifier.Alert("Vassal Ambitions could not dissolve the rebel kingdom " + rebel.Name + "; it has been left as it is.");
                    _wars.Remove(w);
                }
            }
            catch (Exception e)
            {
                Notifier.Log("civil war clean-up", e);
                _wars.Remove(w);
            }
        }

        private void RebelVictory(Kingdom oldKingdom, Kingdom rebel, Clan claimant)
        {
            Clan oldRulingClan = oldKingdom.RulingClan;
            string claimantName = claimant.Leader.Name.ToString();
            string clanName = claimant.Name.ToString();
            string kingdomName = oldKingdom.Name.ToString();
            Clan playerClan = Clan.PlayerClan;

            // Everyone on the rebel side returns to the old kingdom, the claimant last.
            if (rebel != null)
                foreach (Clan c in rebel.Clans.Where(c => c != claimant).ToList()) GameActions.JoinKingdom(c, oldKingdom, true);
            GameActions.JoinKingdom(claimant, oldKingdom, true);

            if (claimant.Kingdom != oldKingdom)
            {
                Notifier.Audit("the claimant " + clanName + " could not be moved into " + kingdomName + "; the crown was not passed");
                Notifier.Alert("The civil war is won, but the crown could not be passed (see actions.log).");
                return;
            }

            if (!GameActions.SetRulingClan(oldKingdom, claimant))
            {
                Notifier.Alert("The civil war was won but the crown could not be passed (see error.log).");
                return;
            }

            _owner.Stats.Record("coup_won");
            Notifier.Alert($"The civil war is over. {claimantName} of {clanName} now rules {kingdomName}.");

            if (oldRulingClan == null || oldRulingClan == claimant) return;

            GameActions.ChangeRelation(oldRulingClan.Leader, claimant.Leader, -AmbitionSettings.CivilWarDeposedRelationPenalty);

            if (oldRulingClan == playerClan)
            {
                Notifier.Audit("the player was deposed as ruler of " + kingdomName);
                if (!AskDeposedPlayer(oldKingdom, claimantName))
                    Notifier.Alert($"You have lost the throne of {kingdomName} to {claimantName}. Your clan remains in the kingdom as a vassal.");
            }
            else if (AmbitionSettings.CivilWarExileDeposed != 0)
            {
                string deposed = oldRulingClan.Name.ToString();
                if (GameActions.LeaveKingdom(oldRulingClan)) Notifier.Say($"The {deposed} have gone into exile.");
            }
        }

        /// <summary>Returns false if the prompt could not be shown (the player then stays a vassal and is told so).</summary>
        private bool AskDeposedPlayer(Kingdom kingdom, string newRulerName)
        {
            if (!_owner.TryReservePrompt()) return false;
            string kingdomId = kingdom.StringId;
            InformationManager.ShowInquiry(new InquiryData(
                "The throne is lost",
                $"{newRulerName} sits on the throne of {kingdom.Name}. You may swear fealty and remain a vassal, or leave and take your chances in exile.",
                true,
                true,
                "Swear fealty",
                "Go into exile",
                () => _owner.ReleasePrompt(),
                () => Notifier.Guard("deposed ruler", () =>
                {
                    _owner.ReleasePrompt();
                    Clan pc = Clan.PlayerClan;
                    Kingdom k = IndependenceSystem.GetKingdom(kingdomId);
                    if (pc != null && k != null && pc.Kingdom == k) GameActions.LeaveKingdom(pc, true); // the player's own choice
                })), true);
            return true;
        }

        private void LoyalistVictory(Kingdom oldKingdom, Kingdom rebel, Clan claimant)
        {
            Hero ruler = oldKingdom.Leader;
            string rulerName = ruler != null ? ruler.Name.ToString() : "the ruler";
            string kingdomName = oldKingdom.Name.ToString();

            // Backers return, with a penalty. This includes the player's clan if it joined the rebels.
            if (rebel != null)
            {
                foreach (Clan c in rebel.Clans.Where(c => c != claimant).ToList())
                {
                    if (GameActions.JoinKingdom(c, oldKingdom, true))
                        GameActions.ChangeRelation(c.Leader, ruler, -AmbitionSettings.CivilWarBackerRelationPenalty);
                }
            }

            if (claimant != null && !claimant.IsEliminated) ExileClaimant(claimant, oldKingdom, ruler);

            _owner.Stats.Record("coup_lost");
            Notifier.Alert($"The civil war is over. {rulerName} has put down the revolt and keeps {kingdomName}.");
        }

        /// <summary>The claimant of a failed claim is exiled (or, if exile is off, returns with a penalty too).</summary>
        private void ExileClaimant(Clan claimant, Kingdom oldKingdom, Hero ruler)
        {
            string claimantName = claimant.Leader != null ? claimant.Leader.Name.ToString() : "The claimant";

            if (AmbitionSettings.CivilWarExileLosers != 0)
            {
                Kingdom refuge = FindRefuge(claimant, oldKingdom);
                bool moved = refuge != null ? GameActions.JoinKingdom(claimant, refuge) : GameActions.LeaveKingdom(claimant);
                if (moved) Notifier.Say(refuge != null
                    ? $"{claimantName} of {claimant.Name} has fled to {refuge.Name}."
                    : $"{claimantName} of {claimant.Name} has been cast out of the realm.");
            }
            else if (GameActions.JoinKingdom(claimant, oldKingdom, true))
            {
                GameActions.ChangeRelation(claimant.Leader, ruler, -AmbitionSettings.CivilWarBackerRelationPenalty * 2);
            }
        }

        /// <summary>Another kingdom the exiled claimant likes well enough to join; never the player's.</summary>
        private static Kingdom FindRefuge(Clan claimant, Kingdom avoid)
        {
            Kingdom best = null;
            int bestRelation = AmbitionSettings.DefectMinRelation - 1;
            foreach (Kingdom k in Kingdom.All)
            {
                if (k == avoid || k.IsEliminated || k.RulingClan == null || k.Leader == null) continue;
                if (k.RulingClan == Clan.PlayerClan || k == claimant.Kingdom) continue;
                if (IsAtCivilWar(k)) continue;

                int relation = claimant.Leader.GetRelation(k.Leader);
                if (relation > bestRelation)
                {
                    bestRelation = relation;
                    best = k;
                }
            }
            return best;
        }

        // ------------------------------------------------------------ reporting

        public string BuildText()
        {
            if (_wars.Count == 0) return "No civil wars are active.";

            var sb = new StringBuilder();
            int today = Today();
            foreach (CivilWar w in _wars)
            {
                Kingdom old = IndependenceSystem.GetKingdom(w.OldKingdomId);
                Kingdom rebel = IndependenceSystem.GetKingdom(w.RebelKingdomId);
                Clan claimant = _owner.GetClan(w.ClaimantClanId);
                if (old == null || rebel == null || claimant == null) continue;

                int rebelFiefs = FiefCount(rebel);
                int loyalFiefs = FiefCount(old);
                sb.AppendLine($"Civil war in {old.Name}: {claimant.Name} ({rebel.Clans.Count} clan(s), {rebelFiefs} fiefs) against the loyalists "
                    + $"({old.Clans.Count} clan(s), {loyalFiefs} fiefs), day {today - w.StartDay}. Rebels win at {(int)(AmbitionSettings.CivilWarDecisiveShare * 100)}% of the fiefs.");
            }
            return sb.ToString();
        }
    }
}
