using System.Collections.Generic;
using System.Globalization;
using MelonLoader;
using NobleRobot;

namespace BlippoAccess
{
    /// <summary>
    /// Centralized localization for the accessibility mod.
    /// All screenreader strings go through Loc.Get().
    /// </summary>
    public static class Loc
    {
        #region Fields

        private static bool _initialized = false;
        private static Language _currentLanguage = Language.AMERICAN_ENGLISH;
        private static CultureInfo _culture = CultureInfo.GetCultureInfo("en-US");
        private static Signal _languageChanges;

        private static readonly Dictionary<string, string> _english = new();
        private static readonly HashSet<string> _warnedFallbacks = new();

        #endregion

        #region Public Methods

        /// <summary>
        /// Initializes localization. Call once at mod startup.
        /// </summary>
        public static void Initialize()
        {
            if (!_initialized)
            {
                InitializeStrings();
                _initialized = true;
            }

            var signal = LanguageUtility.onLanguageChange;
            if (_languageChanges != signal)
            {
                _languageChanges?.Remove(RefreshLanguage);
                _languageChanges = signal;
                _languageChanges?.Add(RefreshLanguage);
            }
            RefreshLanguage();
        }

        internal static void Shutdown()
        {
            _languageChanges?.Remove(RefreshLanguage);
            _languageChanges = null;
        }

        /// <summary>
        /// Follows the language the game has already applied, without changing its settings.
        /// </summary>
        public static void RefreshLanguage()
        {
            var language = ViewerData_v1.current is null ? Language.AMERICAN_ENGLISH : LanguageUtility.currentLanguage;
            string culture = language switch
            {
                Language.AMERICAN_ENGLISH => "en-US",
                Language.BRAZILIAN_PORTUGUESE => "pt-BR",
                Language.CHINESE_SIMPLIFIED => "zh-CN",
                Language.EUROPEAN_SPANISH => "es-ES",
                _ => null
            };
            if (culture == null)
            {
                WarnOnce("locale:" + (int)language, $"Unsupported game language {language}; using English accessibility text.");
                language = Language.AMERICAN_ENGLISH;
                culture = "en-US";
            }

            // The game can fire this signal twice for a single Settings selection.
            if (_currentLanguage == language) return;
            _currentLanguage = language;
            _culture = CultureInfo.GetCultureInfo(culture);
            // Discard review text from the old locale without touching spoken history.
            ScreenReader.SetReadableText(null);
            ModPreferencesMenu.RefreshLabels();
        }

        /// <summary>
        /// Gets a localized string.
        /// </summary>
        public static string Get(string key)
        {
            if (!_initialized) Initialize();

            if (!_english.TryGetValue(key, out string english)) return key;
            if (_currentLanguage == Language.AMERICAN_ENGLISH) return english;

            string translation = LocTranslations.Get(_currentLanguage, key);
            if (!string.IsNullOrWhiteSpace(translation)) return translation;
            WarnOnce(_culture.Name + ":" + key, $"Missing accessibility translation {_culture.Name}: {key}; using English.");
            return english;
        }

        /// <summary>
        /// Gets a localized string with placeholders {0}, {1}, etc.
        /// </summary>
        public static string Get(string key, params object[] args)
        {
            string template = Get(key);
            try
            {
                return string.Format(_culture, template, args);
            }
            catch
            {
                return template;
            }
        }

        #endregion

        #region Private Methods

        private static void WarnOnce(string id, string message)
        {
            if (_warnedFallbacks.Add(id)) MelonLogger.Warning(message);
        }

