using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    /// <summary>
    /// A text overview of the player's vassals: how restless each one is. A lord's actual ambition is shown only if
    /// they have spoken of it openly or trust the player. (A full graphical screen is planned for a later version.)
    /// </summary>
    internal static class Overview
    {
        public static void Show(AmbitionBehavior owner)
        {
            InformationManager.ShowInquiry(new InquiryData(
                "Vassal overview",
                BuildText(owner),
                true,
                false,
                "Close",
                "",
                null,
                null), false);
        }

        public static string BuildText(AmbitionBehavior owner)
        {
            Clan pc = Clan.PlayerClan;
            Kingdom kingdom = pc != null ? pc.Kingdom : null;
            if (kingdom == null) return "You do not belong to a kingdom, so there are no vassals to watch.";

            var sb = new StringBuilder();
            sb.AppendLine("Vassals of " + kingdom.Name + ":");

            var rows = owner.Records
                .Where(r => r.KingdomId == kingdom.StringId)
                .OrderByDescending(r => r.Discontent)
                .ToList();

            if (rows.Count == 0) sb.AppendLine("  none that are tracked.");
            foreach (ClanAmbitionRecord r in rows)
            {
                Clan clan = owner.GetClan(r.ClanId);
                if (clan == null) continue;
                sb.AppendLine("  " + clan.Name + " (" + clan.Leader.Name + "): " + Mood(clan, r));
            }

            string plots = owner.BuildMovementsText();
            if (plots != "No plots are active.")
            {
                sb.AppendLine();
                sb.AppendLine("Plots you have heard of:");
                sb.Append(plots);
            }
            string wars = owner.CivilWars.BuildText();
            if (wars != "No civil wars are active.")
            {
                sb.AppendLine();
                sb.Append(wars);
            }
            return sb.ToString();
        }

        private static string Mood(Clan clan, ClanAmbitionRecord r)
        {
            if (r.Ambition == AmbitionType.Content) return "content";

            string mood;
            switch (r.Stage)
            {
                case AmbitionStage.OpenGrievance: mood = "grumbling"; break;
                case AmbitionStage.Plotting: mood = "plotting"; break;
                case AmbitionStage.Action: mood = "on the brink"; break;
                default: mood = "calm"; break;
            }

            int relation = clan.Leader.GetRelation(Hero.MainHero);
            bool known = r.Stage >= AmbitionStage.OpenGrievance || relation >= AmbitionSettings.RevealMinRelation;
            if (!known) return mood;

            string want;
            switch (r.Ambition)
            {
                case AmbitionType.MoreFiefs: want = "wants more land"; break;
                case AmbitionType.Independence: want = "wants independence"; break;
                default: want = "has eyes on the throne"; break;
            }
            return mood + ", " + want;
        }
    }
}
