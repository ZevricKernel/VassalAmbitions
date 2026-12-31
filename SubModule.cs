using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.MountAndBlade;

namespace VassalAmbitions
{
    public class SubModule : MBSubModuleBase
    {
        private bool _hotkeysBroken;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();

            // Read settings.txt as early as possible, so that the Mod Configuration Menu add-on (if installed)
            // starts from the same values.
            try
            {
                SettingsFile.LoadOrCreate();
            }
            catch (Exception e)
            {
                Notifier.Log("settings load", e);
            }
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);

            try
            {
                // Called for new campaigns and for loaded saves, so the behavior is added to existing campaigns too.
                if (!(game.GameType is Campaign)) return;

                CampaignGameStarter starter = gameStarterObject as CampaignGameStarter;
                if (starter == null) return;

                starter.AddBehavior(new AmbitionBehavior());
            }
            catch (Exception e)
            {
                Notifier.Log("game start", e);
            }
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_hotkeysBroken || AmbitionSettings.EnableMod == 0) return;

            try
            {
                // Hotkeys work on the campaign map only, never during a battle or other mission.
                if (Campaign.Current == null || AmbitionBehavior.Instance == null || Mission.Current != null) return;
                if (!Input.IsKeyDown(InputKey.LeftControl) || !Input.IsKeyDown(InputKey.LeftShift)) return;

                // Ctrl+Shift+V prints a summary to the message log (a fallback if the console is unavailable).
                if (Input.IsKeyPressed(InputKey.V)) AmbitionBehavior.Instance.ShowSummaryInMessages();

                // Ctrl+Shift+O opens the vassal overview.
                if (Input.IsKeyPressed(InputKey.O)) AmbitionBehavior.Instance.ShowOverview();
            }
            catch (Exception e)
            {
                _hotkeysBroken = true; // do not repeat the same failure every frame
                Notifier.Log("hotkey", e);
            }
        }
    }
}
