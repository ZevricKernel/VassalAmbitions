using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace VassalAmbitions
{
    /// <summary>
    /// Scores each ambition for a clan, and works out the discontent it is drifting towards,
    /// from personality, wealth, power and relationships. Pure calculation: it never changes game state.
    /// </summary>
    internal static class AmbitionEvaluator
    {
        /// <summary>
        /// Only AI vassals get ambitions: in a kingdom, not the ruling clan, not the player's clan,
        /// with a living leader.
        /// </summary>
        public static bool IsEligible(Clan clan)
        {
            if (clan == null || clan.IsEliminated || clan.IsBanditFaction || clan.IsMinorFaction) return false;
            if (clan == Clan.PlayerClan) return false;

            Kingdom kingdom = clan.Kingdom;
            if (kingdom == null || kingdom.RulingClan == null || kingdom.RulingClan == clan) return false;
            if (kingdom.Leader == null) return false;
            if (CivilWarSystem.IsAtCivilWar(kingdom)) return false; // both sides of a civil war are left alone

            Hero leader = clan.Leader;
            return leader != null && leader.IsAlive;
        }

        public static int FiefDeficit(Clan clan)
        {
            return Math.Max(0, clan.Tier - AmbitionSettings.FiefTierOffset - clan.Fiefs.Count);
        }

        public static AmbitionAssessment Evaluate(Clan clan)
        {
            var result = new AmbitionAssessment();

            Hero leader = clan.Leader;
            Kingdom kingdom = clan.Kingdom;
            Hero ruler = kingdom.Leader;

            // Personality: each trait level runs from -2 to +2.
            int honor = leader.GetTraitLevel(DefaultTraits.Honor);
            int valor = leader.GetTraitLevel(DefaultTraits.Valor);
            int calculating = leader.GetTraitLevel(DefaultTraits.Calculating);
            int generosity = leader.GetTraitLevel(DefaultTraits.Generosity);
            int mercy = leader.GetTraitLevel(DefaultTraits.Mercy);

            // Relationships: -100 to +100, plus how many other clan leaders are friends.
            int relation = leader.GetRelation(ruler);
            int allies = CountAllies(clan, kingdom);

            // Power: clan tier and fiefs compared with the ruling clan, and the kingdom's wars.
            int tier = clan.Tier;
            int rulerTier = kingdom.RulingClan.Tier;
            int fiefs = clan.Fiefs.Count;
            int deficit = FiefDeficit(clan);
            int wars = GameActions.CountWars(kingdom);

            // Wealth: 0 (poorest in the kingdom) to 1 (richest).
            float wealthPct = WealthPercentile(clan, kingdom);

            // ---------------- ambition scores
            float content = AmbitionSettings.ContentBase
                + honor * AmbitionSettings.ContentPerHonor
                + Math.Max(0, relation) * AmbitionSettings.ContentPerPositiveRelation;

            float moreFiefs = 0f;
            if (deficit > 0)
            {
                moreFiefs = deficit * AmbitionSettings.FiefPerDeficit
                    + Math.Max(0, -relation) * AmbitionSettings.FiefPerHostileRelation;
            }

            float crown = 0f;
            if (tier >= AmbitionSettings.CrownMinTier && calculating >= AmbitionSettings.CrownMinCalculating)
            {
                crown = calculating * AmbitionSettings.CrownPerCalculating
                    + (tier >= rulerTier - 1 ? AmbitionSettings.CrownTierBonus : 0f)
                    + wealthPct * AmbitionSettings.CrownWealthWeight
                    + Math.Max(0, -relation) * AmbitionSettings.CrownPerHostileRelation
                    - honor * AmbitionSettings.CrownPerHonor
                    + Math.Max(0, valor) * AmbitionSettings.CrownPerValor
                    + allies * AmbitionSettings.CrownPerAlly
                    + AmbitionSettings.CrownOffset;
                crown = Math.Max(0f, crown);
            }

            float independence = 0f;
            if (fiefs >= 1)
            {
                independence = -honor * AmbitionSettings.IndependencePerLowHonor
                    + Math.Max(0, -relation) * AmbitionSettings.IndependencePerHostileRelation
                    - Math.Max(0, relation) * AmbitionSettings.IndependencePerPositiveRelation
                    + (fiefs >= AmbitionSettings.IndependenceMinFiefs ? AmbitionSettings.IndependenceFiefBonus : 0f)
                    + Math.Max(0, valor) * AmbitionSettings.IndependencePerValor
                    + DistanceTerm(clan, kingdom)
                    + AmbitionSettings.IndependenceOffset;
                independence = Math.Max(0f, independence);
            }

            // Loyalty overrides inclination: a lord bound to the ruler by friendship, family or marriage sets aside what his
            // own temperament would have him want. Treason is dropped first, land grievances are easier to carry.
            string bondDetail;
            float bond = LoyaltyBond(clan, kingdom, relation, out bondDetail);
            float treasonFactor = Math.Max(0f, 1f - bond * AmbitionSettings.LoyaltyOverrideStrength);
            float landFactor = Math.Max(0f, 1f - bond * AmbitionSettings.LoyaltyOverrideStrength * AmbitionSettings.LoyaltyFiefShare);
            crown *= treasonFactor;
            independence *= treasonFactor;
            moreFiefs *= landFactor;
            result.LoyaltyBond = bond;
            result.LoyaltyDetail = bondDetail;

            result.Scores[(int)AmbitionType.Content] = content;
            result.Scores[(int)AmbitionType.MoreFiefs] = moreFiefs;
            result.Scores[(int)AmbitionType.Crown] = crown;
            result.Scores[(int)AmbitionType.Independence] = independence;

            // ---------------- discontent target
            result.AddDiscontent("baseline", AmbitionSettings.BaseDiscontent);
            if (relation < 0)
                result.AddDiscontent("dislikes the ruler (relation " + relation + ")", -relation * AmbitionSettings.RelationHostileWeight);
            else if (relation > 0)
                result.AddDiscontent("likes the ruler (relation " + relation + ")", -relation * AmbitionSettings.RelationFriendlyWeight);
            if (bond > 0f)
                result.AddDiscontent("loyalty to the ruler (bond " + bond.ToString("F2") + ")", -bond * AmbitionSettings.LoyaltyDiscontentRelief);
            if (deficit > 0)
                result.AddDiscontent("land: " + deficit + " fief(s) short for tier " + tier, deficit * AmbitionSettings.LandDeficitWeight);
            if (honor != 0)
                result.AddDiscontent("honor " + honor, -honor * AmbitionSettings.HonorLoyaltyWeight);
            if (calculating != 0)
                result.AddDiscontent("calculating " + calculating, calculating * AmbitionSettings.CalculatingWeight);
            if (valor != 0)
                result.AddDiscontent("valor " + valor, valor * AmbitionSettings.ValorWeight);
            if (tier >= rulerTier - 1)
                result.AddDiscontent("rivals the ruling clan (tier " + tier + " vs " + rulerTier + ")", AmbitionSettings.PowerPeerWeight);
            if (wars > 0)
                result.AddDiscontent("kingdom at war with " + wars, Math.Min(wars, AmbitionSettings.WarCap) * AmbitionSettings.WarWeight);
            result.AddDiscontent("poverty (wealth percentile " + (int)Math.Round(wealthPct * 100f) + "%)",
                (1f - wealthPct) * AmbitionSettings.PoorWeight);

            result.Facts = "honor " + honor + ", valor " + valor + ", calculating " + calculating
                + ", generosity " + generosity + ", mercy " + mercy
                + "; relation with ruler " + relation + ", allied clan leaders " + allies
                + "; tier " + tier + " (ruling clan " + rulerTier + ")"
                + "; fiefs " + fiefs + " (short by " + deficit + ")"
                + "; wealth percentile " + (int)Math.Round(wealthPct * 100f) + "%"
                + "; kingdom wars " + wars
                + "; loyalty bond " + bond.ToString("F2");

            return result;
        }

        /// <summary>
        /// 0 to 1. Built from the leader's relation with the ruler, his best relation with the ruling clan's other adults,
        /// and a marriage tie to the ruling clan. It only starts to count above LoyaltyMinRelation.
        /// </summary>
        public static float LoyaltyBond(Clan clan, Kingdom kingdom, int relationWithRuler, out string detail)
        {
            float span = Math.Max(1f, 100f - AmbitionSettings.LoyaltyMinRelation);
            float bond = Math.Max(0f, (relationWithRuler - AmbitionSettings.LoyaltyMinRelation) / span);
            string parts = "relation with ruler " + relationWithRuler;

            Hero ruler = kingdom.Leader;
            int bestFamily = int.MinValue;
            foreach (Hero h in kingdom.RulingClan.Heroes)
            {
                if (h == null || h == ruler || !h.IsAlive || h.Age < 18f) continue;
                int relation = clan.Leader.GetRelation(h);
                if (relation > bestFamily) bestFamily = relation;
            }
            if (bestFamily > int.MinValue)
            {
                float family = Math.Max(0f, (bestFamily - AmbitionSettings.LoyaltyMinRelation) / span) * AmbitionSettings.LoyaltyFamilyWeight;
                if (family > 0f)
                {
                    bond += family;
                    parts += ", ruler's family " + bestFamily;
                }
            }

            if (AmbitionBehavior.HasMarriageTie(clan, kingdom.RulingClan))
            {
                bond += AmbitionSettings.LoyaltyMarriageBonus;
                parts += ", marriage tie";
            }

            detail = parts;
            return Math.Max(0f, Math.Min(1f, bond));
        }

        public static float Power(Clan clan)
        {
            return clan.Tier + clan.Fiefs.Count;
        }

        public static int HonorOf(Hero hero)
        {
            return hero.GetTraitLevel(DefaultTraits.Honor);
        }

        /// <summary>
        /// How willing a clan is to back a claim on the throne: relation with the claimant and with the ruler,
        /// the clan's own discontent, how strong the claim is next to the ruling clan, and honor.
        /// </summary>
        public static float BackerScore(Clan claimant, Clan candidate, float candidateDiscontent, float powerRatio, float candidateBond)
        {
            Kingdom kingdom = claimant.Kingdom;
            int relClaimant = claimant.Leader.GetRelation(candidate.Leader);
            int relRuler = candidate.Leader.GetRelation(kingdom.Leader);
            int honor = HonorOf(candidate.Leader);

            return relClaimant * AmbitionSettings.CrownBackerPerClaimantRelation
                - relRuler * AmbitionSettings.CrownBackerPerRulerRelation
                + candidateDiscontent * AmbitionSettings.CrownBackerPerDiscontent
                + (powerRatio - 1f) * AmbitionSettings.CrownBackerStrengthWeight
                - honor * AmbitionSettings.CrownBackerPerHonor
                - candidateBond * AmbitionSettings.CrownBackerLoyaltyPenalty;
        }

        private static int CountAllies(Clan clan, Kingdom kingdom)
        {
            int count = 0;
            foreach (Clan other in kingdom.Clans)
            {
                if (other == clan || other == kingdom.RulingClan || other == Clan.PlayerClan || other.IsEliminated) continue;
                if (other.Leader == null) continue;
                if (clan.Leader.GetRelation(other.Leader) >= AmbitionSettings.AllyMinRelation) count++;
            }
            return count;
        }

        private static float WealthPercentile(Clan clan, Kingdom kingdom)
        {
            int count = 0;
            int richer = 0;
            foreach (Clan other in kingdom.Clans)
            {
                if (other.IsEliminated) continue;
                count++;
                if (other.Gold > clan.Gold) richer++;
            }
            if (count <= 1) return 0.5f;
            return 1f - (float)richer / (count - 1);
        }

        /// <summary>Extra independence pull for clans whose fiefs lie far from the kingdom's centre.</summary>
        private static float DistanceTerm(Clan clan, Kingdom kingdom)
        {
            Settlement centre = kingdom.FactionMidSettlement;
            if (centre == null || clan.Fiefs.Count == 0) return 0f;

            float total = 0f;
            int counted = 0;
            foreach (Town town in clan.Fiefs)
            {
                if (town == null || town.Settlement == null) continue;
                total += GameActions.Distance(town.Settlement, centre);
                counted++;
            }
            if (counted == 0) return 0f;

            float average = total / counted;
            float term = (average - AmbitionSettings.IndependenceDistanceStart) / AmbitionSettings.IndependenceDistanceDivisor;
            return Math.Max(0f, Math.Min(AmbitionSettings.IndependenceDistanceMax, term));
        }
    }
}
