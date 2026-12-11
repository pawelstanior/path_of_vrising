using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.Gameplay.Systems;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace PathOfVrising.Progression;

// All calls run on the server ECS thread. JSON is read once per player/world and
// written only by commands; ordinary updates only repair changed Equipment values.
internal static class ServerProgression
{
    static ManualLogSource _log;
    static bool _running;
    static World _world;
    static EntityQuery _players, _settings;
    static bool _hasQueries;
    static string _directory, _runtimeSavePath;
    static long _retryAfter, _bootstrapAfter;
    static readonly Dictionary<ulong, long> PlayerRetryAfter = new();
    static readonly Dictionary<ulong, string> LastProgressSync = new();
    static readonly HashSet<ulong> ConnectedPlayers = new();
    // Equipment uses floats: every integer through this bound is exactly representable.
    internal const int MaximumLevel = 16777216;

    internal static void Initialize(ManualLogSource log)
    {
        _log = log;
        _running = true;
    }

    internal static void Shutdown()
    {
        _running = false;
        ClearWorld();
    }

    static void ClearWorld()
    {
        if (_hasQueries && _world != null && _world.IsCreated)
        {
            _players.Dispose();
            _settings.Dispose();
        }
        _hasQueries = false;
        _world = null;
        _directory = _runtimeSavePath = null;
        _retryAfter = _bootstrapAfter = 0;
        PlayerRetryAfter.Clear();
        LastProgressSync.Clear();
        ConnectedPlayers.Clear();
        ProgressionService.Shutdown();
    }

    internal static void WorldDestroyed(World world)
    {
        try
        {
            if (_world != null && _world.Pointer == world.Pointer) ClearWorld();
        }
        catch (Exception ex) { _log.LogError("Progression world cleanup failed: " + ex); }
    }

    static bool Prepare(World world)
    {
        if (!_running || world == null || !world.IsCreated || world.WorldType != WorldType.Server) return false;
        if (_world != null && _world.Pointer != world.Pointer)
        {
            if (_world.IsCreated) throw new InvalidOperationException("Multiple live server worlds are not supported.");
            ClearWorld();
        }
        if (!_hasQueries)
        {
            _world = world;
            _players = world.EntityManager.CreateEntityQuery(new ComponentType[]
                { ComponentType.ReadOnly<PlayerCharacter>(), ComponentType.ReadWrite<Equipment>() });
            try
            {
                _settings = world.EntityManager.CreateEntityQuery(new ComponentType[]
                    { ComponentType.ReadOnly<ServerRuntimeSettings>() });
                _hasQueries = true;
            }
            catch { _players.Dispose(); throw; }
        }
        if (_settings.CalculateEntityCount() != 1) return false;
        var runtime = _settings.GetSingleton<ServerRuntimeSettings>();
        var savePath = runtime.SaveDirectoryPath.ToString();
        if (_directory != null && _runtimeSavePath == savePath) return true;
        var directory = WorldProgressionPath.Resolve(Paths.BepInExRootPath, savePath);
        if (_directory != directory)
        {
            // Fail closed on initialization errors: never continue with another worlds cache.
            _directory = null;
            ProgressionService.Shutdown();
            PlayerRetryAfter.Clear();
            ProgressionService.Initialize(directory);
            _directory = directory;
            _runtimeSavePath = savePath;
            _log.LogInfo("Manual progression world ready: " + directory);
        }
        return true;
    }

    internal static void Tick(World world, bool fallback = false)
    {
        if (!_running || world == null || !world.IsCreated || world.WorldType != WorldType.Server) return;
        var now = Environment.TickCount64;
        if (now < _retryAfter || (fallback && now < _bootstrapAfter)) return;
        if (fallback) _bootstrapAfter = now + 500;
        try
        {
            if (!Prepare(world)) return;
            var manager = world.EntityManager;
            // Native systems may schedule jobs: finish writers before reading/writing Equipment.
            manager.CompleteAllTrackedJobs();
            var characters = _players.ToEntityArray(Allocator.Temp);
            var connectedNow = new HashSet<ulong>();
            try
            {
                for (int i = 0; i < characters.Length; i++)
                {
                    var character = characters[i];
                    var userEntity = manager.GetComponentData<PlayerCharacter>(character).UserEntity;
                    if (!manager.Exists(userEntity) || !manager.HasComponent<User>(userEntity)) continue;
                    var user = manager.GetComponentData<User>(userEntity);
                    if (!user.IsConnected || user.IsBot || user.PlatformId == 0) continue;
                    if (PlayerRetryAfter.TryGetValue(user.PlatformId, out var retry) && now < retry) continue;
                    try
                    {
                        var progress = ProgressionService.GetOrCreate(user.PlatformId.ToString(CultureInfo.InvariantCulture));
                        Apply(manager, character, progress.Level);
                        connectedNow.Add(user.PlatformId);
                        SendProgress(user, progress, !ConnectedPlayers.Contains(user.PlatformId));
                        PlayerRetryAfter.Remove(user.PlatformId);
                    }
                    catch (Exception ex)
                    {
                        PlayerRetryAfter[user.PlatformId] = now + 30000;
                        _log.LogError($"Manual progression for {user.PlatformId} failed (retry in 30s; file left unchanged): {ex}");
                    }
                }
            }
            finally { characters.Dispose(); }
            ConnectedPlayers.Clear();
            foreach (var platformId in connectedNow) ConnectedPlayers.Add(platformId);
        }
        catch (Exception ex)
        {
            _retryAfter = now + 5000;
            _log.LogError("Manual progression unavailable (retry in 5s): " + ex);
        }
    }