        /// <summary>
        /// English strings, also used as the fallback for translated text.
        /// </summary>
        private static void InitializeStrings()
        {
            // ===== GENERAL =====
            _english["mod_loaded"] = "BlippoAccess loaded. F1 for help.";
            _english["help_keys"] = "F1 Help. F2 Current screen. F5 Repeat. F3 and F4 History back and forward. F6 Elapsed time on broadcast, or read credits section. Control Up and Down for line by line. F11 Hook diagnostics. F12 Debug mode.";

            _english["help_context"] = "{0} {1}";
            _english["help_control_menu"] = "Control Up and Down reread the selected option and its value, or the notes on the current page. Reviewing does not change settings.";
            _english["help_inbox"] = "F2 reads your inbox totals. Control Up and Down reread the selected message's subject and unread flag without opening it.";
            _english["help_message"] = "Use Control Up and Down to review the subject and body of an open message.";
            _english["help_tuner"] = "Control Up and Down review the tuner status and the selected slider's value and lock feedback.";
            _english["help_credits"] = "Control Up and Down review the current credits line by line. F6 reads the whole current section.";
            _english["help_guide"] = "Use Up and Down to browse programmes. Control Up and Down review the selected listing and any timing notice.";
            _english["help_broadcast"] = "Control Up and Down review the current programme. F2 checks reception. F6 reads elapsed time when available.";
            _english["help_broadcast_next"] = "Press {0} for the next channel.";
            _english["help_broadcast_previous"] = "Press {0} for the previous channel.";
            _english["help_broadcast_guide"] = "Press {0} to open the Program Guide.";
            _english["help_femtofax"] = "Control Up and Down review the subject, author, rating and body of the open Femtofax message.";
            _english["help_signal_loss"] = "Control Up and Down review the warning and available choices without selecting them.";

            _english["pref_title"] = "BlippoAccess Settings";
            _english["pref_static_feedback"] = "Static control feedback";
            _english["pref_context_help"] = "Extra F1 screen help";
            _english["pref_back"] = "Back";
            _english["pref_on"] = "On";
            _english["pref_off"] = "Off";
            _english["pref_help"] = "Use Up and Down to choose a setting, Enter to switch it on or off, and Backspace to return to Settings.";
            _english["current_screen"] = "Current screen: {0}";
            _english["current_screen_detail"] = "{0}. {1}";
            _english["progress_developer_menu"] = "Debug menu: {0}";
            _english["progress_developer_panel"] = "Debug info: {0}";

            // ===== HOOK DIAGNOSTICS =====
            _english["diag_summary"] = "Hook status. Called: {0}. No recorded call: {1}. Failed checks: {2}.";
            _english["diag_broken"] = "Failures: {0}.";
            _english["diag_startup_warning"] = "Warning. Accessibility checks failed: {0}. Press F11 for details.";

            // ===== HISTORY & LINE NAVIGATION =====
            _english["history_end"] = "End of history";
            _english["history_empty"] = "No announcements yet";
            _english["line_no_text"] = "No text to read";
            _english["line_number"] = "Line {0} of {1}";
            _english["line_end"] = "End of text";
            _english["line_start"] = "Start of text";

            // ===== SCREENS =====
            _english["screen_control_menu"] = "Control Menu";
            _english["screen_messages"] = "Messages";
            _english["screen_tuner"] = "Tuner Calibration";
            _english["screen_packette"] = "Packette Load";
            _english["screen_credits"] = "Credits";
            _english["screen_guide"] = "Program Guide";
            _english["screen_broadcast"] = "Broadcast";
            _english["screen_femtofax"] = "Femtofax";
            _english["screen_signal_loss"] = "Signal Lost";

            // ===== CONTROL MENU =====
            _english["menu_current"] = "{0}, current";
            _english["menu_note_value"] = "{0}: {1}";
            _english["reset_warning"] = "Choosing Yes deletes your save.";
            _english["reset_action"] = "Factory Reset";
            _english["reset_confirm"] = "{0}. Deletes your save.";
            _english["volume_value"] = "{0} of {1}, {2}";
            _english["volume_mute"] = "mute";
            _english["volume_reduced"] = "reduced";
            _english["volume_moderate"] = "moderate";
            _english["volume_elevated"] = "elevated";
            _english["volume_full"] = "full";

            // ===== GUIDE =====
            _english["guide_channel"] = "Channel {0}";
            _english["guide_rated"] = "Rated {0}";
            _english["guide_return"] = "Return to broadcast";

            // ===== PACKETTE =====
            _english["packette_scan_complete"] = "Scan complete";
            _english["packette_nav_hint"] = "Use Up and Down to browse the program guide.";
            _english["progress_archive_row"] = "{0}, {1}";

            // ===== SIGNAL LOSS =====
            _english["signal_warning"] = "Signal Warning";
            _english["signal_prompt"] = "Signal Loss";
            _english["signal_force"] = "Signal Lost";

            _english["receiver_no_drift"] = "No tuning drift indicated";
            _english["receiver_off_tune"] = "Receiver off tune. Calibration available";
            _english["static_power"] = "Static power adjusted";
            _english["static_tracking"] = "Static tracking adjusted";
            _english["static_power_tracking"] = "Static power and tracking adjusted";
            _english["static_effect_triggered"] = "Static effect triggered";
            _english["static_effect_changed"] = "Static effect changed";
            _english["static_effect_previewed"] = "Static effect previewed";

            // ===== FEMTOFAX =====
            _english["femtofax_welcome"] = "Welcome screen";
            _english["femtofax_program_list"] = "Program list";
            _english["femtofax_program_preview"] = "Program preview";
            _english["femtofax_message_position"] = "Message {0} of {1}";
            _english["femtofax_message_open"] = "Message open";
            _english["femtofax_rating"] = "Rating: {0}";
            _english["femtofax_one_star"] = "Rating: 1 star";
            _english["femtofax_multiple_stars"] = "Rating: {0} stars";

            // ===== BROADCAST =====
            _english["broadcast_elapsed"] = "{0} of {1} seconds, {2} percent";
            _english["broadcast_elapsed_unavailable"] = "Elapsed time is only available on the broadcast screen";
            _english["broadcast_elapsed_failed"] = "Elapsed time is unavailable";
            _english["broadcast_channel"] = "Channel {0}, {1}";
            _english["broadcast_channel_number"] = "Channel {0}";
            _english["broadcast_static_only"] = "This broadcast intentionally shows static";

            // ===== NEW MESSAGE ALERT =====
            _english["new_message_alert"] = "New message received";

            // ===== TUNER CALIBRATION =====
            _english["tuner_locked"] = "locked";
            _english["tuner_unlocked"] = "unlocked";
            _english["tuner_too_low"] = "too low";
            _english["tuner_too_high"] = "too high";
            _english["tuner_all_tuned"] = "All frequencies locked";

            // ===== CREDITS =====
            _english["credits_section"] = "Credits";
            _english["credits_unavailable"] = "Credits are not on screen";
            _english["credits_not_ready"] = "Credits are not ready to read yet";
            _english["credits_section_empty"] = "{0}, no entries";
            _english["credits_entry"] = "{0}, {1}";
            _english["credits_logo"] = "{0} logo";

            // ===== VIRTUAL REMOTE =====
            _english["pointer_focus"] = "Pointer on {0}";
            _english["pointer_focus_unavailable"] = "{0}, unavailable";
            _english["pointer_channel_up"] = "Channel up";
            _english["pointer_channel_down"] = "Channel down";
            _english["pointer_captions"] = "Closed captions";
            _english["pointer_info_panel"] = "Info panel";
            _english["pointer_low_data"] = "Low data mode";
            _english["pointer_guide"] = "Program guide";
            _english["pointer_control_menu"] = "Control menu";
            _english["pointer_messages"] = "Messages";
            _english["pointer_credits"] = "Credits";
            _english["pointer_tuner"] = "Tuner calibration";
            _english["pointer_packette"] = "Packette load";
            _english["pointer_broadcast"] = "Broadcast";
            _english["pointer_return"] = "Return to previous screen";
            _english["pointer_next_chapter"] = "Next chapter";
            _english["pointer_previous_chapter"] = "Previous chapter";
            _english["pointer_rewind"] = "Rewind";
            _english["pointer_fast_forward"] = "Fast forward";

            // ===== MESSAGES =====
            _english["message_subject"] = "Subject: {0}";
            _english["message_unread"] = "{0}, unread";
            _english["message_page_position"] = "Page {0} of {1}";
            _english["message_inbox_summary"] = "Inbox: {0} total, {1} unread";
            _english["message_inbox_summary_page"] = "Inbox: {0} total, {1} unread. {2}";
        }

        #endregion
    }
}
