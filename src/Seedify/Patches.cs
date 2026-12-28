namespace Seedify;

[Harmony]
public static class Patches
{
    private static readonly List<Season> AllSeasons = [Season.Fall, Season.Winter, Season.Spring, Season.Summer];

    private static readonly MethodInfo CropDieMethod = AccessTools.Method(typeof(DecorationUpdater), nameof(DecorationUpdater.CropDie));
    private static readonly FieldInfo CropInfosField = AccessTools.Field(typeof(ItemInfoDatabase), nameof(ItemInfoDatabase.cropInfos));
    private static readonly MethodInfo ScarecrowGetter = AccessTools.Property(typeof(CropSaveData), nameof(CropSaveData.scareCrowEffects)).GetGetMethod();

    private static readonly MethodInfo CropLookup = AccessTools.PropertyGetter(typeof(Dictionary<int, CropInfo>), "Item");
    private static readonly MethodInfo ModifiedLookup = AccessTools.Method(typeof(Patches), nameof(GetOvernightCrop));
    private static readonly MethodInfo ReplaceCropDieMethodScarecrow = AccessTools.Method(typeof(Patches), nameof(CropDieReplacerScarecrow));

    internal static Dictionary<int, CropInfo> ModifiedCropInfos = new();
    private static Coroutine UpdateAllSeedsRoutine { get; set; }
    private static Coroutine UpdateAllCropsRoutine { get; set; }
    private static Coroutine UpdateModifiedCropInfosRoutine { get; set; }


    private enum LogType
    {
        Info,
        Warning,
        Error
    }

    private static void WriteLog(string message, LogType type)
    {
        if (!Plugin.DebugLogging.Value) return;

        switch (type)
        {
            case LogType.Info:
                Plugin.Log.LogInfo(message);
                break;
            case LogType.Warning:
                Plugin.Log.LogWarning(message);
                break;
            case LogType.Error:
                Plugin.Log.LogError(message);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }

    private static void CropDieReplacerScarecrow()
    {
        if (!Plugin.PlantSeedsInAnyFarmType.Value)
        {
            DecorationUpdater.CropDie();
        }
    }

    private static Dictionary<int, CropInfo> _source;

    private static CropInfo GetOvernightCrop(Dictionary<int, CropInfo> original, int id)
    {
        if (original == _source && ModifiedCropInfos.TryGetValue(id, out var modified)) return modified;

        // Scene loading can add a crop before the next full scan.
        return ApplySettings(original[id]);
    }

    private static CropInfo ApplySettings(CropInfo original)
    {
        var crop = original.Clone();
        if (Plugin.PlantSeedsInAnyFarmType.Value)
        {
            crop.farmType = FarmType.Any;
        }
        if (Plugin.PlantSeedsInAnySeason.Value)
        {
            crop.seasons = AllSeasons;
        }
        if (Plugin.EverythingIsRegrowable.Value)
        {
            crop.regrowable = true;
        }
        return crop;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(DecorationUpdater), nameof(DecorationUpdater.Crop_UpdateMetaOvernight))]
    public static IEnumerable<CodeInstruction> DecorationUpdater_Crop_UpdateMetaOvernight_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var originalCode = instructions.Select(ci => new CodeInstruction(ci)).ToList();
        var codes = originalCode.Select(ci => new CodeInstruction(ci)).ToList();