    static void Apply(EntityManager manager, Entity character, int level)
    {
        if (level < 0 || level > MaximumLevel)
            throw new InvalidOperationException("Saved level is outside the exactly representable Equipment range.");
        var equipment = manager.GetComponentData<Equipment>(character);
        if (equipment.WeaponLevel._Value == level && equipment.ArmorLevel._Value == 0f && equipment.SpellLevel._Value == 0f) return;
        // Preserve slots, item entities, durability, item stats and unlocks. Only the
        // three character-level totals change; the weapon total carries the manual level.
        equipment.WeaponLevel._Value = level;
        equipment.ArmorLevel._Value = equipment.SpellLevel._Value = 0f;
        manager.SetComponentData(character, equipment);
    }

    static void SendProgress(User user, PlayerProgress progress, bool force = false)
    {
        var platformId = user.PlatformId;
        var payload = progress.Level.ToString(CultureInfo.InvariantCulture) + "|" +
            progress.Experience.ToString("R", CultureInfo.InvariantCulture);
        if (!force && LastProgressSync.TryGetValue(platformId, out var previous) && previous == payload) return;

        var message = new FixedString512Bytes("[[POVXP1]]" + payload);
        ServerChatUtils.SendSystemMessageToClient(_world.EntityManager, user, ref message);
        LastProgressSync[platformId] = payload;
    }

    internal static void GrantUnitExperience(World world, Entity character, int mobLevel, double mobMaxHealth, bool isVBlood)
    {
        if (!Prepare(world)) throw new InvalidOperationException("Server progression is not ready.");
        var manager = world.EntityManager;
        manager.CompleteAllTrackedJobs();
        if (!manager.Exists(character) || !manager.HasComponent<PlayerCharacter>(character))
            throw new InvalidOperationException("Killer character is not valid.");
        var userEntity = manager.GetComponentData<PlayerCharacter>(character).UserEntity;
        if (!manager.Exists(userEntity) || !manager.HasComponent<User>(userEntity))
            throw new InvalidOperationException("Killer user is not valid.");
        var user = manager.GetComponentData<User>(userEntity);
        if (user.PlatformId == 0 || user.IsBot || !user.IsConnected) return;

        var playerId = user.PlatformId.ToString(CultureInfo.InvariantCulture);
        var before = ProgressionService.GetOrCreate(playerId);
        var oldExperience = before.Experience;
        var oldLevel = before.Level;
        var reward = XpRewardCalculator.CalculateNormalMobExperience(mobLevel, mobMaxHealth, oldLevel);
        if (reward <= 0) return;

        var progress = ProgressionService.GrantExperience(playerId, reward);
        Apply(manager, character, progress.Level);
        SendProgress(user, progress);
        var unitType = isVBlood ? "VBlood" : "normal";
        _log.LogInfo($"XP awarded: player={user.PlatformId}, unitType={unitType}, unitLevel={mobLevel}, unitMaxHealth={mobMaxHealth:F2}, reward={reward:F2}, XP={oldExperience:F2}->{progress.Experience:F2}, level={oldLevel}->{progress.Level}.");
    }

