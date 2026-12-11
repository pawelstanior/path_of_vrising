using System;
using System.Globalization;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using Unity.Collections;
using Unity.Entities;

namespace PathOfVrising.UI;

[HarmonyPatch(typeof(ClientChatSystem), nameof(ClientChatSystem.OnUpdate))]
internal static class ExperienceSyncPatch
{
    const string Prefix = "[[POVXP1]]";

    [HarmonyPrefix]
    static void PrefixUpdate(ClientChatSystem __instance)
    {
        var world = __instance.World;
        if (world == null || !world.IsCreated || world.WorldType != WorldType.Client) return;

        var manager = world.EntityManager;
        var entities = __instance._ReceiveChatMessagesQuery.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var entity in entities)
            {
                if (!manager.Exists(entity) || !manager.HasComponent<ChatMessageServerEvent>(entity)) continue;
                var chatMessage = manager.GetComponentData<ChatMessageServerEvent>(entity);
                if (!chatMessage.MessageType.Equals(ServerChatMessageType.System)) continue;

                string message = chatMessage.MessageText.Value;
                if (!message.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                var values = message.Substring(Prefix.Length).Split('|');
                if (values.Length != 2
                    || !int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var level)
                    || !double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var experience)
                    || level < 0 || double.IsNaN(experience) || double.IsInfinity(experience) || experience < 0)
                    continue;

                ExperienceHud.SetServerProgress(level, experience);
                manager.DestroyEntity(entity);
            }
        }
        finally
        {
            entities.Dispose();
        }
    }
}
