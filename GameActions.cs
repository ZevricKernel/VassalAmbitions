using System;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;

namespace VassalAmbitions
{
    /// <summary>
    /// Every call that changes the game world, or that reads from an API likely to differ between game builds,
    /// lives here. If a game update breaks the build, this is the file to fix.
    /// </summary>
    internal static class GameActions
    {
        /// <summary>
        /// A clan is moved between kingdoms only when that is safe: its leader is alive and free, and not marching in an army.
        /// If not, the move is postponed (callers treat that as "could not do it now" and try again later).
        /// </summary>
        public static bool IsFree(Clan clan)
        {
            return CanMove(clan, "check", true);
        }

        private static bool CanMove(Clan clan, string what, bool quiet = false)
        {
            Hero leader = clan != null ? clan.Leader : null;
            if (leader == null || !leader.IsAlive)
            {
                if (!quiet) Notifier.Audit("skipped " + what + ": no living leader");
                return false;
            }
            if (leader.IsPrisoner)
            {
                if (!quiet) Notifier.Audit("skipped " + what + " for " + clan.Name + ": leader is a prisoner");
                return false;
            }
            MobileParty party = leader.PartyBelongedTo;
            if (party != null && party.Army != null)
            {
                if (!quiet) Notifier.Audit("skipped " + what + " for " + clan.Name + ": leader is in an army");
                return false;
            }
            return true;
        }

        public static float Distance(Settlement a, Settlement b)
        {
            return a.GatePosition.Distance(b.GatePosition);
        }

        public static int CountWars(Kingdom kingdom)
        {
            int count = 0;
            foreach (Kingdom other in Kingdom.All)
            {
                if (other == kingdom || other.IsEliminated) continue;
                if (kingdom.IsAtWarWith(other)) count++;
            }
            return count;
        }

        public static void ChangeRelation(Hero a, Hero b, int amount)
        {
            if (a == null || b == null || a == b || amount == 0) return;
            try
            {
                Notifier.Audit("relation " + a.Name + " / " + b.Name + " by " + amount);
                ChangeRelationAction.ApplyRelationChangeBetweenHeroes(a, b, amount, false);
            }
            catch (Exception e)
            {
                Notifier.Log("ChangeRelation", e);
            }
        }

        public static bool GiftSettlement(Settlement settlement, Hero newOwner)
        {
            try
            {
                if (settlement == null || newOwner == null || settlement.IsUnderSiege) return false;
                Notifier.Audit("gift settlement " + settlement.Name + " to " + newOwner.Name);
                ChangeOwnerOfSettlementAction.ApplyByGift(settlement, newOwner);
                return true;
            }
            catch (Exception e)
            {
                Notifier.Log("GiftSettlement", e);
                return false;
            }
        }

        /// <summary>Moves a clan into a kingdom, taking it out of its current one first if needed. Its fiefs go with it.</summary>
        public static bool JoinKingdom(Clan clan, Kingdom kingdom, bool allowPlayer = false)
        {
            try
            {
                if (clan == Clan.PlayerClan && !allowPlayer)
                {
                    Notifier.Audit("refused to move the player's clan into " + kingdom.Name);
                    return false;
                }
                if (!CanMove(clan, "join " + kingdom.Name)) return false;
                Notifier.Audit("join kingdom: " + clan.Name + " -> " + kingdom.Name);
                CallJoinToKingdom(clan, kingdom);
                return clan.Kingdom == kingdom;
            }
            catch (Exception e)
            {
                Notifier.Log("JoinKingdom", e);
                return false;
            }
        }

        /// <summary>
        /// ChangeKingdomAction.ApplyByJoinToKingdom has a different parameter list in different game builds
        /// (this one takes a CampaignTime), so it is called by reflection: clan and kingdom are passed by type,
        /// notification flags are switched off, and any other parameter gets the game's own default.
        /// </summary>
        private static void CallJoinToKingdom(Clan clan, Kingdom kingdom)
        {
            MethodInfo method = typeof(ChangeKingdomAction)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == "ApplyByJoinToKingdom")
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
            if (method == null) throw new MissingMethodException("ChangeKingdomAction.ApplyByJoinToKingdom was not found");

            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];
            bool clanUsed = false;
            bool kingdomUsed = false;

