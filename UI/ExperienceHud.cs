using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PathOfVrising.UI;

// Read-only client presentation. No XP simulation or server-side component writes.
internal static class ExperienceHud
{
    const string RootName = "PathOfVrising.ExperienceHud";
    static ConfigEntry<bool> _enabled;
    static ConfigEntry<float> _size, _offsetX, _offsetY;
    static ManualLogSource _log;
    static bool _running;
    static IntPtr _owner;
    static GameObject _root;
    static RectTransform _rect;
    static TextMeshProUGUI _level, _experience;
    static Image _xpFill;
    static int _serverLevel;
    static double _serverExperience;
    static bool _hasServerProgress;
    static readonly List<Object> _assets = new();
    static float _nextUpdate, _retryAfter;
    static string _lastLevel;
    static bool _reportedError;
    static readonly HashSet<string> _stages = new();
    static void Stage(string value)
    {
        if (_stages.Add(value)) _log.LogInfo("Experience HUD: " + value);
    }

    internal static void Initialize(ConfigFile config, ManualLogSource log)
    {
        _log = log;
        _enabled = config.Bind("ExperienceHud", "Enabled", true, "Show the client level and XP HUD.");
        _size = config.Bind("ExperienceHud", "Size", 210f,
            new ConfigDescription("Square size in the game HUD canvas units.", new AcceptableValueRange<float>(80f, 480f)));
        _offsetX = config.Bind("ExperienceHud", "OffsetX", 80f,
            new ConfigDescription("Left edge offset in HUD canvas units.", new AcceptableValueRange<float>(0f, 3840f)));
        _offsetY = config.Bind("ExperienceHud", "OffsetY", 24f,
            new ConfigDescription("Bottom edge offset in HUD canvas units.", new AcceptableValueRange<float>(0f, 2160f)));
        _running = true;
        _retryAfter = 0;
        _reportedError = false;
        _stages.Clear();
        Stage("diagnostic build 2 initialized; enabled=" + _enabled.Value);
    }

    internal static void Shutdown()
    {
        _running = false;
        Clear();
        _hasServerProgress = false;
    }

    internal static void SetServerProgress(int level, double experience)
    {
        if (level < 0 || double.IsNaN(experience) || double.IsInfinity(experience) || experience < 0) return;
        _serverLevel = level;
        _serverExperience = experience;
        _hasServerProgress = true;
    }

    internal static void OnWorldDestroyed(UIDataSystem system)
    {
        if (_owner == system.Pointer)
        {
            Clear();
            _hasServerProgress = false;
        }
    }

