using PSS;

namespace NoTimeForFishing;

[HarmonyPatch]
public static class Patches
{

    private static int MaxFishCount { get; set; }

    //fix
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Map), nameof(Map.UpdatePlayerImagePosition))]
    private static bool Map_UpdatePlayerImagePosition(ref Map __instance)
    {
        return __instance is not null && Player.Instance is not null;
    }

    private static int GetBubbleSpellCap()
    {
        var fishingSkill = GameSave.Fishing.GetNodeAmount(Const.Fishing7A);
        var amount = fishingSkill switch
        {
            1 => Plugin.IncreaseBubbleSpellCap.Value ? 8 : 6,
            2 => Plugin.IncreaseBubbleSpellCap.Value ? 10 : 8,
            3 => Plugin.IncreaseBubbleSpellCap.Value ? 12 : 10,
            _ => Plugin.IncreaseBubbleSpellCap.Value ? 6 : 4
        };
        return amount;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FishingBubble), nameof(FishingBubble.Awake))]
    public static void FishingBubble_Awake(ref FishingBubble __instance)
    {
        if (!Plugin.ModifyBubbleSpell.Value) return;
        var fishingSkill = GameSave.Fishing.GetNodeAmount(Const.Fishing7A);
        MaxFishCount = GetBubbleSpellCap();
        if (Plugin.Debug.Value)
        {
            Plugin.LOG.LogInfo(
                $"BubbleSkillLevel: {fishingSkill}/3, Max fish count: {MaxFishCount}.");
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tooltip), nameof(Tooltip.SetText))]
    public static void Tooltip_SetText(ref string name, ref string description, int lineHeight = 100)
    {
        if (!Plugin.ModifyBubbleSpell.Value) return;
        if (name?.Contains(Const.BubbleNet) == true)
        {
            var low = Plugin.IncreaseBubbleSpellCap.Value ? 8 : 6;
            var medium = Plugin.IncreaseBubbleSpellCap.Value ? 10 : 8;
            var high = Plugin.IncreaseBubbleSpellCap.Value ? 12 : 10;
            description +=
                $" \nThe bubble can hold a maximum of <color=#F8F377>{low}</color>/<color=#cdfb41>{medium}</color>/<color=#3FFB45>{high}</color> fish.";
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(FishingBubble), nameof(FishingBubble.OnTriggerEnter2D))]
    private static bool OnTriggerEnter2D(ref FishingBubble __instance, ref Collider2D col)
    {
        if (!Plugin.ModifyBubbleSpell.Value) return true;
        return __instance.items.Count < MaxFishCount;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Bobber), nameof(Bobber.OnEnable))]
    private static void Bobber_Patches(ref Bobber __instance)
    {
        const float originalRadius = 0.7f;
        float radius;
        var message = $"\nOriginal base radius: {originalRadius}\n";
        var newBaseRadius = originalRadius;
        if (Plugin.DoubleBaseBobberAttractionRadius.Value)
        {
            newBaseRadius *= 2;
        }

        message += $"New base radius: {Plugin.DoubleBaseBobberAttractionRadius.Value}\n";

        if (GameSave.Fishing.GetNode(Const.Fishing1B))
        {
            radius = newBaseRadius * (1f + 0.1f * GameSave.Fishing.GetNodeAmount(Const.Fishing1B));
            message += $"Final radius due to talent increase: {radius}\n";
        }
        else
        {
            radius = newBaseRadius;
            message += $"Final radius: {radius}\n";
        }

        __instance.bobberRadius = radius;
        __instance.collider.radius = radius;
        if (Plugin.Debug.Value)
        {
            Plugin.LOG.LogInfo($"{message}");
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.Use1))]
    private static void FishingRod_Use1(ref FishingRod __instance)
    {
        if (Plugin.ModifyFishingRodCastSpeed.Value)
        {
            __instance.powerIncreaseSpeed = Plugin.FishingRodCastSpeed.Value;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Bobber), nameof(Bobber.StartMiniGame), typeof(FishingMiniGame))]
    private static void Bobber_StartMiniGame(ref FishingMiniGame miniGame)
    {
        if (!Plugin.ModifyMiniGameWinAreaMultiplier.Value && !Plugin.ModifyMiniGameSpeed.Value) return;
        var multiplier = Plugin.ModifyMiniGameWinAreaMultiplier.Value ? Plugin.MiniGameWinAreaMultiplier.Value : 1f;
        var maxSpeed = Plugin.ModifyMiniGameSpeed.Value ? Plugin.MiniGameMaxSpeed.Value : float.MaxValue;
        miniGame = AdjustMiniGame(miniGame, multiplier, maxSpeed);
    }

    internal static FishingMiniGame AdjustMiniGame(FishingMiniGame source, float multiplier, float maxSpeed)
    {
        // FishData reuses these objects for subsequent catches.
        return new FishingMiniGame
        {
            winAreaLocation = source.winAreaLocation,
            winAreaSize = Math.Min(1f, source.winAreaSize * multiplier),
            barMovementSpeed = Math.Min(maxSpeed, source.barMovementSpeed),
            sweetSpots = source.sweetSpots?.Select(spot => new SweetSpot
            {
                sweetSpotOffset = spot.sweetSpotOffset,
                sweetSpotSize = Math.Min(1f, spot.sweetSpotSize * multiplier)
            }).ToList() ?? []
        };
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FishSpawnManager), nameof(FishSpawnManager.Start))]
    private static void FishSpawnManager_Start()
    {
        if (Plugin.Debug.Value)
        {
            Plugin.LOG.LogInfo("FishSpawnManager Start: Adjusting fish spawn multiplier and spawn limit...");
        }

        if (Plugin.ModifyFishSpawnMultiplier.Value)
        {
            FishSpawnManager.fishSpawnGlobalMultiplier = Plugin.FishSpawnMultiplier.Value;
        }

        if (Plugin.ModifyFishSpawnLimit.Value)
        {
            FishSpawnManager.Instance.spawnLimit = Plugin.FishSpawnLimit.Value;
        }

        if (!Plugin.Debug.Value) return;
        foreach (var itemData in FishingRod.fishingMuseumItems)
        {
            Database.GetData(itemData, (ItemData item) =>
            {
                if (!item || GameSave.CurrentCharacter?.Encylopdeia == null) return;
                var caught = GameSave.CurrentCharacter.Encylopdeia.ContainsKey((short)item.id);
                Plugin.LOG.LogInfo($"Fishing Museum Items: {item.name} - Caught?: {caught}");
            }, () => Plugin.LOG.LogError($"Failed to get item data for {itemData}"));
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.HasFish), typeof(Fish))]
    public static void FishingRod_HasFish(ref Fish fish, ref FishingRod __instance)
    {
        if (!Plugin.SkipFishingMiniGame.Value) return;
        if (Plugin.AutoReel.Value || Plugin.InstantAutoReel.Value)
        {
            if (Plugin.Debug.Value)
            {
                Plugin.LOG.LogInfo($"Attempting to auto-loot {fish.name}...");
            }

            __instance.UseDown1();
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.Action))]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.CheckForWater))]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.GetBobberHeight))]
    public static void FishingRod_CastDistance(ref FishingRod __instance)
    {
        if (!Plugin.EnhanceBaseCastLength.Value) return;
        __instance.throwDistance = 6;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Fish), nameof(Fish.TargetBobber))]
    public static void FishingRod_TargetBobber(ref Bobber bobber)
    {
        if (!Plugin.InstantAttraction.Value) return;
        bobber.FishingRod.fishAttractionRate = 10000;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(DialogueController), nameof(DialogueController.PushDialogue))]
    public static bool PushDialogue(UnityAction onComplete)
    {
        if (!Plugin.DisableCaughtFishWindow.Value || !Player.Instance || onComplete == null) return true;

        // Both pickup callbacks are generated inside CatchFishWithDialogue.
        if (!IsCatchCallback(onComplete.Method)) return true;

        onComplete();
        return false;
    }

    internal static bool IsCatchCallback(MethodInfo callback)
    {
        return callback.DeclaringType?.DeclaringType == typeof(FishingRod) &&
               callback.Name.StartsWith($"<{nameof(FishingRod.CatchFishWithDialogue)}>", StringComparison.Ordinal);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RandomFishArray), nameof(RandomFishArray.AdjustedOddsBasedOnRarityAndLevel))]
    private static void RandomFishArray_AdjustedOddsBasedOnRarityAndLevel_Prefix(ref ItemRarity rarity, ref float level)
    {
        if (Plugin.MaximizeFishOdds.Value && rarity is not ItemRarity.Common)
        {
            if (Plugin.Debug.Value)
            {
                Plugin.LOG.LogInfo($"Maximizing {rarity} fish odds...");
            }
            level = 120;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(RandomFishArray), nameof(RandomFishArray.AdjustedOddsBasedOnRarityAndLevel))]
    private static void RandomFishArray_AdjustedOddsBasedOnRarityAndLevel_Postfix(ref ItemRarity rarity, ref float __result)
    {
        if (Plugin.ModifyFishOdds.Value && rarity is not ItemRarity.Common)
        {
            var original = __result;
            __result *= Plugin.FishOddsMultiplier.Value;
            if (Plugin.Debug.Value)
            {
                Plugin.LOG.LogInfo($"{rarity} fish odds changed from {original} to {__result}.");
            }
        }
    }


    [HarmonyPrefix]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.UseDown1))]
    public static bool FishingRod_UseDown1(FishingRod __instance)
    {
        if (!Plugin.SkipFishingMiniGame.Value || !__instance.player.IsOwner || !__instance._canUseFishingRod ||
            __instance.Reeling || !__instance._fishing || !__instance.ReadyForFish || !__instance.CurrentFish ||
            __instance._bobber.MiniGameInProgress) return true;

        if (!__instance.Attack(__instance.GetOffset(), ignoreCanAttack: true)) return false;
        __instance.CurrentFish.StartMinigame();
        __instance.wonMiniGame = true;
        __instance.hitSweetSpot = 0f;
        __instance.ReelInFish();
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.ActionDelay), MethodType.Getter)]
    public static void FishingRod_ActionDelay(FishingRod __instance, ref float __result)
    {
        if (Plugin.SkipFishingMiniGame.Value && Plugin.InstantAutoReel.Value &&
            __instance.Reeling && __instance.wonMiniGame && __instance.player.IsOwner)
        {
            __result = 0f;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Bobber), nameof(Bobber.Bite))]
    [HarmonyPatch(typeof(Bobber), nameof(Bobber.SmallBite))]
    public static bool Bobber_Bite()
    {
        return Plugin.NibblingBehaviour.Value;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Fish), nameof(Fish.BiteRoutine))]
    private static void Fish_BiteRoutine(ref IEnumerator __result)
    {
        if (Plugin.NibblingBehaviour.Value) return;
        __result = CustomBiteRoutine(__result);
    }

    private static IEnumerator CustomBiteRoutine(IEnumerator original)
    {
        while (original.MoveNext())
        {
            var current = original.Current;
            if (current is not WaitForSeconds)
            {
                yield return current;
            }
        }
    }


}