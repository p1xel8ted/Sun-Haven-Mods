

// ReSharper disable SuggestBaseTypeForParameter

namespace AutoTools;

[Harmony]
[SuppressMessage("ReSharper", "InconsistentNaming")]
public static class Patches
{
    private static readonly HashSet<EnemyAI> Enemies = new();
    private static Collider2D _retryCollider;
    private static short _scene;

    internal static bool EnemyInArea()
    {
        Enemies.RemoveWhere(enemy => !enemy || enemy._dead || !enemy.isActiveAndEnabled || !enemy.Active || !enemy.SameScene);
        return Enemies.Any(enemy => !Plugin.UseCombatRange.Value || Utils.GetDistance(enemy) <= Plugin.CombatRange.Value);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.FixedUpdateOLD))]
    [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Awake))]
    private static void TrackEnemy(EnemyAI __instance)
    {
        if (__instance is NPCAI || __instance._dead || !__instance.isActiveAndEnabled || !__instance.Active || !__instance.SameScene) return;
        Enemies.Add(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(UIHandler), nameof(UIHandler.ResetEventsAfterLoadScene))]
    private static void ResetEvents()
    {
        Enemies.Clear();
        _retryCollider = null;
        Tools.ResetCursorDetection();
        Plugin.BindEvents();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Player), nameof(Player.Update))]
    private static void Player_Update(Player __instance)
    {
        if (!__instance || __instance.IsMainMenuPlayer || __instance != Player.Instance) return;
        if (GameManager.SceneTransitioning || _scene != ScenePortalManager.ActiveSceneIndex)
        {
            _scene = ScenePortalManager.ActiveSceneIndex;
            _retryCollider = null;
            Tools.ResetCursorDetection();
            if (GameManager.SceneTransitioning) return;
        }

        if (Tools.HandleRollover(__instance)) return;
        if (Plugin.ToolDetectionMode.Value == DetectionMode.Cursor)
        {
            _retryCollider = null;
            Tools.DetectToolAtCursor();
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerInteractions), nameof(PlayerInteractions.OnTriggerStay2D))]
    private static void RetryWhenLoaded(PlayerInteractions __instance, Collider2D collider)
    {
        if (_retryCollider == collider)
        {
            PlayerInteractions_OnTriggerEnter2D(__instance, collider);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerInteractions), nameof(PlayerInteractions.OnTriggerExit2D))]
    private static void CancelRetry(Collider2D collider)
    {
        if (_retryCollider == collider)
        {
            _retryCollider = null;
        }
    }

    // Legacy proximity-based detection — only active in Proximity mode
    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerInteractions), nameof(PlayerInteractions.OnTriggerEnter2D))]
    public static void PlayerInteractions_OnTriggerEnter2D(PlayerInteractions __instance, Collider2D collider)
    {
        if (Plugin.ToolDetectionMode.Value != DetectionMode.Proximity) return;
        if (!Plugin.EnableAutoTool.Value) return;

        if (!Tools.EnableToolSwaps(__instance, collider)) return;

        if (Utils.IsInFarmTile() && !Plugin.EnableAutoToolOnFarmTiles.Value) return;

        Tools.WaitingForData = false;
        Tools.UpdateColliders(collider);

        Tools.RunToolActions(collider);
        _retryCollider = Tools.WaitingForData ? collider : null;
    }
}
