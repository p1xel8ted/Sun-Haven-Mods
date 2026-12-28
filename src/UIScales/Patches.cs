namespace UIScales;

[Harmony]
public static class Patches
{
    private static readonly string[] SkipCanvasScalers = ["sinai", "UI_Loading", "UI_SplashScreen"];
    private static readonly HashSet<CanvasScaler> AllCanvasScalers = [];
    private static readonly HashSet<PlayerSettings> SettingsPanels = [];

    internal static void RefreshScalers()
    {
        AllCanvasScalers.RemoveWhere(scaler => !scaler);
        AllCanvasScalers.UnionWith(Resources.FindObjectsOfTypeAll<CanvasScaler>());
        SettingsPanels.RemoveWhere(panel => !panel);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CanvasScaler), nameof(CanvasScaler.OnEnable))]
    public static void CanvasScaler_OnEnable(CanvasScaler __instance)
    {
        if (SkipScaler(__instance)) return;

        AllCanvasScalers.Add(__instance);
        
        UpdateScaler(__instance);

        var blackOut = __instance.transform.Find("BlackOut");
        if (blackOut)
        {
            blackOut.localScale = new Vector3(500f, 500f, 1);
        }
    }

    private static bool SkipScaler(CanvasScaler scaler)
    {
        if (scaler.name.Contains("sinai", StringComparison.OrdinalIgnoreCase)) return true;
        if (SkipCanvasScalers.Contains(scaler.name)) return true;
        if (scaler.gameObject.GetGameObjectPath().Equals("WorldInteraction(Clone)/Canvas")) return true;

        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AdaptiveUIScale), nameof(AdaptiveUIScale.Awake))]
    [HarmonyPatch(typeof(UIScaler), nameof(UIScaler.Awake))]
    [HarmonyPatch(typeof(CanvasScalerAdjustment), nameof(CanvasScalerAdjustment.Start))]
    public static void AdaptiveUIScale_Awake(MonoBehaviour __instance)
    {
        __instance.enabled = false;
    }

    private static void UpdateCanvasScalerRefScale(CanvasScaler scaler)
    {
        var targetResolution = new Vector2(Screen.currentResolution.width, Screen.currentResolution.height);
        if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return;

        // Get reference resolution and scale factor
        var referenceResolution = scaler.referenceResolution;

        // Calculate new scale factor
        var scaleFactor = Mathf.Min(targetResolution.x / referenceResolution.x, targetResolution.y / referenceResolution.y);

        // Set to ConstantPixelSize and apply the new scale factor
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = scaleFactor;
    }

    private static void UpdateScaler(CanvasScaler scaler)
    {
        if (SkipScaler(scaler)) return;

        UpdateCanvasScalerRefScale(scaler);

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = Plugin.EverythingElseScale.Value;

        scaler.scaleFactor = scaler.name switch
        {
            "UI" when scaler.gameObject.GetGameObjectPath().Equals("Player(Clone)/UI") => Plugin.GenericDialogScale.Value,
            "UI" when scaler.gameObject.GetGameObjectPath().Equals("SharedManager/UI") => Plugin.TooltipScale.Value,
            "UI" when scaler.gameObject.GetGameObjectPath().Equals("Manager/UI") => Plugin.MainHudScale.Value,
            "Canvas" when SceneManager.GetActiveScene().name.Equals("MainMenu") => Plugin.OptionsMenuScale.Value,
            "UI_VirtualKeyboard" => Plugin.VirtualKeyboardScale.Value,
            "UI_Toolbar" => Plugin.ToolbarScale.Value,
            "UI_Inventory" => Plugin.BackpackSettingsScale.Value,
            "UI_Quests" => Plugin.QuestsScale.Value,
            "UI_ItemIcons" => Plugin.ItemIconsScale.Value,
            "Quantum Console" => Plugin.ChatConsoleScale.Value,
            "ShopCanvas" => Plugin.ShopCanvasScale.Value,
            "QuestIconCanvas" => Plugin.QuestIconScale.Value,
            "ChestCanvas" => Plugin.ChestCanvasScale.Value,
            "SnaccoonCanvas" => Plugin.SnaccoonCanvasScale.Value,
            "DoubloonShopCanvas" => Plugin.DoubloonShopCanvasScale.Value,
            "CommunityTokenShopCanvas" => Plugin.CommunityTokenShopCanvasScale.Value,
            _ => Plugin.EverythingElseScale.Value
        };
    }

    internal static void UpdateAllScalers()
    {
        AllCanvasScalers.RemoveWhere(a => !a);
        
        foreach (var scaler in AllCanvasScalers)
        {
            UpdateScaler(scaler);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Player), nameof(Player.ResetPlayerCamera), [])]
    [HarmonyPatch(typeof(Player), nameof(Player.InitializeAsOwner))]
    public static void RestoreZoom(Player __instance)
    {
        if (Plugin.ZoomAdjustments.Value && __instance == Player.Instance)
        {
            ApplyZoom();
        }
    }

    internal static void ApplyZoom()
    {
        var player = Player.Instance;
        if (!player || !player.IsOwner || !player._playerCamera || Cutscene.Active) return;
        player.SetZoom(Plugin.ZoomAdjustments.Value ? Plugin.ZoomLevel.Value : Settings.Zoom, true);
    }

    internal static void RefreshZoom()
    {
        SettingsPanels.RemoveWhere(panel => !panel);
        foreach (var panel in SettingsPanels)
        {
            UpdateSlider(panel);
        }
        ApplyZoom();
    }

    internal static float RoundZoom(float value) => (float)Math.Round(value * 4f) / 4f;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerSettings), nameof(PlayerSettings.SetZoomLevel))]
    public static bool SetZoomLevel(float value)
    {
        if (!Plugin.ZoomAdjustments.Value) return true;

        var zoom = RoundZoom(value);
        if (Plugin.ZoomLevel.Value == zoom)
        {
            RefreshZoom();
        }
        else
        {
            Plugin.ZoomLevel.Value = zoom;
        }
        return false;
    }

    private static void UpdateSlider(PlayerSettings panel)
    {
        var slider = panel.zoomSlider;
        if (!slider || !panel.zoomTMP) return;

        // Changing a bound can fire SetZoomLevel before the player exists.
        var enabled = Plugin.ZoomAdjustments.Value;
        var value = enabled ? Plugin.ZoomLevel.Value : Settings.Zoom;
        var listeners = slider.onValueChanged;
        slider.onValueChanged = new Slider.SliderEvent();
        try
        {
            slider.minValue = enabled ? 0.5f : 0f;
            slider.maxValue = enabled ? 10f : 1f;
            slider.SetValueWithoutNotify(enabled ? value : Mathf.InverseLerp(4f, 2f, value));
            panel.zoomTMP.text = $"{value.ToString(CultureInfo.InvariantCulture)}x";
        }
        finally
        {
            slider.onValueChanged = listeners;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerSettings), nameof(PlayerSettings.SetupUI))]
    public static void PlayerSettings_SetupUI(PlayerSettings __instance)
    {
        SettingsPanels.Add(__instance);
        if (Plugin.ZoomAdjustments.Value)
        {
            UpdateSlider(__instance);
        }
        if (__instance.uiScaleSlider)
        {
            __instance.uiScaleSlider.transform.parent.transform.parent.gameObject.SetActive(false);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(DialogueController), nameof(DialogueController.LoadBust))]
    public static void DialogueController_LoadBust(ref DialogueController __instance, bool isMarriageBust, bool isSwimsuitBust, bool isHalloweenBust, bool isWitherballBust)
    {
        Plugin.Bust = __instance._bust.gameObject.transform;
        if (!Plugin.ScalePortraitAdjustments.Value) return;
        __instance._bust.gameObject.transform.localScale = Vector3.one;
        Plugin.OriginalPortraitPosition.Value = Plugin.Bust.localPosition.x;
        Plugin.ScaleTransformWithBottomLeftPivot(Plugin.Bust, new Vector3(Plugin.PortraitScale.Value, Plugin.PortraitScale.Value, 1));
        Plugin.MovePortrait();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(DialogueController), nameof(DialogueController.LateUpdate))]
    public static void DialogueController_LateUpdate(ref DialogueController __instance)
    {
        Plugin.Bust = __instance._bust.gameObject.transform;
        if (!Plugin.ScalePortraitAdjustments.Value) return;
        if (__instance._usingBust)
        {
            __instance._bust.gameObject.transform.localPosition = __instance._bust.gameObject.transform.localPosition with { x = Plugin.OriginalPortraitPosition.Value + Plugin.PortraitHorizontalPosition.Value };
        }
    }
}