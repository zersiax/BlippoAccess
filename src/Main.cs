using MelonLoader;
using UnityEngine;
using System.Collections;

[assembly: MelonInfo(typeof(BlippoAccess.Main), "BlippoAccess", "1.1.0", "BlippoAccess Team")]
[assembly: MelonGame("Noble Robot", "Blippo+")]
// ModPatcher applies each class independently instead of the loader's PatchAll.
[assembly: HarmonyDontPatchAll]

namespace BlippoAccess
{
    /// <summary>
    /// Main mod entry point. Coordinates all handlers and processes global hotkeys.
    /// </summary>
    public class Main : MelonMod
    {
        #region Fields

        private static bool _gameReady = false;
        private static int? _readScreenFrame;

        /// <summary>
        /// True once GameManager.instance has come up, so handlers can safely interact.
        /// </summary>
        public static bool IsGameReady => _gameReady;

        /// <summary>
        /// Debug mode - when true, logs ordinary screenreader output and detailed game state.
        /// Toggle with F12.
        /// </summary>
        public static bool DebugMode = false;

        #endregion

        #region Lifecycle

        public override void OnInitializeMelon()
        {
            ScreenReader.Initialize();
            Loc.Initialize();
            ModPreferences.Initialize();
            ModPatcher.ApplyAll(HarmonyInstance);
            HookLedger.ResolveReflectionTargets();
            int failedChecks = HookLedger.Report("load", out _);
            InitializeHandlers();
            MelonCoroutines.Start(AnnounceStartupDelayed(failedChecks));
        }

        private void InitializeHandlers()
        {
            // Create handler instances here
        }

        private IEnumerator AnnounceStartupDelayed(int failedChecks)
        {
            yield return new WaitForSeconds(1f);
            ScreenReader.Say(Loc.Get("mod_loaded"));
            if (failedChecks > 0)
                ScreenReader.SayQueued(Loc.Get("diag_startup_warning", failedChecks));
        }

        public override void OnUpdate()
        {
            if (!CheckGameReady()) return;

            if (ProcessHotkeys()) return;

            UpdateHandlers();
        }

        public override void OnLateUpdate()
        {
            int? frame = _readScreenFrame;
            _readScreenFrame = null;
            if (frame == Time.frameCount && Application.isFocused) AnnounceCurrentScreen();
        }

        private static bool CheckGameReady()
        {
            if (_gameReady) return true;

            if (GameManager.instance != null)
            {
                _gameReady = true;
                MelonLogger.Msg("Game ready");
            }

            return _gameReady;
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            MelonLogger.Msg($"Scene loaded: {sceneName}");
            DebugLogger.LogState($"Scene changed to: {sceneName}");
            _gameReady = false;
            _readScreenFrame = null;
            DeveloperReadouts.Reset();
            ReviewInput.Reset();
            ModPreferencesMenu.ResetFocus();
            MenuValueReader.Reset();
            PointerHandler.Reset();
            ScreenHandler.Reset();
            NewMessageAlertHandler.Reset();
        }

        public override void OnApplicationQuit()
        {
            Loc.Shutdown();
            ScreenReader.Shutdown();
        }

        #endregion

        #region Hotkeys