    internal static void Tick(UIDataSystem system)
    {
        if (!_running) return;
        Stage("UIDataSystem update received");
        try
        {
            var world = system.World;
            // Use the game-specific world type, not generic Unity WorldFlags.
            // Single-player also has a Server world: never create UI there.
            if (world == null || !world.IsCreated) { Stage("waiting for world"); return; }
            if (world.WorldType != WorldType.Client) { Stage("skipping world type " + world.WorldType); return; }
            if (!_enabled.Value)
            {
                Stage("disabled in config");
                Clear();
                return;
            }
            // Resolve the local character in this client world, not through LocalUser.
            if (!ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var character, world))
            {
                Stage("waiting for local character: ConsoleShared lookup returned false");
                Clear();
                return;
            }
            if (!system.EntityManager.Exists(character))
            {
                Stage("waiting for local character: resolved entity does not exist in client world");
                Clear();
                return;
            }
            Stage("local character resolved in client world");
            var canvas = system.UI?.CanvasBase;
            if (canvas == null)
            {
                Stage("waiting for CanvasBase");
                Clear();
                return;
            }
            if (!canvas.HUDParent)
            {
                Stage("waiting for HUDParent");
                Clear();
                return;
            }
            var parent = canvas.HUDParent;
            if (_owner != system.Pointer || (_root && _rect.parent != parent)) Clear();
            // Hide immediately during transitions rather than leave a stale character level.
            if (!system.EntityManager.HasComponent<Equipment>(character))
            {
                Stage("waiting for Equipment component");
                if (_root) _root.SetActive(false);
                return;
            }
            if (Time.unscaledTime < _retryAfter) return;
            if (!_root)
            {
                var template = system.UI.BottomBar?.Text_CurrentHealth?.Text;
                if (!template || !template.font) { Stage("waiting for BottomBar health text/font"); return; } // Wait for actual game font initialization.
                Stage("creating graphics");
                Create(parent, template);
                Stage("graphics created");
                _owner = system.Pointer;
                _nextUpdate = 0;
            }
            if (!_root.activeSelf) _root.SetActive(true);
            if (Time.unscaledTime < _nextUpdate) return;
            _nextUpdate = Time.unscaledTime + 0.1f;
            ApplyLayout(parent);
            var gearLevel = system.EntityManager.GetComponentData<Equipment>(character).GetFullLevel();
            var text = _hasServerProgress
                ? _serverLevel.ToString(CultureInfo.InvariantCulture)
                : float.IsFinite(gearLevel)
                    ? Mathf.FloorToInt(Mathf.Max(0, gearLevel)).ToString(CultureInfo.InvariantCulture)
                    : "--";
            if (text != _lastLevel)
            {
                _level.text = text;
                _lastLevel = text;
            }

            if (_hasServerProgress)
            {
                var currentThreshold = PathOfVrising.Progression.XpCurve.GetExperienceForLevel(_serverLevel);
                var nextThreshold = PathOfVrising.Progression.XpCurve.GetExperienceForLevel(_serverLevel + 1);
                var needed = Math.Max(1d, nextThreshold - currentThreshold);
                var earnedThisLevel = Math.Max(0d, _serverExperience - currentThreshold);
                _xpFill.fillAmount = Mathf.Clamp01((float)(earnedThisLevel / needed));
                _experience.text = $"{FormatXp(_serverExperience)} / {FormatXp(nextThreshold)} XP";
            }
            else
            {
                _xpFill.fillAmount = 0f;
                _experience.text = "-- XP";
            }
        }
        catch (Exception ex)
        {
            Clear();
            _retryAfter = Time.unscaledTime + 5f;
            if (!_reportedError)
            {
                _reportedError = true;
                _log.LogError($"Experience HUD could not update (retrying every 5 seconds): {ex}");
            }
        }
    }

    static void Create(RectTransform parent, TextMeshProUGUI template)
    {
        // Defensive stale-root removal; only ever touch our uniquely named child.
        var stale = parent.Find(RootName);
        if (stale)
        {
            stale.gameObject.SetActive(false);
            Object.Destroy(stale.gameObject);
        }
        _root = new GameObject(RootName);
        _root.SetActive(false);
        _root.layer = parent.gameObject.layer;
        _rect = _root.AddComponent<RectTransform>();
        _rect.SetParent(parent, false);
        _rect.anchorMin = _rect.anchorMax = Vector2.zero;
        _rect.pivot = Vector2.zero;
        _rect.localScale = Vector3.one;
        var group = _root.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.ignoreParentGroups = false;
        AddLayer("center-background.png");
        AddLayer("xp-track.png");
        var fill = AddLayer("xp-fill.png");
        _xpFill = fill;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Radial360;
        fill.fillOrigin = (int)Image.Origin360.Top;
        fill.fillClockwise = true;
        fill.fillAmount = 0f; // Deliberately empty until a real XP backend exists.
        AddLayer("frame.png");
        var label = Child("GearLevel");
        _level = label.AddComponent<TextMeshProUGUI>();
        _level.font = template.font;
        _level.fontSharedMaterial = template.fontSharedMaterial;
        _level.alignment = TextAlignmentOptions.Center;
        _level.color = new Color(0.94f, 0.85f, 0.66f, 1f);
        _level.raycastTarget = false;
        _level.richText = false;
        _level.enableWordWrapping = false;
        _level.text = "--";
        var experienceObject = Child("ExperienceText");
        var experienceRect = experienceObject.GetComponent<RectTransform>();
        experienceRect.anchorMin = new Vector2(0.08f, 0.12f);
        experienceRect.anchorMax = new Vector2(0.92f, 0.30f);
        _experience = experienceObject.AddComponent<TextMeshProUGUI>();
        _experience.font = template.font;
        _experience.fontSharedMaterial = template.fontSharedMaterial;
        _experience.alignment = TextAlignmentOptions.Center;
        _experience.color = new Color(0.85f, 0.76f, 0.65f, 1f);
        _experience.raycastTarget = false;
        _experience.richText = false;
        _experience.enableWordWrapping = false;
        _experience.text = "-- XP";
        ApplyLayout(parent);
        _root.SetActive(true);
    }

    static GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.layer = _root.layer;
        var rect = child.AddComponent<RectTransform>();
        rect.SetParent(_rect, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        return child;
    }

    static Image AddLayer(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PathOfVrising.Assets.Hud." + file)
            ?? throw new InvalidOperationException("Missing embedded HUD resource: " + file);
        using var data = new MemoryStream();
        stream.CopyTo(data);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        _assets.Add(texture);
        texture.name = RootName + "." + file;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        if (!ImageConversion.LoadImage(texture, data.ToArray(), true))
            throw new InvalidOperationException("Cannot decode HUD resource: " + file);
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _assets.Add(sprite);
        var image = Child(file).AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        image.color = Color.white;
        image.preserveAspect = true;
        return image;
    }

    static string FormatXp(double value) => Math.Floor(value).ToString("N0", CultureInfo.InvariantCulture);

    static float Safe(float value, float fallback) => float.IsFinite(value) ? value : fallback;

    static void ApplyLayout(RectTransform parent)
    {
        float size = Mathf.Clamp(Safe(_size.Value, 210f), 80f, 480f);
        _rect.sizeDelta = new Vector2(size, size);
        float x = Mathf.Clamp(Safe(_offsetX.Value, 80f), 0f, Mathf.Max(0, parent.rect.width - size));
        float y = Mathf.Clamp(Safe(_offsetY.Value, 24f), 0f, Mathf.Max(0, parent.rect.height - size));
        _rect.anchoredPosition = new Vector2(x, y);
        _level.fontSize = size * 0.25f;
        _experience.fontSize = size * 0.075f;
    }

    static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false); // Destroy is deferred until the end of the Unity frame.
            Object.Destroy(_root);
        }
        _root = null;
        _rect = null;
        _level = null;
        _experience = null;
        _xpFill = null;
        // Sprites depend on textures; destroy them first.
        for (int i = _assets.Count - 1; i >= 0; i--)
            if (_assets[i]) Object.Destroy(_assets[i]);
        _assets.Clear();
        _owner = IntPtr.Zero;
        _lastLevel = null;
        _nextUpdate = 0;
    }
}

[HarmonyPatch(typeof(UIDataSystem), nameof(UIDataSystem.OnUpdate))]
internal static class ExperienceHudUpdatePatch
{
    [HarmonyPostfix]
    static void Postfix(UIDataSystem __instance) => ExperienceHud.Tick(__instance);
}

[HarmonyPatch(typeof(UIDataSystem), nameof(UIDataSystem.OnDestroy))]
internal static class ExperienceHudDestroyPatch
{
    [HarmonyPrefix]
    static void Prefix(UIDataSystem __instance) => ExperienceHud.OnWorldDestroyed(__instance);
}
