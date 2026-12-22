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

        /// <summary>
        /// A confirmed Steam start. Busy wins over an active session: the running operation may be ending
        /// that very session, so the start has to be kept for later (K1).
        /// </summary>
        public GameModeTransition ResolveSteamStart(bool isBusy, bool isExiting, bool isSessionActive)
        {
            if (isExiting)
                return GameModeTransition.Exiting;
            if (isBusy)
                return GameModeTransition.Busy;
            return isSessionActive ? GameModeTransition.None : GameModeTransition.Start;
        }
    }
}
