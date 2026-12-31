using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace VassalAmbitions
{
    /// <summary>
    /// Phase 6. Adds three options to the conversation with a clan leader: ask how they feel about their place in the realm,
    /// offer a gift to ease their mind, and promise to stand with a lord who plots against the ruler.
    /// How candid a leader is depends on how they feel about you.
    /// </summary>
    internal sealed class DialogueSystem
    {
        private readonly AmbitionBehavior _owner;

        public DialogueSystem(AmbitionBehavior owner)
        {
            _owner = owner;
        }

        // Conversation tokens: "hero_main_options" is the menu of topics with a lord, "lord_pretalk" returns to it.
        private const string HubToken = "hero_main_options";
        private const string ReturnToken = "lord_pretalk";

        public void Register(CampaignGameStarter starter)
        {
            if (AmbitionSettings.EnableDialogue == 0) return;

            starter.AddPlayerLine("va_ask", HubToken, "va_ask_reply",
                "{=!}Tell me honestly: are you content with your place in the realm?", CanAsk, null);
            starter.AddDialogLine("va_ask_reply_line", "va_ask_reply", "va_options",
                "{=!}{VA_REPLY}", PrepareAskReply, null);

            starter.AddPlayerLine("va_bribe", "va_options", "va_result",
                "{=!}Perhaps a gift would ease your mind. ({VA_BRIBE_COST} denars)", CanBribe, OnBribe);
            starter.AddPlayerLine("va_back", "va_options", "va_result",
                "{=!}If you move against the throne, I will stand with you.", CanBack, OnBack);
            starter.AddPlayerLine("va_never", "va_options", ReturnToken,
                "{=!}Never mind.", () => true, null);

            starter.AddDialogLine("va_result_line", "va_result", ReturnToken,
                "{=!}{VA_REPLY}", () => true, null);
        }

        // ------------------------------------------------------------ who we are talking to

        private static Hero Partner()
        {
            return Hero.OneToOneConversationHero;
        }

        private Clan PartnerClan(out ClanAmbitionRecord record)
        {
            record = null;
            Hero h = Partner();
            if (h == null || h == Hero.MainHero) return null;

            Clan clan = h.Clan;
            if (clan == null || clan.Leader != h || !AmbitionEvaluator.IsEligible(clan)) return null;

            record = _owner.GetRecord(clan.StringId);
            return record != null ? clan : null;
        }

        private static void SetReply(string text)
        {
            MBTextManager.SetTextVariable("VA_REPLY", text);
        }

        private static int BribeCost(Clan clan)
        {
            return AmbitionSettings.BribeCostPerTier * Math.Max(1, clan.Tier);
        }

        // ------------------------------------------------------------ ask

        private bool CanAsk()
        {
            return Notifier.Guard("dialogue: ask", () => { ClanAmbitionRecord r; return PartnerClan(out r) != null; }, false);
        }

        private bool PrepareAskReply()
        {
            return Notifier.Guard("dialogue: reply", () =>
            {
                ClanAmbitionRecord r;
                Clan clan = PartnerClan(out r);
                if (clan == null) return false;

                SetReply(BuildAskReply(clan, r));
                return true;
            }, false);
        }

        /// <summary>What the leader says. Content leaders say so; others open up only if they trust the player or are about to act.</summary>
        private static string BuildAskReply(Clan clan, ClanAmbitionRecord r)
        {
            if (r.Ambition == AmbitionType.Content)
            {
                if (r.Bond >= 0.5f && clan.Kingdom.Leader != null)
                    return "My loyalty to " + clan.Kingdom.Leader.Name + " is not in question.";
                return "I have no complaint. I know my place and I am satisfied with it.";
            }

            int relation = clan.Leader.GetRelation(Hero.MainHero);
            bool candid = relation >= AmbitionSettings.RevealMinRelation || r.Stage == AmbitionStage.Action;
            if (!candid) return "That is not a question I will answer for you.";

            switch (r.Ambition)
            {
                case AmbitionType.MoreFiefs:
                    switch (r.Stage)
                    {
                        case AmbitionStage.QuietWish: return "I would not say no to more land, but I am a patient man.";
                        case AmbitionStage.OpenGrievance: return "My clan is crowded into too few holdings, and others have been favoured over us.";
                        case AmbitionStage.Plotting: return "I have asked for land for long enough. My patience is nearly spent.";
                        default: return "I am done asking. If land is not given, I will take my banner elsewhere.";
                    }
                case AmbitionType.Independence:
                    switch (r.Stage)
                    {
                        case AmbitionStage.QuietWish: return "Sometimes I think my people would do well to govern themselves.";
                        case AmbitionStage.OpenGrievance: return "We are far from the throne, and the throne remembers us only at tax time.";
                        case AmbitionStage.Plotting: return "I know of others who think as I do. That is all I will say.";
                        default: return "We will be free, one way or another.";
                    }
                default:
                    switch (r.Stage)
                    {
                        case AmbitionStage.QuietWish: return "The best man should rule. That is all I will say.";
                        case AmbitionStage.OpenGrievance: return "Our ruler's judgement leaves much to be desired, and I am not the only one who thinks so.";
                        case AmbitionStage.Plotting: return "Wiser heads than his could sit on that throne. I will say no more.";
                        default: return "The throne will change hands, and soon.";
                    }
            }
        }

        // ------------------------------------------------------------ bribe

        private bool CanBribe()
        {
            return Notifier.Guard("dialogue: can bribe", () =>
            {
                ClanAmbitionRecord r;
                Clan clan = PartnerClan(out r);
                if (clan == null || r.Ambition == AmbitionType.Content) return false;

                int cost = BribeCost(clan);
                if (Hero.MainHero.Gold < cost) return false;

                MBTextManager.SetTextVariable("VA_BRIBE_COST", cost.ToString());
                return true;
            }, false);
        }

        private void OnBribe()
        {
            Notifier.Guard("dialogue: bribe", () =>
            {
                ClanAmbitionRecord r;
                Clan clan = PartnerClan(out r);
                if (clan == null) { SetReply("..."); return; }

                int today = (int)CampaignTime.Now.ToDays;
                int cost = BribeCost(clan);

                if (r.LastBribeDay > 0 && today - r.LastBribeDay < AmbitionSettings.BribeCooldownDays)
                {
                    SetReply("You have been generous already. Let it be, for now.");
                    return;
                }

                if (AmbitionEvaluator.HonorOf(clan.Leader) >= 1)
                {
                    GameActions.ChangeRelation(clan.Leader, Hero.MainHero, -AmbitionSettings.BribeInsultRelation);
                    SetReply("Do you take me for a hireling? Keep your coin.");
                    return;
                }

                if (!GameActions.PayGold(Hero.MainHero, clan.Leader, cost)) { SetReply("..."); return; }

                r.LastBribeDay = today;
                _owner.AdjustDiscontent(r, -AmbitionSettings.BribeDiscontentDrop);
                GameActions.ChangeRelation(clan.Leader, Hero.MainHero, AmbitionSettings.BribeRelationGain);
                _owner.Stats.Record("bribe");
                SetReply("A generous gesture. I will think kindly of it.");
            });
        }

        // ------------------------------------------------------------ back

        private bool CanBack()
        {
            return Notifier.Guard("dialogue: can back", () =>
            {
                ClanAmbitionRecord r;
                Clan clan = PartnerClan(out r);
                if (clan == null || r.PlayerBacked) return false;
                if (r.Ambition != AmbitionType.Independence && r.Ambition != AmbitionType.Crown) return false;
                if (r.Stage < AmbitionStage.OpenGrievance) return false;

                // Only a vassal of the same kingdom can stand with them. A ruler has nothing to back.
                Clan pc = Clan.PlayerClan;
                return pc != null && pc.Kingdom == clan.Kingdom && clan.Kingdom.RulingClan != pc;
            }, false);
        }

        private void OnBack()
        {
            Notifier.Guard("dialogue: back", () =>
            {
                ClanAmbitionRecord r;
                Clan clan = PartnerClan(out r);
                if (clan == null) { SetReply("..."); return; }

                r.PlayerBacked = true;
                _owner.Independence.SetPlayerBacks(clan.StringId);
                GameActions.ChangeRelation(clan.Leader, Hero.MainHero, AmbitionSettings.BackRelationGain);
                _owner.AdjustDiscontent(r, AmbitionSettings.BackDiscontentRise);
                _owner.Stats.Record("backed");
                SetReply("Then we understand each other. When the time comes, I will remember who stood with me.");
            });
        }
    }
}
