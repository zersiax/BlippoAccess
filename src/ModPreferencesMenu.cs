using System;
using System.Collections.Generic;
using HarmonyLib;
using MelonLoader;
using NobleRobot;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlippoAccess
{
    /// <summary>A mod-owned page using Control Menu's existing navigation, focus and Back route.</summary>
    internal static class ModPreferencesMenu
    {
        private const string PanelKey = "BlippoAccess.Settings";
        private static readonly List<PageSession> Sessions = new List<PageSession>();
        private static readonly System.Reflection.FieldInfo ButtonContainer = AccessTools.Field(typeof(Submenu), "buttonContainer");

        private sealed class PageSession
        {
            internal readonly ControlMenu Menu;
            internal readonly Submenu Settings, Page;
            internal readonly MenuButton Entry, Back, StaticFeedback, ContextHelp;
            internal bool PageReady, ReturnToEntry;
            internal int LastActionFrame = -1;

            internal PageSession(ControlMenu menu, Submenu settings, Submenu page,
                MenuButton entry, MenuButton back, MenuButton staticFeedback, MenuButton contextHelp)
            {
                Menu = menu;
                Settings = settings;
                Page = page;
                Entry = entry;
                Back = back;
                StaticFeedback = staticFeedback;
                ContextHelp = contextHelp;
            }

            internal void RefreshLabels()
            {
                var title = Loc.Get("pref_title");
                Page.title = title;
                Page.titleOverride = title;
                Page.menuTitleLocalizedText.overrideString = title;
                Entry.localizedText.overrideString = title;
                Back.localizedText.overrideString = Loc.Get("pref_back");
                StaticFeedback.localizedText.overrideString = Loc.Get("pref_static_feedback");
                ContextHelp.localizedText.overrideString = Loc.Get("pref_context_help");
                StaticFeedback.valueLocalizedText.overrideString = SettingValue(ModPreferences.StaticFeedbackEnabled);
                ContextHelp.valueLocalizedText.overrideString = SettingValue(ModPreferences.ContextHelpEnabled);
            }

            internal bool Owns(Submenu target) => IsCurrentControlMenu(Menu) && target != null && target.isActiveAndEnabled
                && Menu.currentSubmenu == target && Menu.submenus != null
                && Menu.submenus.TryGetValue("Settings", out var settings) && settings == Settings
                && Menu.submenus.TryGetValue(PanelKey, out var panel) && panel == Page;

            internal bool OwnsInput(Submenu target) => Owns(target) && Application.isFocused
                && !SignalLoss.up && !Credits.creditsActive && Menu.eventSystem != null && Menu.eventSystem == EventSystem.current
                && !Menu.eventSystem.alreadySelecting && GameManager.instance.tvEffectsController != null
                && !GameManager.instance.tvEffectsController.nonNormalEffectActive;

            internal bool Focused(MenuButton row, Submenu target) => UsableRow(row, target)
                && Menu.eventSystem.currentSelectedGameObject == row.button.gameObject;

            private bool AcceptClick(MenuButton row, Submenu target, bool requireReadyPage = true)
            {
                if (!ModPreferences.IsReady || (requireReadyPage && !PageReady) || !OwnsInput(target)
                    || !Focused(row, target) || LastActionFrame == Time.frameCount) return false;
                // UI Submit and numbered release use the same event. Do not change twice if
                // two dispatchers deliver in the same frame; a later explicit press still works.
                LastActionFrame = Time.frameCount;
                return true;
            }

            internal void Open() { if (AcceptClick(Entry, Settings, false)) Menu.CallUpSubmenu(Page); }
            internal void GoBack() { if (AcceptClick(Back, Page, false)) Menu.CallUpSubmenu(Settings); }

            internal void Change(MenuButton row, bool staticFeedback)
            {
                if (!AcceptClick(row, Page) || !ModPreferences.Toggle(staticFeedback)) return;
                RefreshLabels();
                // Use the ordinary menu formatter and its deduplication, without selecting
                // the row again or calling any native setting function.
                if (OwnsInput(Page) && Focused(row, Page)) MenuHandler.AnnounceFocusedControlRow(row);
            }
        }

        private static string SettingValue(bool enabled) => enabled ? Loc.Get("pref_on") : Loc.Get("pref_off");

        private static bool IsCurrentControlMenu(ControlMenu menu) => menu != null && menu.isActiveAndEnabled && menu.screenEnabled
            && GameManager.instance != null && GameManager.currentSystemScreen == SystemScreen.Type.CONTROL_MENU
            && Bookshelf.instance != null && Bookshelf.instance.systemScreens != null
            && Bookshelf.instance.systemScreens.TryGetValue(SystemScreen.Type.CONTROL_MENU, out var screen) && screen == menu;

        private static bool UsableRow(MenuButton row, Submenu owner) => row != null && row.isActiveAndEnabled
            && row.button != null && row.button.isActiveAndEnabled && row.button.IsInteractable()
            && row.GetComponentInParent<Submenu>() == owner;

        internal static bool IsOpen => Sessions.Exists(s => s.PageReady && s.OwnsInput(s.Page));

        // For the coordinator's locale refresh: this only redraws the owned labels, never saves.
        internal static void RefreshLabels()
        {
            PruneDestroyedSessions();
            foreach (var session in Sessions) Guard(session.RefreshLabels);
        }

        internal static void ResetFocus()
        {
            PruneDestroyedSessions();
            foreach (var session in Sessions)
            {
                session.PageReady = false;
                session.ReturnToEntry = false;
            }
        }

        private static void PruneDestroyedSessions() => Sessions.RemoveAll(s => s.Menu == null || s.Page == null);

        [HarmonyPatch(typeof(MenuScreen), nameof(MenuScreen.CallUpSubmenu), new[] { typeof(Submenu) })]
        public static class SubmenuCallPatch
        {
            public static void Prefix(MenuScreen __instance, Submenu __0)
            {
                if (!(__instance is ControlMenu menu) || __0 == null) return;
                HookLedger.MarkFired(typeof(SubmenuCallPatch));
                Guard(() =>
                {
                    PruneDestroyedSessions();
                    var session = Sessions.Find(s => s.Menu == menu);
                    if (session == null && ModPreferences.IsReady && IsCurrentControlMenu(menu) && menu.submenus != null
                        && menu.submenus.TryGetValue("Settings", out var settings) && settings == __0)
                        session = Install(menu, settings);
                    if (session == null) return;
                    session.ReturnToEntry = __0 == session.Settings && menu.currentSubmenu == session.Page;
                    session.PageReady = false;
                    if (__0 == session.Page || __0 == session.Settings) session.RefreshLabels();
                });
            }
        }

        [HarmonyPatch(typeof(Submenu), nameof(Submenu.SetFirstMenuButton), new[] { typeof(bool) })]
        public static class FirstFocusPatch
        {
            public static bool Prefix(Submenu __instance, bool __0)
            {
                bool ownedCallback = false;
                try
                {
                    var session = Sessions.Find(s => s.Page == __instance || (s.ReturnToEntry && s.Settings == __instance));
                    if (session == null) return true;
                    ownedCallback = true;
                    HookLedger.MarkFired(typeof(FirstFocusPatch));
                    if (__instance == session.Page)
                    {
                        // Reveal's delayed callback can outlive its page. Only the matching
                        // active page becomes ready, and stale callbacks cannot move focus.
                        session.PageReady = session.Owns(__instance);
                        return session.PageReady && session.OwnsInput(__instance);
                    }
                    session.ReturnToEntry = false;
                    if (!session.OwnsInput(__instance)) return false;
                    var cursor = GameManager.instance.mouseCursor;
                    if (cursor == null || (cursor.cursorEnabled && !__0)) return true;
                    var selected = session.Menu.eventSystem.currentSelectedGameObject;
                    if (selected != null && UsableRow(selected.GetComponentInParent<MenuButton>(), __instance)) return false;
                    if (!UsableRow(session.Entry, __instance)) return true;
                    session.Menu.eventSystem.SetSelectedGameObject(session.Entry.button.gameObject);
                    return false;
                }
                catch (Exception ex)
                {
                    Report(ex);
                    return !ownedCallback;
                }
            }
        }

        private static PageSession Install(ControlMenu menu, Submenu settings)
        {
            // Exact Level1 anchors on build 24136980: Settings 22941, Sound 22943 / row 24940,
            // and Low Data Mode 26351. Use the serialized keys and topology, never English labels.
            if (menu.submenus.ContainsKey(PanelKey)) return null;
            if (settings.originatingMenu != menu.mainMenu || menu.mainMenu == null || menu.mainMenu.writeViewerDataOnEnable
                || settings.writeViewerDataOnEnable || settings.menuButtons == null
                || !menu.submenus.TryGetValue("Sound", out var sound) || sound == null || sound.originatingMenu != settings
                || !menu.submenus.TryGetValue("Low Data Mode", out var template) || template == null
                || template.writeViewerDataOnEnable || template.menuButtons == null || template.menuButtons.Count != 3
                || !(sound.transform is RectTransform position) || template.transform.parent != sound.transform.parent)
                throw new InvalidOperationException("Native Settings templates did not match; the mod page was not added.");

            var sourceEntry = sound.originatingMenuButton;
            var settingsContainer = ButtonContainer?.GetValue(settings) as Transform;
            if (!Inside(settingsContainer, settings.transform) || sourceEntry == null || sourceEntry.submenuLink != sound
                || sourceEntry.transform.parent != settingsContainer || sourceEntry.GetComponentInParent<Submenu>() != settings
                || !settings.menuButtons.ContainsValue(sourceEntry))
                throw new InvalidOperationException("Native Settings entry did not match; the mod page was not added.");

            // Stage both clones under an inactive parent. In particular the template's
            // native On/Off clicks must be replaced before Unity can deliver input to a clone.
            var staging = new GameObject("BlippoAccess Settings staging");
            GameObject pageObject = null, entryObject = null;
            bool registered = false, entryAttached = false, finished = false;
            try
            {
                staging.SetActive(false);
                staging.transform.SetParent(template.transform.parent, false);
                pageObject = Object.Instantiate(template.gameObject, staging.transform, false);
                entryObject = Object.Instantiate(sourceEntry.gameObject, staging.transform, false);
                pageObject.SetActive(false);
                entryObject.SetActive(false);
                var page = pageObject.GetComponent<Submenu>();
                var entry = entryObject.GetComponent<MenuButton>();
                if (page == null || entry == null || !(page.transform is RectTransform rect)
                    || !Inside(ButtonContainer.GetValue(page) as Transform, page.transform)
                    || page.GetComponentsInChildren<Button>(true).Length != 3 || entry.GetComponentsInChildren<Button>(true).Length != 1
                    || !Inside(page.menuTitleLocalizedText, page.transform))
                    throw new InvalidOperationException("The cloned Settings controls did not match the native layout.");

                page.NumberTheButtons();
                if (page.menuButtons.Count != 3 || !page.menuButtons.TryGetValue(0, out var back) || !back.backButton
                    || !page.menuButtons.TryGetValue(1, out var first) || first.backButton
                    || !page.menuButtons.TryGetValue(2, out var second) || second.backButton)
                    throw new InvalidOperationException("The cloned Settings panel did not contain Back and two option rows.");

                var session = new PageSession(menu, settings, page, entry, back, first, second);
                OwnText(page.menuTitleLocalizedText);
                PrepareRow(entry, entry.transform, page, false, session.Open);
                PrepareRow(back, page.transform, settings, false, session.GoBack);
                PrepareRow(first, page.transform, null, true, () => session.Change(first, true));
                PrepareRow(second, page.transform, null, true, () => session.Change(second, false));
                page.localizedStringObject = null;
                page.originatingMenu = settings;
                page.originatingMenuButton = entry;
                page.depth = sound.depth;
                page.superBackButton = null;
                page.writeViewerDataOnEnable = false;
                page.delaySettingFirstMenuButton = false;
                page.overrideFirstSelectedButton = first;
                page.onReveal = new Signal();
                session.RefreshLabels();

                pageObject.name = PanelKey;
                page.transform.SetParent(template.transform.parent, false);
                rect.anchoredPosition = position.anchoredPosition;
                entryObject.name = PanelKey + " Entry";
                entry.transform.SetParent(settingsContainer, false); // Append; do not renumber stock siblings.
                entryAttached = true;
                entryObject.SetActive(true);
                settings.NumberTheButtons();
                menu.submenus.Add(PanelKey, page);
                registered = true;
                Sessions.Add(session);
                finished = true;
                return session;
            }
            finally
            {
                if (!finished)
                {
                    if (registered) menu.submenus.Remove(PanelKey);
                    if (entryAttached && entryObject != null)
                    {
                        entryObject.SetActive(false);
                        entryObject.transform.SetParent(staging.transform, false);
                        settings.NumberTheButtons();
                    }
                    if (pageObject != null) Object.Destroy(pageObject);
                    if (entryObject != null) Object.Destroy(entryObject);
                }
                Object.Destroy(staging);
            }
        }

        private static bool Inside(Component part, Transform root) => part != null
            && (part.transform == root || part.transform.IsChildOf(root));

        private static void PrepareRow(MenuButton row, Transform root, Submenu link, bool showValue, System.Action action)
        {
            if (!Inside(row, root) || !Inside(row.button, row.transform) || !Inside(row.localizedText, row.transform)
                || !Inside(row.valueLocalizedText, row.transform) || !Inside(row.valueBG, row.transform))
                throw new InvalidOperationException("A cloned Settings row still referenced a stock control.");

            OwnText(row.localizedText);
            var value = row.valueLocalizedText;
            value.prepend = value.append = "";
            value.cachedTextAppend = null;
            OwnText(value);
            value.overrideString = " ";
            row.valueBG.enabled = showValue;
            if (Inside(row.selected, row.transform)) row.selected.enabled = false;
            row.submenuLink = link;
            row.button.onClick = new Button.ButtonClickedEvent();
            row.button.onClick.AddListener(() => Guard(action));
        }

        private static void OwnText(LocalizedText label)
        {
            // LocalizedText gives its authored table priority over a supplied override.
            label.localizedStringObject = null;
            label.localizedString = null;
        }

        private static void Guard(System.Action action)
        {
            try { action(); }
            catch (Exception ex) { Report(ex); }
        }

        private static void Report(Exception ex) => MelonLogger.Error("BlippoAccess Settings: " + ex.Message);
    }
}
