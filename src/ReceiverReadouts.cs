using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BlippoAccess
{
    public static class ReceiverReadouts
    {
        private static readonly FieldInfo CachedDebugOptions = typeof(DebugOptions).GetField("_current",
            BindingFlags.Static | BindingFlags.NonPublic);
        private static SnowUpdate _lastSnow;
        private static EffectUpdate _effectUpdate;

        public static void Reset()
        {
            _lastSnow = default;
            _effectUpdate = default;
        }

        public static string ReadReception()
        {
            var manager = VisibleBroadcast();
            if (manager == null || ViewerData_v1.current is null) return null;
            var tuner = manager.tunerCalibration;
            if (tuner == null || tuner.frequencyMin == null || tuner.frequencyMax == null
                || tuner.frequencyMin.minimumValue < 0 || tuner.frequencyMax.maximumValue < 0) return null;

            try
            {
                // The native offset getters consult DebugOptions.current. Do not have a
                // status key initialize that cache by reading the options file.
                if (!(CachedDebugOptions?.GetValue(null) is DebugOptions)) return null;
                // TunerCalibrationMenuButton.OnEnable uses this predicate, not a timer or gauge.
                bool offTune = GameManager.frequencyOffsetFromTuned > 0f || GameManager.eVRPOffsetFromTuned > 0f
                    || GameManager.eARCPOffsetFromTuned > 0f;
                return offTune ? Loc.Get("receiver_off_tune") : Loc.Get("receiver_no_drift");
            }
            catch (Exception ex)
            {
                DebugLogger.LogState("Reception unavailable: " + ex.Message);
                return null;
            }
        }

        private static GameManager VisibleBroadcast()
        {
            if (!Application.isFocused || GameManager.currentSystemScreen != SystemScreen.Type.BROADCAST_DISPLAY
                || SignalLoss.up || Credits.creditsActive) return null;
            var manager = GameManager.instance;
            if (manager == null) return null;
            var display = manager.broadcastDisplay;
            return display != null && display.screenEnabled && display.isActiveAndEnabled ? manager : null;
        }

        internal readonly struct ProgrammeOwner
        {
            internal readonly GameManager Manager;
            internal readonly BroadcastDisplay Display;
            internal readonly EpisodeObject Episode;
            private readonly ChannelObject _channel;

            internal ProgrammeOwner(GameManager manager, BroadcastDisplay display, EpisodeObject episode, ChannelObject channel)
            { Manager = manager; Display = display; Episode = episode; _channel = channel; }

            internal bool Matches(ProgrammeOwner other) => Manager == other.Manager && Display == other.Display
                && Episode == other.Episode && _channel == other._channel;
        }

        private static bool TryStaticOwner(out ProgrammeOwner owner)
        {
            owner = default;
            if (!ModPreferences.StaticFeedbackEnabled) return false;
            var manager = VisibleBroadcast();
            if (manager == null) return false;
            var display = manager.broadcastDisplay;
            var channel = manager.currentlyTunedChannel;
            var episode = display.episodeObject;
            if (channel == null || episode == null || episode.show == null || episode.show.channel == null
                || channel.channelNumber != episode.show.channel.channelNumber) return false;
            owner = new ProgrammeOwner(manager, display, episode, channel);
            return true;
        }

        internal struct SnowUpdate
        {
            internal ProgrammeOwner Owner;
            internal SnowChannels Snow;
            internal SnowEpisodeObject Asset;
            internal int Frame;
            internal bool PowerHeld, TrackingHeld;
        }

        private static bool OwnsSnow(SnowChannels snow, SnowEpisodeObject asset, out ProgrammeOwner owner) =>
            TryStaticOwner(out owner) && snow != null && snow == owner.Display.snowChannels
                && snow.isActiveAndEnabled && snow.renderTextureGameObject != null && snow.renderTextureGameObject.activeInHierarchy
                && asset != null && asset == owner.Episode.snowEpisodeObject;

        [HarmonyPatch(typeof(SnowChannels), "Update")]
        internal static class SnowUpdatePatch
        {
            // Four underscores inject the private field whose name starts with an underscore.
            public static void Prefix(SnowChannels __instance, SnowEpisodeObject ____snowEpisodeObject,
                bool ___needsReset1, bool ___needsReset2, out SnowUpdate __state)
            {
                __state = default;
                if (!OwnsSnow(__instance, ____snowEpisodeObject, out var owner)) return;
                __state = new SnowUpdate
                {
                    Owner = owner, Snow = __instance, Asset = ____snowEpisodeObject, Frame = Time.frameCount,
                    PowerHeld = ___needsReset1, TrackingHeld = ___needsReset2
                };
            }

            public static void Postfix(SnowChannels __instance, SnowEpisodeObject ____snowEpisodeObject,
                bool ___needsReset1, bool ___needsReset2, SnowUpdate __state)
            {
                HookLedger.MarkFired(typeof(SnowUpdatePatch));
                if (__state.Snow == null || !OwnsSnow(__instance, ____snowEpisodeObject, out var owner)
                    || !__state.Owner.Matches(owner) || ____snowEpisodeObject != __state.Asset)
                {
                    if (_lastSnow.Snow == __instance) _lastSnow = default;
                    return;
                }

                // The native flags are set after a nonzero shader write and cleared on
                // spring return. A new owner or frame gap starts at baseline, not a press.
                bool continuous = _lastSnow.Snow == __instance && _lastSnow.Asset == __state.Asset
                    && _lastSnow.Owner.Matches(owner) && unchecked(__state.Frame - _lastSnow.Frame) == 1;
                _lastSnow = __state;
                if (!continuous) return;
                bool power = !__state.PowerHeld && ___needsReset1;
                bool tracking = !__state.TrackingHeld && ___needsReset2;
                if (power && tracking) ScreenReader.SayLow(Loc.Get("static_power_tracking"));
                else if (power) ScreenReader.SayLow(Loc.Get("static_power"));
                else if (tracking) ScreenReader.SayLow(Loc.Get("static_tracking"));
            }
        }

        internal enum EffectAck { None, Trigger, Preview }

        internal struct EffectUpdate
        {
            internal ProgrammeOwner Owner;
            internal TVEffectsController Controller;
            internal int InitialIndex;
            internal bool InPreview;
            internal EffectAck Ack;
        }

        private static bool OwnsEffectUpdate(TVEffectsController controller) => controller != null
            && _effectUpdate.Controller == controller && controller.isActiveAndEnabled
            && TryStaticOwner(out var owner) && _effectUpdate.Owner.Matches(owner)
            && owner.Manager.tvEffectsController == controller;

        [HarmonyPatch(typeof(TVEffectsController), "Update")]
        internal static class EffectUpdatePatch
        {
            public static void Prefix(TVEffectsController __instance, out EffectUpdate __state)
            {
                __state = _effectUpdate;
                _effectUpdate = default;
                if (TryStaticOwner(out var owner) && __instance != null && __instance == owner.Manager.tvEffectsController
                    && __instance.isActiveAndEnabled)
                    _effectUpdate = new EffectUpdate { Owner = owner, Controller = __instance, InitialIndex = __instance.triggerEffectIndex };
            }

            public static void Postfix(TVEffectsController __instance)
            {
                HookLedger.MarkFired(typeof(EffectUpdatePatch));
                if (_effectUpdate.Ack == EffectAck.None || !OwnsEffectUpdate(__instance)) return;
                if (_effectUpdate.Ack == EffectAck.Trigger) ScreenReader.SayLow(Loc.Get("static_effect_triggered"));
                else if (_effectUpdate.InitialIndex != __instance.triggerEffectIndex) ScreenReader.SayLow(Loc.Get("static_effect_changed"));
                else ScreenReader.SayLow(Loc.Get("static_effect_previewed"));
            }

            // Never leak attribution into a later call, even if the native frame threw.
            public static void Finalizer(EffectUpdate __state) => _effectUpdate = __state;
        }

        [HarmonyPatch(typeof(TVEffectsController), "UserStaticEvent")]
        internal static class PreviewPatch
        {
            public static void Prefix(TVEffectsController __instance, out bool __state)
            {
                HookLedger.MarkFired(typeof(PreviewPatch));
                __state = _effectUpdate.InPreview;
                if (_effectUpdate.Controller == __instance) _effectUpdate.InPreview = true;
            }

            public static void Finalizer(bool __state) => _effectUpdate.InPreview = __state;
        }

        [HarmonyPatch(typeof(TVEffectsController), nameof(TVEffectsController.StaticEvent), new[]
        {
            typeof(TVEffectObject), typeof(float?), typeof(float), typeof(float?), typeof(float?), typeof(bool), typeof(bool)
        })]
        internal static class EffectCommitPatch
        {
            public static void Prefix(float? __1, float __2, bool __5, bool __6, out EffectAck __state)
            {
                // StaticEvent replaces the multiplier inside the native method. Use the
                // caller's arguments to distinguish manual trigger, Credits and ambience.
                __state = EffectAck.None;
                if (__5 || __6 || !__1.HasValue) return;
                if (_effectUpdate.InPreview) __state = EffectAck.Preview;
                else if (__1.Value == 0.5f && __2 == 1f) __state = EffectAck.Trigger;
            }

            public static void Postfix(TVEffectsController __instance, TVEffectObject __0, EffectAck __state)
            {
                HookLedger.MarkFired(typeof(EffectCommitPatch));
                if (__state == EffectAck.None || !OwnsEffectUpdate(__instance)) return;
                var effects = __instance.effects;
                int index = __instance.triggerEffectIndex;
                if (__0 == null || __0 != __instance.effectActive || effects == null || index < 1
                    || index >= effects.Count || effects[index] != __0) return;
                if (__state == EffectAck.Trigger && index != _effectUpdate.InitialIndex) return;
                _effectUpdate.Ack = __state;
            }
        }
    }
}