            for (int i = 0; i < parameters.Length; i++)
            {
                ParameterInfo p = parameters[i];
                Type t = p.ParameterType;

                if (t == typeof(Clan) && !clanUsed) { args[i] = clan; clanUsed = true; }
                else if (t == typeof(Kingdom) && !kingdomUsed) { args[i] = kingdom; kingdomUsed = true; }
                else if (t == typeof(bool)) args[i] = false;
                else if (p.HasDefaultValue) args[i] = p.DefaultValue;
                else if (t == typeof(CampaignTime)) args[i] = CampaignTime.Now;
                else if (t.IsValueType) args[i] = Activator.CreateInstance(t);
                else args[i] = null;
            }

            Notifier.Audit("  calling " + method.Name + "(" + string.Join(", ", parameters.Select((p, i) => p.ParameterType.Name + "=" + (args[i] != null ? args[i].ToString() : "null"))) + ")");
            method.Invoke(null, args);
        }

        /// <summary>Founds a new kingdom ruled by the given clan. Returns it, or null if it failed.</summary>
        public static Kingdom CreateKingdom(Clan founder, string name)
        {
            try
            {
                if (!CanMove(founder, "found a kingdom")) return null;
                if (founder.Culture == null || founder.Banner == null)
                {
                    Notifier.Audit("skipped founding a kingdom for " + founder.Name + ": no culture or banner");
                    return null;
                }
                Notifier.Audit("create kingdom '" + name + "' for " + founder.Name);
                TextObject text = new TextObject("{=!}" + name);
                Campaign.Current.KingdomManager.CreateKingdom(text, text, founder.Culture, founder);

                // If the game build's CreateKingdom has a different signature, the manual route is:
                //   Kingdom k = Kingdom.CreateKingdom("va_" + founder.StringId);
                //   k.InitializeKingdom(text, text, founder.Culture, founder.Banner, founder.Color, founder.Color2,
                //       founder.HomeSettlement, text, text, text);
                //   ChangeKingdomAction.ApplyByCreateKingdom(founder, k, false);

                return founder.Kingdom;
            }
            catch (Exception e)
            {
                Notifier.Log("CreateKingdom", e);
                return null;
            }
        }

        public static bool LeaveKingdom(Clan clan, bool allowPlayer = false)
        {
            try
            {
                if (clan == Clan.PlayerClan && !allowPlayer)
                {
                    Notifier.Audit("refused to take the player's clan out of its kingdom");
                    return false;
                }
                if (!CanMove(clan, "leave kingdom")) return false;
                Notifier.Audit("leave kingdom: " + clan.Name);
                ChangeKingdomAction.ApplyByLeaveKingdom(clan, false);
                return clan.Kingdom == null;
            }
            catch (Exception e)
            {
                Notifier.Log("LeaveKingdom", e);
                return false;
            }
        }

        public static void DestroyKingdom(Kingdom kingdom)
        {
            try
            {
                if (kingdom != null && !kingdom.IsEliminated && kingdom.Clans.Any(c => !c.IsEliminated))
                {
                    // Never destroy a kingdom that still has clans in it (that would leave them with no kingdom at all).
                    Notifier.Audit("did not destroy " + kingdom.Name + ": it still has clans");
                    return;
                }
                if (kingdom != null && !kingdom.IsEliminated)
                {
                    Notifier.Audit("destroy kingdom " + kingdom.Name);
                    DestroyKingdomAction.Apply(kingdom);
                }
            }
            catch (Exception e)
            {
                Notifier.Log("DestroyKingdom", e);
            }
        }

        public static bool SetRulingClan(Kingdom kingdom, Clan clan)
        {
            try
            {
                Notifier.Audit("set ruling clan of " + kingdom.Name + " to " + clan.Name);
                ChangeRulingClanAction.Apply(kingdom, clan);
                return kingdom.RulingClan == clan;
            }
            catch (Exception e)
            {
                Notifier.Log("SetRulingClan", e);
                return false;
            }
        }

        public static bool PayGold(Hero giver, Hero recipient, int amount)
        {
            try
            {
                Notifier.Audit("pay " + amount + " gold " + giver.Name + " -> " + recipient.Name);
                GiveGoldAction.ApplyBetweenCharacters(giver, recipient, amount, true);
                return true;
            }
            catch (Exception e)
            {
                Notifier.Log("PayGold", e);
                return false;
            }
        }

        public static void DeclareWar(IFaction a, IFaction b)
        {
            try
            {
                if (!a.IsAtWarWith(b))
                {
                    Notifier.Audit("declare war " + a.Name + " on " + b.Name);
                    DeclareWarAction.ApplyByDefault(a, b);
                }
            }
            catch (Exception e)
            {
                Notifier.Log("DeclareWar", e);
            }
        }
    }
}
