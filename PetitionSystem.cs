using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    /// <summary>
    /// Phase 3. Clans that want more land petition the ruler. An AI ruler grants or refuses by itself;
    /// a player ruler is asked to grant, promise or refuse. Refusals and broken promises cost relation and
    /// raise discontent, and a clan that reaches the action stage defects to another kingdom.
    /// </summary>
    internal sealed class PetitionSystem
    {
        private readonly AmbitionBehavior _owner;

        public PetitionSystem(AmbitionBehavior owner)
        {
            _owner = owner;
        }

        // ------------------------------------------------------------ weekly

        public void WeeklyUpdate()
        {
            int today = (int)CampaignTime.Now.ToDays;
            int defections = 0;

            foreach (ClanAmbitionRecord r in _owner.Records.ToList())
            {
                Clan clan = _owner.GetClan(r.ClanId);
                if (clan == null || !AmbitionEvaluator.IsEligible(clan)) continue;

                CheckPromise(clan, r, today);
                if (r.Ambition != AmbitionType.MoreFiefs) continue;

                if (AmbitionSettings.EnablePetitions != 0) MaybePetition(clan, r, today);

                // Defection only follows a petition, so the player always sees the request first.
                if (AmbitionSettings.EnableDefection != 0
                    && _owner.Stats.CountThisYear("defection") < AmbitionSettings.MaxDefectionsPerYear
                    && r.Stage == AmbitionStage.Action
                    && r.LastPetitionDay > 0
                    && r.PromiseDeadlineDay == 0
                    && defections < AmbitionSettings.MaxDefectionsPerWeek)
                {
                    if (TryDefect(clan, r)) defections++;
                }
            }
        }

        // ------------------------------------------------------------ promises

        private void CheckPromise(Clan clan, ClanAmbitionRecord r, int today)
        {
            if (r.PromiseDeadlineDay <= 0) return;

            Hero ruler = clan.Kingdom.Leader;
            bool visible = Notifier.PlayerCares(clan.Kingdom);

            if (clan.Fiefs.Count > r.PromiseBaseline)
            {
                r.PromiseDeadlineDay = 0;
                r.PromiseBaseline = 0;
                r.LastFiefCount = clan.Fiefs.Count;
                GameActions.ChangeRelation(clan.Leader, ruler, AmbitionSettings.PromiseKeptRelation);
                _owner.AdjustDiscontent(r, -AmbitionSettings.PromiseKeptDiscontentDrop);
                if (visible) Notifier.Say($"{clan.Leader.Name} of {clan.Name} is pleased that the promise of land was kept.");
            }
            else if (today >= r.PromiseDeadlineDay)
            {
                r.PromiseDeadlineDay = 0;
                r.PromiseBaseline = 0;
                r.LastPetitionDay = today;
                _owner.Stats.Record("promise_broken");
                GameActions.ChangeRelation(clan.Leader, ruler, -AmbitionSettings.BrokenPromiseRelation);
                _owner.AdjustDiscontent(r, AmbitionSettings.BrokenPromiseDiscontent);
                if (visible) Notifier.Warn($"{clan.Leader.Name} of {clan.Name} is furious: the promise of land was broken.");
            }
        }

        // ------------------------------------------------------------ petitions

        private void MaybePetition(Clan clan, ClanAmbitionRecord r, int today)
        {
            if (r.Stage < AmbitionStage.OpenGrievance) return;
            if (r.PromiseDeadlineDay > 0) return;
            if (r.LastPetitionDay > 0 && today - r.LastPetitionDay < AmbitionSettings.PetitionCooldownDays) return;
            if (AmbitionEvaluator.FiefDeficit(clan) <= 0) return;

            FilePetition(clan, r, today);
        }

        /// <summary>Console helper: files a petition now, whatever the clan's state.</summary>
        public string ForcePetition(Clan clan, ClanAmbitionRecord r)
        {
            int today = (int)CampaignTime.Now.ToDays;
            if (r.PromiseDeadlineDay > 0) return "That clan is waiting on a promise.";
            if (!FilePetition(clan, r, today)) return "Another prompt is already open; answer it first.";
            return "Petition filed by " + clan.Name + ".";
        }

        private bool FilePetition(Clan clan, ClanAmbitionRecord r, int today)
        {
            Kingdom kingdom = clan.Kingdom;
            if (kingdom.RulingClan == Clan.PlayerClan)
            {
                if (!_owner.TryReservePrompt()) return false; // try again next week
                r.LastPetitionDay = today;
                _owner.Stats.Record("petition");
                ShowPlayerPetition(clan, r);
            }
            else
            {
                r.LastPetitionDay = today;
                _owner.Stats.Record("petition");
                ResolveByAi(clan, r);
            }
            return true;
        }

        // ------------------------------------------------------------ AI ruler

        private void ResolveByAi(Clan clan, ClanAmbitionRecord r)
        {
            Kingdom kingdom = clan.Kingdom;
            Settlement offer = PickAiGrant(kingdom.RulingClan, kingdom);

            if (offer != null)
            {
                int relation = clan.Leader.GetRelation(kingdom.Leader);
                float chance = AmbitionSettings.AiGrantBaseChance + relation * AmbitionSettings.AiGrantPerRelation;
                chance = Math.Max(AmbitionSettings.AiGrantMinChance, Math.Min(AmbitionSettings.AiGrantMaxChance, chance));
                if (MBRandom.RandomFloat < chance)
                {
                    Grant(clan, r, offer);
                    return;
                }
            }
            Refuse(clan, r);
        }

        /// <summary>The ruling clan gives up a fief only if it holds more than its tier expects, and never its capital.</summary>
        private static Settlement PickAiGrant(Clan rulingClan, Kingdom kingdom)
        {
            int expected = Math.Max(1, rulingClan.Tier - AmbitionSettings.FiefTierOffset);
            if (rulingClan.Fiefs.Count <= expected) return null;

            Settlement best = null;
            float bestScore = float.MaxValue;
            foreach (Town town in rulingClan.Fiefs)
            {
                Settlement s = town.Settlement;
                if (s == null || s == kingdom.FactionMidSettlement || s.IsUnderSiege) continue;

                // Castles first, then the least prosperous.
                float score = town.Prosperity + (s.IsTown ? 5000f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = s;
                }
            }
            return best;
        }

        // ------------------------------------------------------------ player ruler

        private void ShowPlayerPetition(Clan clan, ClanAmbitionRecord r)
        {
            Settlement offer = PickPlayerGrant(clan);
            int relation = clan.Leader.GetRelation(Hero.MainHero);

            string text = $"{clan.Leader.Name} of the {clan.Name} holds {clan.Fiefs.Count} fief(s) for a clan of tier {clan.Tier} "
                + $"and asks you for more land. Their discontent is {r.Discontent:F0} and their relation with you is {relation}.";
            if (offer != null) text += $"\n\nYou could grant them {offer.Name}.";
            else text += "\n\nYou have no fief you can spare to grant right now.";

            bool canGrant = offer != null;
            string grantLabel = canGrant ? "Grant " + offer.Name : "Grant";
            string otherLabel = canGrant ? "Other..." : "Respond";
            string id = clan.StringId;

            InformationManager.ShowInquiry(new InquiryData(
                "Petition for land",
                text,
                canGrant,
                true,
                grantLabel,
                otherLabel,
                () => Notifier.Guard("petition grant", () => OnPlayerGrant(id, offer)),
                () => Notifier.Guard("petition options", () => ShowPromiseOrRefuse(id))), true);
        }

        private void ShowPromiseOrRefuse(string clanId)
        {
            Clan clan = _owner.GetClan(clanId);
            if (clan == null) { _owner.ReleasePrompt(); return; }

            string text = $"You can promise {clan.Leader.Name} land within {AmbitionSettings.PromiseDays} days, "
                + "which keeps them patient. If they have no new fief by then, the broken promise will cost you dearly. "
                + "Or you can refuse outright.";

            InformationManager.ShowInquiry(new InquiryData(
                "Petition for land",
                text,
                true,
                true,
                "Promise",
                "Refuse",
                () => Notifier.Guard("petition promise", () => OnPlayerPromise(clanId)),
                () => Notifier.Guard("petition refuse", () => OnPlayerRefuse(clanId))), true);
        }

        private void OnPlayerGrant(string clanId, Settlement settlement)
        {
            _owner.ReleasePrompt();
            Clan clan = _owner.GetClan(clanId);
            ClanAmbitionRecord r = _owner.GetRecord(clanId);
            if (clan == null || r == null || !AmbitionEvaluator.IsEligible(clan)) return;

            if (settlement == null || settlement.OwnerClan != Clan.PlayerClan)
            {
                Notifier.Warn("You no longer hold that fief; the petition is left unanswered.");
                return;
            }
            Grant(clan, r, settlement);
        }

        private void OnPlayerPromise(string clanId)
        {
            _owner.ReleasePrompt();
            Clan clan = _owner.GetClan(clanId);
            ClanAmbitionRecord r = _owner.GetRecord(clanId);
            if (clan == null || r == null || !AmbitionEvaluator.IsEligible(clan)) return;

            r.PromiseDeadlineDay = (int)CampaignTime.Now.ToDays + AmbitionSettings.PromiseDays;
            r.PromiseBaseline = clan.Fiefs.Count;
            GameActions.ChangeRelation(clan.Leader, clan.Kingdom.Leader, AmbitionSettings.PromiseRelationGain);
            _owner.AdjustDiscontent(r, -AmbitionSettings.PromiseDiscontentDrop);
            Notifier.Say($"You promised {clan.Leader.Name} of {clan.Name} land within {AmbitionSettings.PromiseDays} days.");
        }

        private void OnPlayerRefuse(string clanId)
        {
            _owner.ReleasePrompt();
            Clan clan = _owner.GetClan(clanId);
            ClanAmbitionRecord r = _owner.GetRecord(clanId);
            if (clan == null || r == null || !AmbitionEvaluator.IsEligible(clan)) return;
            Refuse(clan, r);
        }

        /// <summary>One of the player's own fiefs: a castle if possible, near the petitioner. Keeps at least one fief.</summary>
        private static Settlement PickPlayerGrant(Clan petitioner)
        {
            Clan playerClan = Clan.PlayerClan;
            if (playerClan == null || playerClan.Fiefs.Count < 2) return null;

            Settlement reference = petitioner.Leader != null ? petitioner.Leader.HomeSettlement : null;
            Settlement best = null;
            float bestScore = float.MaxValue;

            foreach (Town town in playerClan.Fiefs)
            {
                Settlement s = town.Settlement;
                if (s == null || s.IsUnderSiege) continue;

                float score = reference != null ? GameActions.Distance(s, reference) : town.Prosperity;
                if (s.IsTown) score += 150f; // prefer to give up a castle
                if (score < bestScore)
                {
                    bestScore = score;
                    best = s;
                }
            }
            return best;
        }

        // ------------------------------------------------------------ outcomes

        private void Grant(Clan clan, ClanAmbitionRecord r, Settlement settlement)
        {
            Hero ruler = clan.Kingdom.Leader;
            if (!GameActions.GiftSettlement(settlement, clan.Leader)) return;

            r.LastFiefCount = clan.Fiefs.Count; // so the gain is not counted twice as an event
            _owner.Stats.Record("grant");
            GameActions.ChangeRelation(clan.Leader, ruler, AmbitionSettings.GrantRelationGain);
            _owner.AdjustDiscontent(r, -AmbitionSettings.GrantDiscontentDrop);

            if (Notifier.PlayerCares(clan.Kingdom))
                Notifier.Say($"{ruler.Name} granted {settlement.Name} to {clan.Leader.Name} of {clan.Name}.");
        }

        private void Refuse(Clan clan, ClanAmbitionRecord r)
        {
            Hero ruler = clan.Kingdom.Leader;
            _owner.Stats.Record("refusal");
            GameActions.ChangeRelation(clan.Leader, ruler, -AmbitionSettings.RefuseRelationPenalty);
            _owner.AdjustDiscontent(r, AmbitionSettings.RefuseDiscontentRise);

            if (Notifier.PlayerCares(clan.Kingdom))
                Notifier.Warn($"{clan.Leader.Name} of {clan.Name} was refused the land they asked for.");
        }

        // ------------------------------------------------------------ defection

        private bool TryDefect(Clan clan, ClanAmbitionRecord r)
        {
            Kingdom home = clan.Kingdom;
            Kingdom best = null;
            int bestRelation = AmbitionSettings.DefectMinRelation - 1;

            foreach (Kingdom k in Kingdom.All)
            {
                if (k == home || k.IsEliminated || k.RulingClan == null || k.Leader == null) continue;
                if (k.RulingClan == Clan.PlayerClan) continue; // never pull a clan into the player's kingdom

                int relation = clan.Leader.GetRelation(k.Leader);
                if (relation > bestRelation)
                {
                    bestRelation = relation;
                    best = k;
                }
            }
            if (best == null) return false;

            string leaderName = clan.Leader.Name.ToString();
            string clanName = clan.Name.ToString();
            string homeName = home.Name.ToString();
            string bestName = best.Name.ToString();

            if (!GameActions.JoinKingdom(clan, best)) return false;
            _owner.Stats.Record("defection");

            if (Notifier.PlayerCares(home) || Notifier.PlayerCares(best))
                Notifier.Alert($"{leaderName} of {clanName} has abandoned {homeName} for {bestName}, tired of waiting for land.");
            return true;
        }
    }
}
