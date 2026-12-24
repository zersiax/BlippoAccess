using System;
using System.Collections.Generic;
using NobleRobot;
using Rewired;
using UnityEngine;

namespace BlippoAccess
{
    /// <summary>
    /// Provides broadcast-specific accessibility features such as elapsed time announcements.
    /// </summary>
    public static class BroadcastHandler
    {
        internal static string ReadHelp()
        {
            string help = Loc.Get("help_broadcast");
            var manager = GameManager.instance;
            var display = manager != null ? manager.broadcastDisplay : null;
            if (display == null || !display.screenEnabled || !display.isActiveAndEnabled || !NobleInput.keyboardEnabled)
                return help;

            var controllers = NobleInput.player?.controllers;
            if (controllers?.maps == null || !controllers.hasKeyboard) return help;

            // BroadcastDisplay.Update uses the two poles of Channel Navigation and uses Back for the guide.
            // Ask the active keyboard maps; do not assume the stock layout or load/change any map.
            var mapped = new List<ActionElementMap>();
            controllers.maps.GetElementMapsWithAction(ControllerType.Keyboard, global::Action.CHANNEL_NAVIGATION,
                skipDisabledMaps: true, results: mapped);
            string next = ReadKey(mapped, Pole.Positive);
            string previous = ReadKey(mapped, Pole.Negative);
            mapped.Clear();
            controllers.maps.GetElementMapsWithAction(ControllerType.Keyboard, global::Action.BACK,
                skipDisabledMaps: true, results: mapped);
            string guide = ReadKey(mapped, Pole.Positive);

            var lines = new List<string>(4);
            if (next != null) lines.Add(Loc.Get("help_broadcast_next", next));
            if (previous != null) lines.Add(Loc.Get("help_broadcast_previous", previous));
            if (guide != null) lines.Add(Loc.Get("help_broadcast_guide", guide));
            lines.Add(help);
            return string.Join(" ", lines);
        }

        private static string ReadKey(List<ActionElementMap> mapped, Pole direction)
        {
            foreach (var binding in mapped)
            {
                if (binding == null || !binding.enabled || binding.elementType != ControllerElementType.Button
                    || binding.axisContribution != direction || binding.keyCode == KeyCode.None) continue;
                string key = UiText.Clean(binding.elementIdentifierName);
                if (key.Length != 0) return key;
            }
            return null;
        }

        /// <summary>
        /// Announces the elapsed time within the current time slot as seconds and percentage.
        /// Only works when on the broadcast screen.
        /// </summary>
        /// <remarks>
        /// Both exits speak, for the same reason as
        /// <see cref="CreditsHandler.ReadCurrentSection"/>: this is the other half of F6, so a
        /// silent return here is a dead keypress from the user's side. The wrong-screen path
        /// says which screen it needs; the catch path admits it failed rather than logging into
        /// a file the user cannot reach mid-session.
        /// </remarks>
        public static void AnnounceElapsedTime()
        {
            var manager = GameManager.instance;
            var display = manager != null ? manager.broadcastDisplay : null;
            if (GameManager.currentSystemScreen != SystemScreen.Type.BROADCAST_DISPLAY || SignalLoss.up
                || CreditsHandler.IsActive || display == null || !display.screenEnabled || !display.isActiveAndEnabled)
            {
                DebugLogger.Log(LogCategory.Handler, "BroadcastHandler", "Elapsed time requested but not on broadcast screen");
                ScreenReader.SayRequested(Loc.Get("broadcast_elapsed_unavailable"));
                return;
            }

            try
            {
                double elapsed = GameManager.currentTimeWithinSlot;
                var config = Config.instance;
                double slotLength = config != null ? config.timeSlotLength : 0;
                if (double.IsNaN(elapsed) || double.IsInfinity(elapsed)
                    || double.IsNaN(slotLength) || slotLength < 1 || slotLength > int.MaxValue)
                {
                    ScreenReader.SayRequested(Loc.Get("broadcast_elapsed_failed"));
                    return;
                }

                elapsed = Math.Max(0, Math.Min(elapsed, slotLength));
                int elapsedSeconds = (int)Math.Floor(elapsed);
                int totalSeconds = (int)Math.Floor(slotLength);
                int percent = (int)Math.Round(elapsed / slotLength * 100.0);

                string text = Loc.Get("broadcast_elapsed", elapsedSeconds, totalSeconds, percent);
                ScreenReader.SayRequested(text);
                DebugLogger.Log(LogCategory.Handler, "BroadcastHandler", $"Elapsed: {elapsedSeconds}/{totalSeconds}s ({percent}%)");
            }
            catch (Exception ex)
            {
                DebugLogger.Log(LogCategory.Handler, "BroadcastHandler", $"Error reading elapsed time: {ex.Message}");
                ScreenReader.SayRequested(Loc.Get("broadcast_elapsed_failed"));
            }
        }
    }
}
