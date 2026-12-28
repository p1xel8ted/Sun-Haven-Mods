namespace NoTimeForFishing;

[Harmony]
public static class Transpilers
{
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(Fish), nameof(Fish.BiteRoutine), MethodType.Enumerator)]
    public static IEnumerable<CodeInstruction> Fish_BiteRoutine_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var chance = AccessTools.Method(typeof(Utilities), nameof(Utilities.Chance));
        var codes = instructions.ToList();
        for (var i = 1; i < codes.Count; i++)
        {
            if (codes[i].Calls(chance) && codes[i - 1].operand is 0.65f or 0.4f)
            {
                codes[i].operand = AccessTools.Method(typeof(TranspilerMethods), nameof(TranspilerMethods.ModifyNibbleChance));
            }
        }
        return codes;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.CatchFishWithDialogue))]
    public static IEnumerable<CodeInstruction> MuseumReward(IEnumerable<CodeInstruction> instructions)
    {
        var chance = AccessTools.Method(typeof(Utilities), nameof(Utilities.Chance));
        var items = AccessTools.Field(typeof(FishingRod), nameof(FishingRod.fishingMuseumItems));
        var codes = instructions.ToList();
        for (var i = 1; i + 3 < codes.Count; i++)
        {
            if (codes[i - 1].operand is 0.05f && codes[i].Calls(chance) &&
                codes[i + 1].opcode.FlowControl == FlowControl.Cond_Branch && codes[i + 3].LoadsField(items))
            {
                codes[i].operand = AccessTools.Method(typeof(TranspilerMethods), nameof(TranspilerMethods.MuseumChance));
                return codes;
            }
        }
        Plugin.LOG.LogError("Museum reward roll not found. Keeping the original chance.");
        return codes;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(Fish), nameof(Fish.TargetBobber))]
    public static IEnumerable<CodeInstruction> Fish_TargetBobber_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var target = AccessTools.Field(typeof(Fish), nameof(Fish._targetBobber));
        var speed = AccessTools.Field(typeof(Fish), nameof(Fish._pathMoveSpeed));
        var codes = instructions.ToList();
        var index = codes.FindIndex(code => code.StoresField(target));
        if (index < 0)
        {
            Plugin.LOG.LogError("Bobber assignment not found. Keeping the original swim speed.");
            return codes;
        }

        // The game has already applied the distance and talent adjustments here.
        codes.InsertRange(index + 1, new CodeInstruction[]
        {
            new(OpCodes.Ldarg_0),
            new(OpCodes.Ldarg_0),
            new(OpCodes.Ldfld, speed),
            new(OpCodes.Call, AccessTools.Method(typeof(TranspilerMethods), nameof(TranspilerMethods.GetPathMoveSpeed))),
            new(OpCodes.Stfld, speed)
        });
        return codes;
    }
}
