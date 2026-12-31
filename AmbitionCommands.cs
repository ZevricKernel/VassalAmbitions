using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    /// <summary>
    /// Console commands (open the in-game console, then type e.g. vassal_ambitions.list).
    /// Clan names can be partial and may contain spaces.
    /// </summary>
    public static class AmbitionCommands
    {
        private const string NotReady = "Load or start a campaign first.";

        /// <summary>Runs a command; a failure is logged and shown as text instead of crashing the game.</summary>
        private static string Run(string name, Func<AmbitionBehavior, string> command)
        {
            try
            {
                if (Campaign.Current == null || AmbitionBehavior.Instance == null) return NotReady;
                return command(AmbitionBehavior.Instance);
            }
            catch (Exception e)
            {
                Notifier.Log("command " + name, e);
                return "That command failed: " + e.Message;
            }
        }

        private static string Join(List<string> args, int skipLast)
        {
            if (args == null) return "";
            return string.Join(" ", args.Take(args.Count - skipLast));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("list", "vassal_ambitions")]
        public static string ListAmbitions(List<string> args)
        {
            return Run("list", b => b.BuildListText());
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("explain", "vassal_ambitions")]
        public static string ExplainAmbition(List<string> args)
        {
            return Run("explain", b => b.BuildExplainText(Join(args, 0)));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("review", "vassal_ambitions")]
        public static string ReviewNow(List<string> args)
        {
            return Run("review", b => "Review complete. Tracking " + b.ForceReview() + " vassal clans.");
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("reload", "vassal_ambitions")]
        public static string ReloadSettings(List<string> args)
        {
            try
            {
                if (AmbitionSettings.ManagedExternally)
                    return "The settings are managed by the Mod Configuration Menu. Change them under Mod Options > Vassal Ambitions.";

                string problem = SettingsFile.LoadOrCreate();
                if (problem != null) return problem;
                if (Campaign.Current != null && AmbitionBehavior.Instance != null) AmbitionBehavior.Instance.ForceReview();
                return "Settings reloaded from " + SettingsFile.FilePath();
            }
            catch (Exception e)
            {
                Notifier.Log("command reload", e);
                return "That command failed: " + e.Message;
            }
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("movements", "vassal_ambitions")]
        public static string Movements(List<string> args)
        {
            return Run("movements", b => b.BuildMovementsText());
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("set_ambition", "vassal_ambitions")]
        public static string SetAmbition(List<string> args)
        {
            if (args == null || args.Count < 2) return "Usage: vassal_ambitions.set_ambition <clan name> <content|fiefs|crown|independence>";
            return Run("set_ambition", b => b.SetAmbition(Join(args, 1), args[args.Count - 1]));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("set_discontent", "vassal_ambitions")]
        public static string SetDiscontent(List<string> args)
        {
            float value = 0f;
            if (args == null || args.Count < 2
                || !float.TryParse(args[args.Count - 1], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return "Usage: vassal_ambitions.set_discontent <clan name> <0-100>";
            float v = value;
            return Run("set_discontent", b => b.SetDiscontent(Join(args, 1), v));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("unfreeze", "vassal_ambitions")]
        public static string Unfreeze(List<string> args)
        {
            return Run("unfreeze", b => b.Unfreeze(Join(args, 0)));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("petition", "vassal_ambitions")]
        public static string Petition(List<string> args)
        {
            return Run("petition", b => b.ForcePetition(Join(args, 0)));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("diplomacy", "vassal_ambitions")]
        public static string DiplomacyReport(List<string> args)
        {
            return Run("diplomacy", b => b.BuildDiplomacyReport());
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("dip_start", "vassal_ambitions")]
        public static string DiplomacyStart(List<string> args)
        {
            return Run("dip_start", b => b.DiplomacyLink.StartRebellion(Join(args, 0)));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("coup", "vassal_ambitions")]
        public static string Coup(List<string> args)
        {
            return Run("coup", b => b.ForceCoup(Join(args, 0)));
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("civilwars", "vassal_ambitions")]
        public static string CivilWars(List<string> args)
        {
            return Run("civilwars", b => b.BuildCivilWarText());
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("stats", "vassal_ambitions")]
        public static string Stats(List<string> args)
        {
            return Run("stats", b => b.BuildStatsText());
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("overview", "vassal_ambitions")]
        public static string ShowOverview(List<string> args)
        {
            return Run("overview", b => { b.ShowOverview(); return "Overview opened."; });
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("rebel", "vassal_ambitions")]
        public static string Rebel(List<string> args)
        {
            return Run("rebel", b => b.ForceRebel(Join(args, 0)));
        }
    }
}
