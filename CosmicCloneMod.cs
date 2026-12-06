using System;
using System.Collections.Generic;
using System.Reflection;
using Modding;
using UnityEngine;

namespace CosmicClone
{
    public sealed class CosmicCloneMod : Mod, IGlobalSettings<GlobalSettings>, IMenuMod
    {
        internal static GlobalSettings Settings = new GlobalSettings();
        internal const string HealingWarningText = "WARNING: Initial Spawn Delay is under 1.2s — Focus healing will be impossible!";
        internal static float HealingWarningUntil = -1f;
        private GameObject _controllerObject;
        private GameObject _warningObject;

        public override string GetVersion() { return "1.0.0"; }
        public void OnLoadGlobal(GlobalSettings settings) { Settings = settings ?? new GlobalSettings(); }
        public GlobalSettings OnSaveGlobal() { return Settings; }
        public bool ToggleButtonInsideMenu { get { return false; } }

        public List<IMenuMod.MenuEntry> GetMenuData(IMenuMod.MenuEntry? toggleButtonEntry)
        {
            var entries = new List<IMenuMod.MenuEntry>();
            if (toggleButtonEntry.HasValue) entries.Add(toggleButtonEntry.Value);
            entries.Add(new IMenuMod.MenuEntry("Mod Enabled", new[] { "On", "Off" }, null,
                i => { Settings.ModEnabled = i == 0; RefreshController(); },
                () => Settings.ModEnabled ? 0 : 1));

            var counts = new[] { 1, 2, 3, 4, 5 };
            entries.Add(new IMenuMod.MenuEntry("Clone Count", new[] { "1", "2", "3", "4", "5" }, null,
                i => { Settings.CloneCount = counts[Mathf.Clamp(i, 0, counts.Length - 1)]; RefreshController(); },
                () => ClosestIntIndex(counts, Settings.CloneCount)));

            var initialDelays = MakeOptions(0.5f, 5f, 0.5f);
            string delayDescription = Settings.InitialSpawnDelay < 1.2f ? "WARNING: Too fast to Focus heal!" : string.Empty;
            entries.Add(new IMenuMod.MenuEntry("Initial Spawn Delay", FormatOptions(initialDelays), delayDescription,
                i =>
                {
                    Settings.InitialSpawnDelay = initialDelays[Mathf.Clamp(i, 0, initialDelays.Length - 1)];
                    RefreshController();
                    ShowHealingWarningIfNeeded();
                    RefreshMenuData();
                },
                () => ClosestFloatIndex(initialDelays, Settings.InitialSpawnDelay)));

            var spacings = MakeOptions(0.5f, 3f, 0.5f);
            entries.Add(new IMenuMod.MenuEntry("Clone Spacing", FormatOptions(spacings), null,
                i => { Settings.CloneSpacing = spacings[Mathf.Clamp(i, 0, spacings.Length - 1)]; RefreshController(); },
                () => ClosestFloatIndex(spacings, Settings.CloneSpacing)));

            var damages = new[] { 1, 2, 4 };
            entries.Add(new IMenuMod.MenuEntry("Clone Damage", new[] { "1", "2", "4" }, null,
                i => { Settings.CloneDamage = damages[Mathf.Clamp(i, 0, damages.Length - 1)]; },
                () => ClosestIntIndex(damages, Settings.CloneDamage)));

            var colors = new[] { "Shadow Purple", "Void Black", "Crimson Red" };
            entries.Add(new IMenuMod.MenuEntry("Clone Color", colors, null,
                i => { Settings.Color = (CloneColor)Mathf.Clamp(i, 0, colors.Length - 1); RefreshController(); },
                () => Mathf.Clamp((int)Settings.Color, 0, colors.Length - 1)));
            return entries;
        }

        public override void Initialize()
        {
            _warningObject = new GameObject("CosmicCloneWarningOverlay");
            UnityEngine.Object.DontDestroyOnLoad(_warningObject);
            _warningObject.AddComponent<HealingWarningOverlay>();
            ModHooks.AfterSavegameLoadHook += OnAfterSavegameLoad;
            ModHooks.NewGameHook += OnNewGame;
            ModHooks.HeroUpdateHook += OnHeroUpdate;
            ModHooks.AfterPlayerDeadHook += OnAfterPlayerDead;
            EnsureController();
        }

        internal static void ShowHealingWarningIfNeeded()
        {
            HealingWarningUntil = Settings.InitialSpawnDelay < 1.2f ? Time.unscaledTime + 5f : -1f;
        }

