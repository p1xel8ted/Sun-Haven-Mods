// ReSharper disable SuggestBaseTypeForParameter

namespace AutoTools;

[Harmony]
[SuppressMessage("ReSharper", "InconsistentNaming")]
public static class Tools
{
    private const string NoSuitableToolFoundOnActionBar = "No suitable tool found on action bar!";
    private const string NoPickaxeOnActionBar = "No pickaxe on action bar!";
    private const string NoAxeOnActionBar = "No axe on action bar!";
    private const string Prop = "prop";
    private const string Foliage = "foliage";
    private const string NoWateringCanOnActionBar = "No watering can on action bar!";
    private const string NoScytheOnActionBar = "No scythe on action bar!";
    private const string NoHoeOnActionBar = "No hoe on action bar!";
    private const string NoFishingRodOnActionBar = "No fishing rod on action bar!";
    internal const string YourWateringCanIsEmpty = "Your watering can is empty!";
    private static int WateringCanIndex { get; set; } = -1;

    // Legacy proximity-based detection state
    private static Rock Rock { get; set; }
    private static Tree Tree { get; set; }
    private static Crop Crop { get; set; }
    private static Wood Wood { get; set; }
    private static Plant Plant { get; set; }
    private static WaterSlime WaterSlime { get; set; }

    // Cursor-based detection state
    private static float _lastSwitchTime;
    private static Tool? _lastDetectedTool;
    private const float MaxAimDistance = 3f;

    #region Cursor-Based Detection

    internal static void DetectToolAtCursor()
    {
        if (!Plugin.EnableAutoTool.Value) return;
        if (Player.Instance == null || Player.Instance.InCombat) return;
        if (SceneSettingsManager.Instance == null || TileManager.Instance == null) return;
        if (SingletonBehaviour<GameManager>.Instance == null) return;

        if (!ShouldAllowSwitch()) return;

        if (Time.time - _lastSwitchTime < Plugin.SwitchCooldown.Value) return;

        var aimPos = Wish.Utilities.ExtendedMousePositionFloat();
        var playerPos = Player.Instance.ExactGraphicsPosition;

        // Don't switch if aiming too far from player (beyond tool reach)
        if ((aimPos - playerPos).magnitude > MaxAimDistance) return;

        // Don't switch on farm tiles unless enabled
        if (Utils.IsInFarmTile() && !Plugin.EnableAutoToolOnFarmTiles.Value) return;

        WaitingForData = false;
        var detected = DetectToolForPosition(aimPos);

        if (detected == null) return;
        if (detected == _lastDetectedTool) return;

        if (!SwitchToTool(detected.Value)) return;
        _lastDetectedTool = detected;
        _lastSwitchTime = Time.time;
    }

