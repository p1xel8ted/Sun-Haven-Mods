namespace NoTimeForFishing;


public static class TranspilerMethods
{
    internal static bool MuseumChance(float chance)
    {
        if (!Plugin.IncreaseMuseumFishChance.Value) return Utilities.Chance(chance);
        
        var newChance = Utilities.Chance(Plugin.IncreaseMuseumFishChanceValue.Value);
        if (Plugin.Debug.Value)
        {
            Plugin.LOG.LogInfo($"Museum chance modified from {chance} to {Plugin.IncreaseMuseumFishChanceValue.Value}");
        }
        return newChance;
    }
    
    internal static float GetPathMoveSpeed(float defaultSpeed)
    {
        return Plugin.DoubleBaseFishSwimSpeed.Value ? defaultSpeed * 2f : defaultSpeed;
    }

    internal static bool ModifyNibbleChance(float chance)
    {
        return Plugin.NibblingBehaviour.Value && Utilities.Chance(chance);
    }  
}