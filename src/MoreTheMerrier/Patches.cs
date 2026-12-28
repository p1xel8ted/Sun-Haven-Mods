namespace MoreTheMerrier;

[Harmony]
public static class Patches
{
    private const string MultiplayerCount = "MultiplayerCount";

    private static int GetCount()
    {
        return Mathf.Clamp(PlayerPrefs.GetInt(MultiplayerCount, 8), 1, 100);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MainMenuController), nameof(MainMenuController.EnableMenu))]
    private static void MainMenuController_LoadLobbyMenu(MainMenuController __instance, GameObject menu)
    {
        if (menu == __instance.lobbySettingsMenu && __instance.steamMenu)
        {
            __instance.steamMenu.SetMaxNumPlayers(GetCount());
        }
    }

    // Let players erase the current value before typing. End edit restores an empty field.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(SteamLobby), nameof(SteamLobby.SetMaxNumPlayers), typeof(string))]
    private static bool AllowEmptyWhileEditing(SteamLobby __instance, string players)
    {
        var input = __instance.numPlayersInputField;
        return !input || !input.isFocused || !string.IsNullOrEmpty(players);
    }

    // Keep the game's normalized slider and both input field callbacks.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(SteamLobby), nameof(SteamLobby.SetMaxNumPlayers), typeof(int))]
    private static void SaveCount(SteamLobby __instance)
    {
        PlayerPrefs.SetInt(MultiplayerCount, Mathf.Clamp(__instance.maximumNumberOfPlayers, 1, 100));
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(LocalizeText), nameof(LocalizeText.TranslateText))]
    public static void LocalizeText_TranslateText(string key, ref string __result)
    {
        if (key == "InviteFriendsInfo")
        {
            __result = __result.Replace("8", "100");
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SteamMatchmaking), nameof(SteamMatchmaking.CreateLobby))]
    private static void SteamMatchmaking_CreateLobby(ref int cMaxMembers)
    {
        Plugin.Log.LogInfo($"Creating lobby with {cMaxMembers} members");
    }


    // Start calls the setter before the menu opens. Restore the preference instead of saving 8.
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(SteamLobby), nameof(SteamLobby.Start))]
    private static IEnumerable<CodeInstruction> SteamLobby_Start(IEnumerable<CodeInstruction> instructions)
    {
        var setter = AccessTools.Method(typeof(SteamLobby), nameof(SteamLobby.SetMaxNumPlayers), [typeof(int)]);
        var codes = instructions.ToList();
        for (var i = 1; i < codes.Count; i++)
        {
            if (!codes[i].Calls(setter) || codes[i - 1].opcode != OpCodes.Ldc_I4_8) continue;
            codes[i - 1].opcode = OpCodes.Call;
            codes[i - 1].operand = AccessTools.Method(typeof(Patches), nameof(GetCount));
        }
        return codes;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(SteamLobby), nameof(SteamLobby.SetMaxNumPlayersFromSlider), typeof(float))]
    [HarmonyPatch(typeof(SteamLobby), nameof(SteamLobby.SetMaxNumPlayers), typeof(int))]
    private static IEnumerable<CodeInstruction> SteamLobby_SetMaxNumPlayersFromSlider(IEnumerable<CodeInstruction> instructions)
    {
        var codes = new List<CodeInstruction>(instructions);
        foreach (var t in codes)
        {
            if (t.opcode == OpCodes.Ldc_R4 && t.OperandIs(8))
            {
                t.operand = 100f;
            }

            if (t.opcode != OpCodes.Ldc_I4_8) continue;

            t.opcode = OpCodes.Ldc_I4_S;
            t.operand = 100;
        }

        return codes.AsEnumerable();
    }
}