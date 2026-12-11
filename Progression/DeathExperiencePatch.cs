using HarmonyLib;
using ProjectM;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Entities;
using System.Collections.Generic;

namespace PathOfVrising.Progression;

[HarmonyPatch(typeof(DeathEventListenerSystem), nameof(DeathEventListenerSystem.OnUpdate))]

internal static class DeathExperiencePatch
{
    private static readonly ManualLogSource Log = Logger.CreateLogSource("PathOfVrising.DeathTest");
    private static readonly HashSet<Entity> ProcessedVictims = new();
    private static World _processedWorld;

    [HarmonyPostfix]
    private static void Postfix(DeathEventListenerSystem __instance)
    {
        var world = __instance.World;
        if (_processedWorld == null || _processedWorld.Pointer != world.Pointer)
        {
            ProcessedVictims.Clear();
            _processedWorld = world;
        }

        var manager = world.EntityManager;
        var playerQuery = manager.CreateEntityQuery(
            Unity.Entities.ComponentType.ReadOnly<PlayerCharacter>());
        var players = playerQuery.ToEntityArray(Allocator.Temp);
        var deaths = __instance._DeathEventQuery.ToComponentDataArray<DeathEvent>(Allocator.Temp);

        try
        {
            for (var i = 0; i < deaths.Length; i++)
            {
                var death = deaths[i];
                var killerIsPlayer = false;

                for (var playerIndex = 0; playerIndex < players.Length; playerIndex++)
                {
                    if (players[playerIndex] == death.Killer)
                    {
                        killerIsPlayer = true;
                        break;
                    }
                }

                var victimExists = manager.Exists(death.Died);
                var hasUnitLevel = victimExists && manager.HasComponent<UnitLevel>(death.Died);
                var hasHealth = victimExists && manager.HasComponent<Health>(death.Died);
                var hasMovement = victimExists && manager.HasComponent<Movement>(death.Died);
                var victimLevel = hasUnitLevel
                    ? manager.GetComponentData<UnitLevel>(death.Died).Level._Value
                    : -1;
                var victimMaxHealth = hasHealth
                    ? manager.GetComponentData<Health>(death.Died).MaxHealth._Value
                    : -1f;
                var hasVBlood = victimExists && manager.HasComponent<VBloodConsumeSource>(death.Died);
                var hasBlockFeedBuff = victimExists && manager.HasComponent<BlockFeedBuff>(death.Died);
                var hasTrader = victimExists && manager.HasComponent<Trader>(death.Died);
                var isRewardableUnit = hasUnitLevel && hasMovement
                    && !hasBlockFeedBuff && !hasTrader;

                var victimPrefab = "brak lub encja już usunięta";
                if (victimExists && manager.HasComponent<Stunlock.Core.PrefabGUID>(death.Died))
                {
                    victimPrefab = manager.GetComponentData<Stunlock.Core.PrefabGUID>(death.Died).ToString();
                }

                if (!victimExists || !killerIsPlayer || !isRewardableUnit || !hasHealth) continue;
                if (ProcessedVictims.Contains(death.Died)) continue;

                try
                {
                    ServerProgression.GrantUnitExperience(
                        world, death.Killer, victimLevel, victimMaxHealth, hasVBlood);
                    ProcessedVictims.Add(death.Died);
                }
                catch (System.Exception ex)
                {
                    Log.LogError($"XP award failed for victim {death.Died}: {ex}");
                }
            }
        }
        finally
        {
            deaths.Dispose();
            players.Dispose();
            playerQuery.Dispose();
        }
    }
}