        /// <summary>
        /// Processes global hotkeys. Returns true if a key was handled.
        /// </summary>
        private bool ProcessHotkeys()
        {
            // Ctrl+Up/Down: line-by-line navigation
            var review = ReviewInput.ReadPress();
            if (!Application.isFocused) return false;
            if (review == KeyCode.UpArrow || review == KeyCode.DownArrow)
            {
                if (SignalLoss.up) SignalLossHandler.RestoreReview();
                else
                {
                    TunerCalibrationHandler.PrepareReview();
                    FemtofaxHandler.PrepareReview();
                    CreditsHandler.PrepareReview();
                    PacketteHandler.PrepareReview();
                    MenuHandler.PrepareReview();
                    GuideHandler.PrepareReview();
                }
            }
            if (review == KeyCode.UpArrow)
            {
                DebugLogger.LogInput("Ctrl+Up", "Previous line");
                ScreenReader.PreviousLine();
                return true;
            }
            if (review == KeyCode.DownArrow)
            {
                DebugLogger.LogInput("Ctrl+Down", "Next line");
                ScreenReader.NextLine();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F11))
            {
                DebugLogger.LogInput("F11", "Hook diagnostics");
                HookLedger.Report("F11", out string summary);
                ScreenReader.SayQueued(summary);
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F12))
            {
                DebugMode = !DebugMode;
                var status = DebugMode ? "enabled" : "disabled";
                MelonLogger.Msg($"Debug mode {status}");
                ScreenReader.Say($"Debug mode {status}");
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F1))
            {
                DebugLogger.LogInput("F1", "Help");
                AnnounceHelp();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F2))
            {
                DebugLogger.LogInput("F2", "Where am I");
                if (DeveloperReadouts.HasVisibleOverlay(GameManager.currentSystemScreen))
                    _readScreenFrame = Time.frameCount;
                else
                    AnnounceCurrentScreen();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F3))
            {
                DebugLogger.LogInput("F3", "History back");
                ScreenReader.HistoryBack();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F4))
            {
                DebugLogger.LogInput("F4", "History forward");
                ScreenReader.HistoryForward();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F5))
            {
                DebugLogger.LogInput("F5", "Repeat last");
                ScreenReader.RepeatLast();
                return true;
            }

            if (Input.GetKeyDown(KeyCode.F6))
            {
                if (CreditsHandler.IsActive)
                {
                    // A signal modal covers both the roll and any broadcast underneath it.
                    if (SignalLoss.up)
                    {
                        ScreenReader.SayRequested(Loc.Get("current_screen", ScreenHandler.GetScreenName(SystemScreen.Type.SIGNAL_LOSS)));
                        return true;
                    }
                    DebugLogger.LogInput("F6", "Read credits section");
                    CreditsHandler.ReadCurrentSection();
                }
                else
                {
                    DebugLogger.LogInput("F6", "Elapsed time");
                    BroadcastHandler.AnnounceElapsedTime();
                }
                return true;
            }

            return false;
        }

        #endregion

        #region Handler Updates

        private void UpdateHandlers()
        {
            PacketteHandler.Update();
            TunerCalibrationHandler.Update();
            CreditsHandler.Update();
            MenuHandler.Update();
            BroadcastStatusHandler.Update();
        }

        #endregion

        #region Help

        private static SystemScreen.Type CurrentScreen() => SignalLoss.up ? SystemScreen.Type.SIGNAL_LOSS
            : CreditsHandler.IsActive ? SystemScreen.Type.CREDITS : GameManager.currentSystemScreen;

        private void AnnounceHelp()
        {
            string help = Loc.Get("help_keys");
            string context = ModPreferences.ContextHelpEnabled ? CurrentScreen() switch
            {
                SystemScreen.Type.CONTROL_MENU => ModPreferencesMenu.IsOpen ? Loc.Get("pref_help") : Loc.Get("help_control_menu"),
                SystemScreen.Type.MESSAGES => MessageHandler.IsInboxListOpen() ? Loc.Get("help_inbox") : Loc.Get("help_message"),
                SystemScreen.Type.TUNER_CALIBRATION => Loc.Get("help_tuner"),
                SystemScreen.Type.CREDITS => Loc.Get("help_credits"),
                SystemScreen.Type.PROGRAM_GUIDE => Loc.Get("help_guide"),
                SystemScreen.Type.BROADCAST_DISPLAY => BroadcastHandler.ReadHelp(),
                SystemScreen.Type.FEMTOFAX => Loc.Get("help_femtofax"),
                SystemScreen.Type.SIGNAL_LOSS => Loc.Get("help_signal_loss"),
                _ => null
            } : null;
            ScreenReader.SayRequested(context == null ? help : Loc.Get("help_context", context, help));
        }

        private void AnnounceCurrentScreen()
        {
            if (SignalLoss.up)
            {
                ScreenReader.SayRequested(Loc.Get("current_screen", SignalLossHandler.GetName(SignalLoss.currentTypeUp)));
                return;
            }

            var screen = CreditsHandler.IsActive ? SystemScreen.Type.CREDITS : GameManager.currentSystemScreen;
            string developer = DeveloperReadouts.Read(screen);
            if (developer != null)
            {
                string header = Loc.Get("current_screen", ScreenHandler.GetScreenName(screen));
                ScreenReader.SayTransientRequested(Loc.Get("current_screen_detail", header, developer));
                return;
            }
            if (screen == SystemScreen.Type.MESSAGES || screen == SystemScreen.Type.FEMTOFAX)
            {
                AnnounceMailLocation(screen);
                return;
            }
            string line = Loc.Get("current_screen", ScreenHandler.GetScreenName(screen));
            string detail = screen == SystemScreen.Type.BROADCAST_DISPLAY
                ? ReceiverReadouts.ReadReception() : PacketteReadouts.Read(screen);
            ScreenReader.SayRequested(detail == null ? line : Loc.Get("current_screen_detail", line, detail));
        }

        private static void AnnounceMailLocation(SystemScreen.Type screen)
        {
            string line = Loc.Get("current_screen", ScreenHandler.GetScreenName(screen));
            string details = screen == SystemScreen.Type.MESSAGES ? MessageHandler.ReadInboxSummary() ?? PacketteReadouts.Read(screen) : FemtofaxHandler.ReadLocation();
            ScreenReader.SayRequested(details == null ? line : Loc.Get("current_screen_detail", line, details));
        }

        #endregion
    }
}