        try
        {
            for (var index = 0; index < codes.Count; index++)
            {
                var code = codes[index];

                // Consume the original dictionary and key, just like the indexer.
                if (code.Calls(CropLookup) && index >= 4 && codes[index - 4].LoadsField(CropInfosField))
                {
                    code.opcode = System.Reflection.Emit.OpCodes.Call;
                    code.operand = ModifiedLookup;
                }

                if (code.Calls(CropDieMethod) && codes[index - 4].Calls(ScarecrowGetter))
                {
                    code.operand = ReplaceCropDieMethodScarecrow;
                    WriteLog($"Replaced Scarecrow CropDie method with {nameof(ReplaceCropDieMethodScarecrow)}", LogType.Info);
                }
            }

            return codes.AsEnumerable();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Error in {nameof(DecorationUpdater_Crop_UpdateMetaOvernight_Transpiler)}: {e}");
            return originalCode.AsEnumerable();
        }
    }

    // [HarmonyPostfix]
    // [HarmonyPatch(typeof(LocalizeText), nameof(LocalizeText.TranslateText))]
    // public static void LocalizeText_TranslateText(string key, string __result)
    // {
    //     Plugin.Log.LogWarning($"LocalizeText.TranslateText: {key} - {__result}");
    //     // if (name.Contains("Seed", StringComparison.OrdinalIgnoreCase) || name.Contains("Seeds", StringComparison.OrdinalIgnoreCase))
    //     // {
    //     //     description = "THIS IS A TEST!";
    //     //     Plugin.Log.LogWarning($"Tooltip_SetText: {name} - {description}");
    //     // }
    // }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Crop), nameof(Crop.RegrowIfInCorrectSeason))]
    public static void Crop_RegrowIfInCorrectSeason(Crop __instance, ref bool __result)
    {
        ProcessCrop(__instance);
        if (Plugin.PlantSeedsInAnySeason.Value)
        {
            __result = true;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Seeds), nameof(Seeds.Awake))]
    public static void Seeds_Awake(Seeds __instance)
    {
        if (__instance is RandomSeeds random && random.randomSeeds != null)
        {
            foreach (var seed in random.randomSeeds)
            {
                ProcessSeed(seed);
            }
        }
        ProcessSeed(__instance._seedItem);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(UIHandler), nameof(UIHandler.ResetEventsAfterLoadScene))]
    public static void UIHandler_ResetEventsAfterLoadScene()
    {
        ScenePortalManager.onLoadedWorld -= RunUpdaters;
        ScenePortalManager.onFinishLoadingDecorations -= RunUpdaters;
        ScenePortalManager.onLoadedWorld += RunUpdaters;
        ScenePortalManager.onFinishLoadingDecorations += RunUpdaters;
    }

    internal static void SetupModifiedData(Scene arg0, LoadSceneMode loadSceneMode)
    {
        if (UpdateModifiedCropInfosRoutine != null)
        {
            Plugin.PluginInstance.StopCoroutine(UpdateModifiedCropInfosRoutine);
            UpdateModifiedCropInfosRoutine = null;
        }

        UpdateModifiedCropInfosRoutine = Plugin.PluginInstance.StartCoroutine(UpdateModifiedCropInfos());
    }


    private static bool CropDatabaseReady =>
        SingletonBehaviour<ItemInfoDatabase>._instance &&
        SingletonBehaviour<ItemInfoDatabase>._instance.cropInfos is { Count: > 0 };

    private static IEnumerator UpdateModifiedCropInfos()
    {
        // Wait for the game's crop database before doing anything. A scene reload
        // can start the updaters before cropInfos exists, which used to leave our
        // copy empty and make the overnight patch throw for every crop.
        while (!CropDatabaseReady)
        {
            WriteLog("UpdateModifiedCropInfos: Waiting for ItemInfoDatabase to be ready...", LogType.Info);
            yield return null;
        }

        // Rebuild our editable copy from the live database each time. A copy taken
        // while crops were still loading would be missing entries forever and make
        // the overnight patch throw for those crops. Everything after this point
        // runs without yielding, so it can't be interrupted half-cloned.
        var source = SingletonBehaviour<ItemInfoDatabase>._instance.cropInfos;
        ModifiedCropInfos = source.ToDictionary(entry => entry.Key, entry => ApplySettings(entry.Value));
        _source = source;
        WriteLog($"Updated {ModifiedCropInfos.Count} crop infos", LogType.Info);
        yield break;
    }

    internal static void RunUpdaters()
    {
        if (UpdateAllSeedsRoutine != null)
        {
            Plugin.PluginInstance.StopCoroutine(UpdateAllSeedsRoutine);
            UpdateAllSeedsRoutine = null;
        }

        if (UpdateAllCropsRoutine != null)
        {
            Plugin.PluginInstance.StopCoroutine(UpdateAllCropsRoutine);
            UpdateAllCropsRoutine = null;
        }

        if (UpdateModifiedCropInfosRoutine != null)
        {
            Plugin.PluginInstance.StopCoroutine(UpdateModifiedCropInfosRoutine);
            UpdateModifiedCropInfosRoutine = null;
        }

        UpdateModifiedCropInfosRoutine = Plugin.PluginInstance.StartCoroutine(UpdateModifiedCropInfos());
        UpdateAllSeedsRoutine = Plugin.PluginInstance.StartCoroutine(UpdateAllSeeds());
        UpdateAllCropsRoutine = Plugin.PluginInstance.StartCoroutine(UpdateAllCrops());
    }


    private static CropInfo GetOriginalSeedData(int id)
    {
        if (!CropDatabaseReady) return null;
        return SingletonBehaviour<ItemInfoDatabase>._instance.cropInfos.TryGetValue(id, out var crop) ? crop : null;
    }

    private static IEnumerator UpdateAllSeeds()
    {
        while (!CropDatabaseReady)
        {
            yield return null;
        }

        var resources = Resources.FindObjectsOfTypeAll<SeedData>().ToList();
        foreach (var seed in resources)
        {
            ProcessSeed(seed);
        }

        yield break;
    }

    private static IEnumerator UpdateAllCrops()
    {
        while (!CropDatabaseReady)
        {
            yield return null;
        }

        var crops = Resources.FindObjectsOfTypeAll<Crop>().ToList();
        foreach (var crop in crops)
        {
            ProcessCrop(crop);
        }

        yield break;
    }

    private static void ProcessCrop(Crop crop)
    {
        ProcessSeed(crop._seedItem);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Crop), nameof(Crop.ReceiveDamage))]
    public static void Crop_ReceiveDamage(Crop __instance)
    {
        ProcessSeed(__instance._seedItem);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Crop), nameof(Crop.CanBePlacedBecauseScarecrowNearby))]
    public static void Crop_CanBePlacedBecauseScarecrowNearby(Crop __instance)
    {
        ProcessSeed(__instance._seedItem);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Shop), nameof(Shop.ResetShop))]
    private static void Shop_ResetShop(Shop __instance, ref IEnumerator __result)
    {
        if (!Plugin.AddOutOfSeasonSeedsToFarmingShop.Value || __instance.seasonalMerchantTables is not { Count: > 0 }) return;
        __result = AddSeasonalStock(__instance, __result);
    }

    private static IEnumerator AddSeasonalStock(Shop shop, IEnumerator original)
    {
        yield return original;
        if (!shop || !shop._shopPanel) yield break;

        // Vanilla has already rendered the base table, current season and rolled stock.
        var seen = new HashSet<int>(shop.merchantTable.startingItems2.Select(item => item.id));
        var season = SingletonBehaviour<DayCycle>.Instance.Season;
        if (shop.seasonalMerchantTables.TryGetValue(season, out var current) && current)
        {
            seen.UnionWith(current.startingItems2.Select(item => item.id));
        }
        foreach (var group in SingletonBehaviour<SaleManager>.Instance.merchantItems[shop.merchantTable])
        {
            if (group == null || group.Count == 0) break;
            seen.UnionWith(group.Select(item => item.id));
        }

        var additions = shop.seasonalMerchantTables.Where(pair => pair.Key != season && pair.Value)
            .SelectMany(pair => pair.Value.startingItems2)
            .Where(item => item.id != 0 && seen.Add(item.id)).ToList();
        if (additions.Count == 0) yield break;

        var extra = ScriptableObject.CreateInstance<MerchantTable>();
        try
        {
            extra.startingItems2 = additions;
            yield return shop.SetStartingItems(extra);
        }
        finally
        {
            UnityEngine.Object.Destroy(extra);
        }

        if (!shop || !shop._shopPanel) yield break;
        var panel = shop._shopPanel.GetComponent<RectTransform>();
        var count = panel.childCount;
        panel.sizeDelta = new Vector2(panel.sizeDelta.x, (count + 1) / 2 * 62 + 10 + count / 2 * 11);
    }

    private static void ProcessSeed(SeedData data)
    {
        if (!data) return;

        var ogData = GetOriginalSeedData(data.id);
        if (ogData == null) return;

        data.farmType = Plugin.PlantSeedsInAnyFarmType.Value ? FarmType.Any : ogData.farmType;
        data.seasons = Plugin.PlantSeedsInAnySeason.Value ? AllSeasons : ogData.seasons;
        data.regrowable = Plugin.EverythingIsRegrowable.Value || ogData.regrowable;

        // Crops that never regrow in the base game have a regrow time of 0, which
        // makes a forced regrow finish instantly (endless harvest). Give them a day.
        if (data.daysToRegrow < 1)
        {
            data.daysToRegrow = 1;
        }

        WriteLog($"ProcessSeed (Seed): {data.name} with farmType={data.farmType} ({ogData.farmType}), seasons={string.Join(", ", data.seasons)} ({string.Join(", ", ogData.seasons)}), regrowable={data.regrowable} ({ogData.regrowable}))", LogType.Info);
    }
}