    private static Tool? DetectToolForPosition(Vector2 aimPos)
    {
        var tilePos = new Vector2Int((int) aimPos.x, (int) aimPos.y);
        var gm = SingletonBehaviour<GameManager>.Instance;

        // Check decorations at aim position using subtile grid (small area around cursor)
        var centerSubX = (int) (aimPos.x * 6f);
        var centerSubY = (int) (aimPos.y * 6f);
        const int searchRadius = 4;

        Decoration closestPickaxeable = null;
        Decoration closestAxeable = null;
        Crop closestCrop = null;
        Plant closestPlant = null;
        WaterSlime closestWaterSlime = null;
        var closestPickDist = float.MaxValue;
        var closestAxeDist = float.MaxValue;
        var closestCropDist = float.MaxValue;
        var closestPlantDist = float.MaxValue;
        var closestSlimeDist = float.MaxValue;

        for (var dx = -searchRadius; dx <= searchRadius; dx++)
        {
            for (var dy = -searchRadius; dy <= searchRadius; dy++)
            {
                var subX = centerSubX + dx;
                var subY = centerSubY + dy;
                var worldPos = new Vector2(subX / 6f, subY / 6f);
                var dist = (worldPos - aimPos).sqrMagnitude;

                for (var z = 1; z >= -1; z--)
                {
                    var subTile = new Vector3Int(subX, subY, z);

                    if (gm.TryGetObjectSubTile(subTile, out Rock rock) && rock != null && rock.Pickaxeable)
                    {
                        if (dist < closestPickDist)
                        {
                            closestPickaxeable = rock;
                            closestPickDist = dist;
                        }
                    }

                    if (gm.TryGetObjectSubTile(subTile, out Tree tree) && tree != null)
                    {
                        if (tree.Axeable || (Utils.IsInFarmTile() && !tree.FullyGrown))
                        {
                            if (dist < closestAxeDist)
                            {
                                closestAxeable = tree;
                                closestAxeDist = dist;
                            }
                        }
                    }

                    if (gm.TryGetObjectSubTile(subTile, out Wood wood) && wood != null && wood.Axeable)
                    {
                        if (dist < closestAxeDist)
                        {
                            closestAxeable = wood;
                            closestAxeDist = dist;
                        }
                    }

                    if (gm.TryGetObjectSubTile(subTile, out Crop crop) && crop != null)
                    {
                        if (dist < closestCropDist)
                        {
                            closestCrop = crop;
                            closestCropDist = dist;
                        }
                    }

                    if (gm.TryGetObjectSubTile(subTile, out Plant plant) && plant != null)
                    {
                        if (dist < closestPlantDist)
                        {
                            closestPlant = plant;
                            closestPlantDist = dist;
                        }
                    }

                    if (gm.TryGetObjectSubTile(subTile, out WaterSlime waterSlime) && waterSlime != null)
                    {
                        if (dist < closestSlimeDist)
                        {
                            closestWaterSlime = waterSlime;
                            closestSlimeDist = dist;
                        }
                    }
                }
            }
        }

        // Priority-based tool selection

        // 1. Pickaxe for rocks
        if (closestPickaxeable != null && Plugin.EnableAutoPickaxe.Value)
        {
            Plugin.DebugLog("Cursor: Detected pickaxeable object.");
            return Tool.Pickaxe;
        }

        // 2. Axe for trees/wood
        if (closestAxeable != null && Plugin.EnableAutoAxe.Value)
        {
            Plugin.DebugLog("Cursor: Detected axeable object.");
            return Tool.Axe;
        }

        // 3. Scythe for fully grown crops or plants
        if (closestCrop is {FullyGrown: true} && Plugin.EnableAutoScythe.Value)
        {
            Plugin.DebugLog("Cursor: Detected fully grown crop.");
            return Tool.Scythe;
        }

        if (closestPlant != null && Plugin.EnableAutoScythe.Value)
        {
            Plugin.DebugLog("Cursor: Detected plant.");
            return Tool.Scythe;
        }

        // 4. Watering can for crops that need water, water slimes, or waterable tiles
        if (closestWaterSlime != null && Plugin.EnableAutoWateringCan.Value)
        {
            Plugin.DebugLog("Cursor: Detected water slime.");
            return Tool.WateringCan;
        }

        if (closestCrop is {_seedItem: not null} && (!closestCrop.data.watered || closestCrop.data.onFire) && Plugin.EnableAutoWateringCan.Value)
        {
            Plugin.DebugLog("Cursor: Detected crop needing water.");
            return Tool.WateringCan;
        }

        if (TileManager.Instance.IsWaterable(tilePos) && Plugin.EnableAutoWateringCan.Value)
        {
            Plugin.DebugLog("Cursor: Detected waterable tile.");
            return Tool.WateringCan;
        }

        // 5. Hoe for hoeable ground
        if (TileManager.Instance.IsHoeable(tilePos) && Plugin.EnableAutoHoe.Value)
        {
            Plugin.DebugLog("Cursor: Detected hoeable tile.");
            return Tool.Hoe;
        }

        // 6. Water detection — fishing rod or watering can refill
        if (gm.HasWater(tilePos))
        {
            if (Plugin.EnableAutoWateringCan.Value)
            {
                FindBestTool(Tool.WateringCan);
                if (WateringCanIndex < 0 && WaitingForData) return null;
            }
            if (Plugin.EnableAutoWateringCan.Value && WateringCanIndex >= 0 && !WateringCanHasWater(true))
            {
                Plugin.DebugLog("Cursor: Detected water — watering can needs refill.");
                return Tool.WateringCan;
            }

            if (Plugin.EnableAutoFishingRod.Value)
            {
                Plugin.DebugLog("Cursor: Detected water — fishing rod.");
                return Tool.FishingRod;
            }
        }

        // Nothing detected — clear last detection so we can re-detect when aiming at something new
        _lastDetectedTool = null;
        return null;
    }

