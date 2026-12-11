using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using VampireCommandFramework;

namespace PathOfVrising;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInDependency("gg.deca.VampireCommandFramework")]
public class Plugin : BasePlugin
{
    Harmony _harmony;

    public override void Load()
    {
        // Plugin startup logic
        Log.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} version {MyPluginInfo.PLUGIN_VERSION} is loaded!");

        // VCF uses this same product-name boundary; solo hosts a separate server process.
        var isServer = UnityEngine.Application.productName == "VRisingServer";
        _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
        if (isServer)
        {
            Progression.ServerProgression.Initialize(Log);
            PatchDeclared(typeof(Progression.ProgressionServerTickPatch), typeof(ProjectM.ServerBootstrapSystem), "OnUpdate");
            PatchDeclared(typeof(Progression.ProgressionServerDestroyPatch), typeof(ProjectM.ServerBootstrapSystem), "OnDestroy");
            PatchDeclared(typeof(Progression.ProgressionWeaponSpawnPatch), typeof(ProjectM.Gameplay.Systems.WeaponLevelSystem_Spawn), "OnUpdate");
            PatchDeclared(typeof(Progression.ProgressionWeaponDestroyPatch), typeof(ProjectM.Gameplay.Systems.WeaponLevelSystem_Destroy), "OnUpdate");
            PatchDeclared(typeof(Progression.ProgressionArmorSpawnPatch), typeof(ProjectM.Gameplay.Systems.ArmorLevelSystem_Spawn), "OnUpdate");
            PatchDeclared(typeof(Progression.ProgressionArmorDestroyPatch), typeof(ProjectM.Gameplay.Systems.ArmorLevelSystem_Destroy), "OnUpdate");
            PatchDeclared(typeof(Progression.DeathExperiencePatch), typeof(ProjectM.DeathEventListenerSystem), "OnUpdate");
            CommandRegistry.RegisterAll();
            Log.LogInfo("Server progression: 7 patches installed; client HUD patches skipped.");
        }
        else
        {
            UI.ExperienceHud.Initialize(Config, Log);
            PatchDeclared(typeof(UI.ExperienceHudUpdatePatch), typeof(ProjectM.UI.UIDataSystem), "OnUpdate");
            PatchDeclared(typeof(UI.ExperienceHudDestroyPatch), typeof(ProjectM.UI.UIDataSystem), "OnDestroy");
            PatchDeclared(typeof(UI.ExperienceSyncPatch), typeof(ProjectM.UI.ClientChatSystem), "OnUpdate");
            Log.LogInfo("Client HUD: 3 patches installed; level/XP sync receiver active; server patches skipped.");
        }
    }

    void PatchDeclared(System.Type patchType, System.Type targetType, string methodName)
    {
        // Do not silently detour a shared ECS base method after a game update.
        var method = AccessTools.DeclaredMethod(targetType, methodName, System.Type.EmptyTypes);
        if (method == null || method.DeclaringType != targetType)
            throw new System.MissingMethodException(targetType.FullName, methodName);
        _harmony.CreateClassProcessor(patchType).Patch();
    }

    public override bool Unload()
    {
        UI.ExperienceHud.Shutdown();
        Progression.ServerProgression.Shutdown();
        CommandRegistry.UnregisterAssembly();
        _harmony?.UnpatchSelf();
        return true;
    }

    // // Uncomment for example commmand or delete

    // /// <summary> 
    // /// Example VCF command that demonstrated default values and primitive types
    // /// Visit https://github.com/decaprime/VampireCommandFramework for more info 
    // /// </summary>
    // /// <remarks>
    // /// How you could call this command from chat:
    // ///
    // /// .pathofvrising-example "some quoted string" 1 1.5
    // /// .pathofvrising-example boop 21232
    // /// .pathofvrising-example boop-boop
    // ///</remarks>
    // [Command("pathofvrising-example", description: "Example command from pathofvrising", adminOnly: true)]
    // public void ExampleCommand(ICommandContext ctx, string someString, int num = 5, float num2 = 1.5f)
    // { 
    //     ctx.Reply($"You passed in {someString} and {num} and {num2}");
    // }
}