        private void EnsureController()
        {
            if (_controllerObject != null) return;
            _controllerObject = new GameObject("CosmicCloneController");
            UnityEngine.Object.DontDestroyOnLoad(_controllerObject);
            _controllerObject.AddComponent<CloneController>();
        }

        private void OnAfterSavegameLoad(SaveGameData data)
        {
            EnsureController();
            var controller = _controllerObject.GetComponent<CloneController>();
            if (controller != null) controller.BeginInitialBenchWait(false);
        }

        private void OnNewGame()
        {
            EnsureController();
            var controller = _controllerObject.GetComponent<CloneController>();
            if (controller != null) controller.BeginInitialBenchWait(true);
        }

        private void OnAfterPlayerDead()
        {
            EnsureController();
            var controller = _controllerObject.GetComponent<CloneController>();
            if (controller != null) controller.BeginInitialBenchWait(false);
        }

        private void OnHeroUpdate()
        {
            if (HeroController.instance == null) return;
            EnsureController();
            var controller = _controllerObject.GetComponent<CloneController>();
            if (controller != null) controller.HandleHeroUpdate(HeroController.instance);
        }

        private void RefreshController()
        {
            if (_controllerObject == null) EnsureController();
            var controller = _controllerObject == null ? null : _controllerObject.GetComponent<CloneController>();
            if (controller != null) controller.SettingsChanged();
        }

        private void RefreshMenuData()
        {
            // Rebuild the entry data and update an already-open horizontal option if the Modding API has one alive.
            GetMenuData(null);
            string description = Settings.InitialSpawnDelay < 1.2f ? "WARNING: Too fast to Focus heal!" : string.Empty;
            var options = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null || option.GetType().Name != "MenuOptionHorizontal") continue;
                if (!IsDelayOption(option)) continue;
                SetDescription(option, description);
            }
        }

        private static bool IsDelayOption(MonoBehaviour option)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (option.gameObject.name.IndexOf("Initial Spawn Delay", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (Type type = option.GetType(); type != null; type = type.BaseType)
            {
                var fields = type.GetFields(flags | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                    if (fields[i].FieldType == typeof(string) &&
                        string.Equals(fields[i].GetValue(option) as string, "Initial Spawn Delay", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void SetDescription(MonoBehaviour option, string description)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (Type type = option.GetType(); type != null; type = type.BaseType)
            {
                var fields = type.GetFields(flags | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                    if (fields[i].FieldType == typeof(string) && fields[i].Name.IndexOf("description", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        try { fields[i].SetValue(option, description); }
                        catch { }
                    }
                var properties = type.GetProperties(flags | BindingFlags.DeclaredOnly);
                for (int i = 0; i < properties.Length; i++)
                    if (properties[i].PropertyType == typeof(string) && properties[i].CanWrite &&
                        properties[i].Name.IndexOf("description", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        try { properties[i].SetValue(option, description, null); }
                        catch { }
                    }
            }
        }

        private static float[] MakeOptions(float minimum, float maximum, float step)
        {
            int count = Mathf.RoundToInt((maximum - minimum) / step) + 1;
            var values = new float[count];
            for (int i = 0; i < count; i++) values[i] = minimum + i * step;
            return values;
        }

        private static string[] FormatOptions(float[] values)
        {
            return Array.ConvertAll(values, value => value.ToString("0.0") + "s");
        }

        private static int ClosestFloatIndex(float[] values, float value)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
                if (Mathf.Abs(values[i] - value) < Mathf.Abs(values[best] - value)) best = i;
            return best;
        }

        private static int ClosestIntIndex(int[] values, int value)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
                if (Mathf.Abs(values[i] - value) < Mathf.Abs(values[best] - value)) best = i;
            return best;
        }
    }

    internal sealed class HealingWarningOverlay : MonoBehaviour
    {
        private void OnGUI()
        {
            if (Time.unscaledTime > CosmicCloneMod.HealingWarningUntil) return;
            var oldColor = GUI.color;
            GUI.color = new Color(1f, 0.82f, 0.42f, 1f);
            var style = new GUIStyle(GUI.skin.box);
            style.fontSize = 17;
            style.alignment = TextAnchor.MiddleCenter;
            GUI.Box(new Rect((Screen.width - 900f) * 0.5f, 20f, 900f, 52f), CosmicCloneMod.HealingWarningText, style);
            GUI.color = oldColor;
        }
    }
}