    internal static void ResetCursorDetection()
    {
        _emptyCan = null;
        _pendingAction = null;
        _lastDetectedTool = null;
    }

    #endregion

    #region Shared

    private static WateringCanItem _emptyCan;
    private static WateringCan _pendingAction;
    internal static bool WaitingForData;

    internal static void QueueRollover(WateringCanItem can)
    {
        _emptyCan = can;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WateringCan), nameof(WateringCan.Use1))]
    private static void BeforeWatering(WateringCan __instance, out bool __state)
    {
        __state = Player.Instance && Player.Instance._useItem == __instance &&
                  Player.Instance.CurrentItem is WateringCanItem { WaterAmount: > 0 };
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(WateringCan), nameof(WateringCan.Use1))]
    private static void AfterWatering(WateringCan __instance, bool __state)
    {
        // Trying an already empty can also raises the event, without scheduling Action.
        if (__state && _emptyCan is { WaterAmount: 0 })
        {
            _pendingAction = __instance;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(WateringCan), nameof(WateringCan.Action))]
    private static void WateringCan_Action(WateringCan __instance)
    {
        if (_pendingAction == __instance)
        {
            _pendingAction = null;
        }
    }

    internal static bool HandleRollover(Player player)
    {
        if (_emptyCan == null) return false;
        if (!Plugin.EnableAutoTool.Value || !Plugin.EnableAutoWateringCan.Value || !player.PlayerInventory ||
            player.ItemIndex < 0 || player.ItemIndex >= player.PlayerInventory.Items.Count ||
            player.CurrentItem != _emptyCan || _emptyCan.WaterAmount > 0)
        {
            _emptyCan = null;
            _pendingAction = null;
            return false;
        }

        // The empty event fires before the delayed watering action.
        if ((_pendingAction && player._useItem == _pendingAction) || player._useItem is WateringCan { Attacking: true }) return true;
        _emptyCan = null;
        if (!ShouldAllowSwitch() || (Utils.IsInFarmTile() && !Plugin.EnableAutoToolOnFarmTiles.Value)) return false;
        WaitingForData = false;
        var next = FindBestTool(Tool.WateringCan);
        if (WaitingForData && !WateringCanHasWater())
        {
            _emptyCan = player.CurrentItem as WateringCanItem;
            return false;
        }
        if (next.index < 0 || !WateringCanHasWater()) return false;
        player.PlayerInventory.SetActionBarSlot(next.index);
        _lastSwitchTime = Time.time;
        return true;
    }

    private static bool ShouldAllowSwitch()
    {
        var player = Player.Instance;
        if (_pendingAction && player && player._useItem == _pendingAction) return false;
        if (!player || player.IsMainMenuPlayer || !player.IsOwner || !player.PlayerInventory || player.InCombat || player.pause || player.Sleeping ||
            player.Pathing || Cutscene.Active || UIHandler.InventoryOpen || GameManager.SceneTransitioning ||
            !PlayerInput.AllowInput || !PlayerInput.AllowChangeActionBarItem || player._useItem is Weapon { Attacking: true } ||
            !TileManager.Instance || !SceneSettingsManager.Instance || !SingletonBehaviour<GameManager>.Instance ||
            SingletonBehaviour<GameSave>.Instance?.CurrentSave?.characterData == null) return false;
        return !Plugin.EnableEnemyDetection.Value || !Patches.EnemyInArea();
    }

    private static bool SwitchToTool(Tool tool)
    {
        var result = FindBestTool(tool);
        if (!result.toolData || !ShouldAllowSwitch()) return false;
        Player.Instance.PlayerInventory.SetActionBarSlot(result.index);
        return true;
    }

    #endregion

    #region Tool Lookup

    internal static (int index, ToolData toolData) FindBestTool(Tool tool)
    {
        var inventory = Player.Instance.PlayerInventory;
        var candidates = ReadOnlyDictionary(tool);
        var best = -1;
        ToolData selected = null;
        var filled = false;
        for (var index = 0; index < inventory._actionBarIcons.Count && index < inventory.Items.Count; index++)
        {
            var item = inventory.Items[index].item;
            if (item == null || !candidates.ContainsKey(item.ID())) continue;

            // ItemIcon.Initialize already requests ItemData. Wait for its matching callback.
            var icon = inventory._actionBarIcons[index].ItemImage;
            if (!icon || !icon.itemData || icon.itemData.id != item.ID())
            {
                WaitingForData = true;
                continue;
            }
            if (icon.itemData is not ToolData data || !Utils.CanUse(data)) continue;
            if (tool == Tool.Scythe && data.id is >= 21810 and <= 21813 &&
                (!data.useItem || !data.useItem.TryGetComponent<DamageSource>(out var damage) || damage._hitType != HitType.Scythe)) continue;
            if (tool == Tool.WateringCan && (item is not WateringCanItem || data is not WateringCanData)) continue;
            var hasWater = item is WateringCanItem { WaterAmount: > 0 };
            // A filled can outranks an empty one regardless of tier.
            if (selected && (filled != hasWater ? filled : selected.id >= data.id)) continue;
            best = index;
            selected = data;
            filled = hasWater;
        }

        if (tool == Tool.WateringCan)
        {
            WateringCanIndex = best;
        }
        return (best, selected);
    }

    private static ReadOnlyDictionary<int, string> ReadOnlyDictionary(Tool tool)
    {
        var toolDict = tool switch
        {
            Tool.Pickaxe => ToolDictionaries.PickAxes,
            Tool.Axe => ToolDictionaries.Axes,
            Tool.Scythe => ToolDictionaries.Scythes,
            Tool.FishingRod => ToolDictionaries.FishingRods,
            Tool.WateringCan => ToolDictionaries.WateringCans,
            Tool.Hoe => ToolDictionaries.Hoes,
            _ => throw new ArgumentOutOfRangeException(nameof(tool), tool, null)
        };
        return toolDict;
    }

    #endregion

    #region Legacy Proximity Detection

    private static void HandleToolInteraction(int toolIndex, int toolDataID, string errorMessage)
    {
        if (toolIndex != -1)
        {
            if (ShouldAllowSwitch())
            {
                Player.Instance.PlayerInventory.SetActionBarSlot(toolIndex);
            }
        }
        else
        {
            Utils.Notify(errorMessage, toolDataID, true);
        }
    }

    internal static void RunToolActions(Collider2D collider)
    {
        ToolAction(Tool.Pickaxe, Rock is not null && Rock.Pickaxeable, Plugin.EnableAutoPickaxe.Value, NoPickaxeOnActionBar);

        ToolAction(Tool.Axe, (Utils.IsInFarmTile() && Tree is not null && !Tree.FullyGrown) || (Tree is not null && Tree.Axeable) || (Wood is not null && Wood.Axeable), Plugin.EnableAutoAxe.Value, NoAxeOnActionBar);
        ToolAction(Tool.Scythe, Plant is not null || (collider.name.Contains(Foliage) && !collider.name.Contains(Prop)) || (Crop is not null && Crop.FullyGrown), Plugin.EnableAutoScythe.Value, NoScytheOnActionBar);
        ToolAction(Tool.FishingRod, TileHasWater(Plugin.FishingRodWaterDetectionDistance.Value), Plugin.EnableAutoFishingRod.Value, NoFishingRodOnActionBar);
        ToolAction(Tool.Hoe, TileManager.Instance.IsHoeable(new Vector2Int((int) Player.Instance.ExactGraphicsPosition.x, (int) Player.Instance.ExactGraphicsPosition.y)), Plugin.EnableAutoHoe.Value, NoHoeOnActionBar);

        if (!Plugin.EnableAutoWateringCan.Value) return;
        FindBestTool(Tool.WateringCan);
        ToolAction(Tool.WateringCan, !WateringCanHasWater(true) && WateringCanOverWater(), Plugin.EnableAutoWateringCan.Value, NoWateringCanOnActionBar);
        ToolAction(Tool.WateringCan, WaterSlime != null || Crop is not null && Crop._seedItem != null && (!Crop.data.watered || Crop.data.onFire), Plugin.EnableAutoWateringCan.Value, NoWateringCanOnActionBar, () => WateringCanHasWater());
    }

    internal static void UpdateColliders(Collider2D collider)
    {
        T Find<T>() where T : Component
        {
            var value = collider.GetComponent<T>();
            return value || !collider.attachedRigidbody ? value : collider.attachedRigidbody.GetComponent<T>();
        }

        Rock = Find<Rock>();
        Tree = Find<Tree>();
        Crop = Find<Crop>();
        Wood = Find<Wood>();
        Plant = Find<Plant>();
        WaterSlime = Find<WaterSlime>();
    }

    internal static bool EnableToolSwaps(PlayerInteractions __instance, Collider2D collider)
    {
        return __instance && __instance.isActiveAndEnabled && collider && ShouldAllowSwitch() && __instance == Player.Instance.Interactions;
    }

    private static bool TileHasWater(int magnitude = 10)
    {
        var vector = Wish.Utilities.ExtendedMousePositionFloat();
        return (vector - Player.Instance.ExactGraphicsPosition).magnitude < magnitude && SingletonBehaviour<GameManager>.Instance.HasWater(new Vector2Int((int) vector.x, (int) vector.y));
    }

    private static bool WateringCanOverWater()
    {
        if (WateringCan.OverWaterSource || TileHasWater())
        {
            return true;
        }
        return false;
    }

    private static bool WateringCanHasWater(bool refill = false)
    {
        if (WateringCanIndex == -1)
        {
            Plugin.DebugLog("No watering can on action bar!");
            return false;
        }

        var inventory = Player.Instance.PlayerInventory;
        if (WateringCanIndex >= inventory._actionBarIcons.Count || WateringCanIndex >= inventory.Items.Count) return false;
        if (inventory.Items[WateringCanIndex].item is not WateringCanItem wc) return false;
        var icon = inventory._actionBarIcons[WateringCanIndex].ItemImage;
        if (!icon || icon.itemData is not WateringCanData wcData || wcData.id != wc.id || wcData.waterCapacity <= 0) return false;

        var currentPercent = (float) wc.WaterAmount / wcData.waterCapacity * 100;
        if (refill && currentPercent <= Plugin.WateringCanFillThreshold.Value)
        {
            return false;
        }

        return wc.WaterAmount > 0;
    }

    private static void ToolAction(Tool tool, bool condition, bool pluginValue, string errorMessage, Func<bool> additionalCondition = null, string failedConditionMessage = null)
    {
        if (!condition || !pluginValue) return;

        if (additionalCondition != null && !additionalCondition())
        {
            if (!string.IsNullOrEmpty(failedConditionMessage))
            {
                Utils.Notify(failedConditionMessage, 0, true);
            }

            return;
        }

        var toolData = FindBestTool(tool);
        if (toolData.toolData != null)
        {
            if (Utils.CanUse(toolData.toolData))
            {
                HandleToolInteraction(toolData.index, toolData.toolData.id, errorMessage);
            }
            else
            {
                Utils.Notify(ToolLevelTooLow(toolData.toolData), toolData.toolData.id, true);
            }
        }
        else
        {
            if (!WaitingForData)
            {
                Utils.Notify(NoSuitableToolFoundOnActionBar, 0, true);
            }
        }
    }

    private static string ToolLevelTooLow(ToolData toolData)
    {
        Plugin.DebugLog($"Your {toolData.profession} level is too low to use {toolData.name}!");
        return $"Your {toolData.profession} level is too low to use {toolData.name}!";
    }

    #endregion

    internal enum Tool
    {
        Pickaxe,
        Axe,
        Scythe,
        FishingRod,
        WateringCan,
        Hoe,
    }
}
