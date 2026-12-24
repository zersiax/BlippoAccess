using System;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;

namespace BlippoAccess
{
    /// <summary>Mod-only preferences. Readers are safe before the loader has initialized them.</summary>
    public static class ModPreferences
    {
        private static bool _attemptedLoad;
        private static MelonPreferences_Category _category;
        private static MelonPreferences_Entry<bool> _staticFeedback, _contextHelp;

        public static bool StaticFeedbackEnabled => _staticFeedback?.Value ?? true;
        public static bool ContextHelpEnabled => _contextHelp?.Value ?? true;
        internal static bool IsReady => _category != null;

        internal static void Initialize()
        {
            if (_attemptedLoad) return;
            _attemptedLoad = true;
            try
            {
                var category = MelonPreferences.CreateCategory("BlippoAccessPreferences", "BlippoAccess");
                category.SetFilePath(Path.Combine(MelonEnvironment.UserDataDirectory, "BlippoAccess.cfg"),
                    autoload: true, printmsg: false);
                // Returning to the default is an edit too. This loader's omit-default mode
                // would skip the replacement without removing a previously stored false.
                var staticFeedback = category.CreateEntry(nameof(StaticFeedbackEnabled), true, dont_save_default: false);
                var contextHelp = category.CreateEntry(nameof(ContextHelpEnabled), true, dont_save_default: false);
                _staticFeedback = staticFeedback;
                _contextHelp = contextHelp;
                _category = category;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("BlippoAccess preferences could not load; using defaults. " + ex.Message);
            }
        }

        // Only called by the owned menu's activation listeners. Browsing never stages an
        // EditedValue: MelonLoader would also commit that value during its own quit flush.
        internal static bool Toggle(bool staticFeedback)
        {
            if (!IsReady) return false;
            var entry = staticFeedback ? _staticFeedback : _contextHelp;
            entry.Value = !entry.Value;
            try
            {
                // SaveToFile is void and may log an I/O failure rather than throwing. UI
                // feedback describes the applied value, never a successful disk write.
                _category.SaveToFile(printmsg: false);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("BlippoAccess preferences could not be written. " + ex.Message);
            }
            return true;
        }
    }
}
