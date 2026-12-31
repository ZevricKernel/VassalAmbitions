using System;
using System.IO;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace VassalAmbitions
{
    /// <summary>Messages to the player, plus a small error log so a failed game action never crashes the game.</summary>
    internal static class Notifier
    {
        public static void Say(string text)
        {
            InformationManager.DisplayMessage(new InformationMessage(text));
        }

        public static void Warn(string text)
        {
            InformationManager.DisplayMessage(new InformationMessage(text, Color.FromUint(0xFFE0A030)));
        }

        public static void Alert(string text)
        {
            InformationManager.DisplayMessage(new InformationMessage(text, Color.FromUint(0xFFE05050)));
        }

        private static int SafeDay()
        {
            try
            {
                return (int)CampaignTime.Now.ToDays;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        /// <summary>
        /// Written before each world-changing action. A crash inside the game's own code cannot be caught,
        /// so the last line of actions.log is the way to tell what the mod was doing when it happened.
        /// </summary>
        public static void Audit(string text)
        {
            if (AmbitionSettings.AuditLog == 0) return;
            try
            {
                string path = Path.Combine(SettingsFile.ModuleRoot(), "actions.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 300000) File.WriteAllText(path, "(older lines trimmed)" + Environment.NewLine);
                File.AppendAllText(path, DateTime.Now.ToString("s") + " day " + SafeDay() + " " + text + Environment.NewLine);
            }
            catch (Exception)
            {
                // diagnostics only
            }
        }

        /// <summary>Runs an action; an exception is logged and swallowed instead of taking the game down.</summary>
        public static void Guard(string where, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log(where, e);
            }
        }

        public static T Guard<T>(string where, Func<T> func, T fallback)
        {
            try
            {
                return func();
            }
            catch (Exception e)
            {
                Log(where, e);
                return fallback;
            }
        }

        /// <summary>Quiet diagnostic line for the Diplomacy link; written to diplomacy.log, never shown in game.</summary>
        public static void Trace(string text)
        {
            if (AmbitionSettings.DiplomacyTrace == 0) return;
            try
            {
                File.AppendAllText(Path.Combine(SettingsFile.ModuleRoot(), "diplomacy.log"),
                    DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception)
            {
                // diagnostics only
            }
        }

        public static void Log(string where, Exception e)
        {
            Alert("Vassal Ambitions error in " + where + ": " + e.Message + " (details in error.log)");
            try
            {
                File.AppendAllText(Path.Combine(SettingsFile.ModuleRoot(), "error.log"),
                    DateTime.Now.ToString("s") + " " + where + Environment.NewLine + e + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception)
            {
                // nothing more we can do
            }
        }

        /// <summary>True when the player belongs to this kingdom, as ruler or vassal. Used to decide who sees rumours.</summary>
        public static bool PlayerCares(Kingdom kingdom)
        {
            return kingdom != null && Clan.PlayerClan != null && Clan.PlayerClan.Kingdom == kingdom;
        }
    }
}
