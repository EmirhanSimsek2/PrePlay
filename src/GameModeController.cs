using System;

namespace PrePlay
{
    public enum GameModeTransition
    {
        None,
        Start,
        Stop,
        Busy,
        Exiting,
        NoRules
    }

    public class GameModeController
    {
        public GameModeTransition ResolveToggle(bool isBusy, bool isExiting, bool isSessionActive, int savedRuleCount)
        {
            if (isExiting)
                return GameModeTransition.Exiting;
            if (isBusy)
                return GameModeTransition.Busy;
            if (isSessionActive)
                return GameModeTransition.Stop;
            return savedRuleCount > 0
                ? GameModeTransition.Start
                : GameModeTransition.NoRules;
        }

        public GameModeTransition ResolveSteam(bool isBusy, bool isExiting, bool isSessionActive,
            bool autoSteamEnabled, int runningAppId, int savedRuleCount)
        {
            if (isBusy || isExiting || !autoSteamEnabled)
                return GameModeTransition.None;
            if (isSessionActive)
                return runningAppId == 0
                    ? GameModeTransition.Stop
                    : GameModeTransition.None;
            return runningAppId > 0 && savedRuleCount > 0
                ? GameModeTransition.Start
                : GameModeTransition.None;
        }
    }
}