    internal static void SetLevel(ChatCommandContext ctx, int level)
    {
        if (level < 0 || level > MaximumLevel)
        {
            ctx.Reply($"Poziom musi być w zakresie 0..{MaximumLevel}.");
            return;
        }
        try
        {
            World server = null;
            foreach (var candidate in World.s_AllWorlds)
            {
                if (!candidate.IsCreated || candidate.WorldType != WorldType.Server) continue;
                if (server != null) throw new InvalidOperationException("Multiple server worlds found.");
                server = candidate;
            }
            if (!Prepare(server)) throw new InvalidOperationException("Server world/save settings are not ready.");
            var manager = server.EntityManager;
            manager.CompleteAllTrackedJobs();
            var character = ctx.Event.SenderCharacterEntity;
            var userEntity = ctx.Event.SenderUserEntity;
            if (!manager.Exists(character) || !manager.HasComponent<PlayerCharacter>(character)
                || !manager.HasComponent<Equipment>(character) || !manager.Exists(userEntity)
                || !manager.HasComponent<User>(userEntity)
                || manager.GetComponentData<PlayerCharacter>(character).UserEntity != userEntity)
                throw new InvalidOperationException("Player character is not ready.");
            var user = manager.GetComponentData<User>(userEntity);
            if (user.PlatformId == 0 || user.IsBot || !user.IsConnected || user.PlatformId != ctx.User.PlatformId)
                throw new InvalidOperationException("Player identity is not valid.");
            // Save first: a disk error must not grant an unsaved level or alter the cache.
            ProgressionService.SetLevel(user.PlatformId.ToString(CultureInfo.InvariantCulture), level);
            Apply(manager, character, level);
            SendProgress(user, ProgressionService.GetOrCreate(user.PlatformId.ToString(CultureInfo.InvariantCulture)), true);
            var actual = manager.GetComponentData<Equipment>(character).GetFullLevel();
            if (actual != level) throw new InvalidOperationException($"Equipment reports {actual}, expected {level}.");
            PlayerRetryAfter.Remove(user.PlatformId);
            ctx.Reply($"Zapisano i ustawiono poziom: {level}.");
        }
        catch (Exception ex)
        {
            _log.LogError("Manual level command failed: " + ex);
            ctx.Reply("Nie udało się potwierdzić zmiany poziomu. Sprawdź log serwera; jeśli zapis się udał, poziom zostanie zastosowany ponownie.");
        }
    }
}

// Reapply after the native modifier pass, including gear and temporary modifiers.
[HarmonyPatch(typeof(ModificationSystem), nameof(ModificationSystem.OnUpdate))]
internal static class ProgressionModifierPatch
{
    [HarmonyPostfix]
    static void Postfix(ModificationSystem __instance) => ServerProgression.Tick(__instance.World);
}

// Also catches login, respawn and periods without modifier updates (twice per second).
[HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnUpdate))]
internal static class ProgressionServerTickPatch
{
    [HarmonyPostfix]
    static void Postfix(ServerBootstrapSystem __instance) => ServerProgression.Tick(__instance.World, true);
}

[HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnDestroy))]
internal static class ProgressionServerDestroyPatch
{
    [HarmonyPrefix]
    static void Prefix(ServerBootstrapSystem __instance) => ServerProgression.WorldDestroyed(__instance.World);
}

// These managed native systems can change the totals during equipment swaps.
// Keep our query independent of generated private query names in game updates.
[HarmonyPatch(typeof(WeaponLevelSystem_Spawn), nameof(WeaponLevelSystem_Spawn.OnUpdate))]
internal static class ProgressionWeaponSpawnPatch
{
    [HarmonyPostfix]
    static void Postfix(WeaponLevelSystem_Spawn __instance) => ServerProgression.Tick(__instance.World);
}

[HarmonyPatch(typeof(WeaponLevelSystem_Destroy), nameof(WeaponLevelSystem_Destroy.OnUpdate))]
internal static class ProgressionWeaponDestroyPatch
{
    [HarmonyPostfix]
    static void Postfix(WeaponLevelSystem_Destroy __instance) => ServerProgression.Tick(__instance.World);
}

[HarmonyPatch(typeof(ArmorLevelSystem_Spawn), nameof(ArmorLevelSystem_Spawn.OnUpdate))]
internal static class ProgressionArmorSpawnPatch
{
    [HarmonyPostfix]
    static void Postfix(ArmorLevelSystem_Spawn __instance) => ServerProgression.Tick(__instance.World);
}

[HarmonyPatch(typeof(ArmorLevelSystem_Destroy), nameof(ArmorLevelSystem_Destroy.OnUpdate))]
internal static class ProgressionArmorDestroyPatch
{
    [HarmonyPostfix]
    static void Postfix(ArmorLevelSystem_Destroy __instance) => ServerProgression.Tick(__instance.World);
}
