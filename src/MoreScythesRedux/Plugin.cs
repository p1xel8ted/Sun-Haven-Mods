using MonoMod.Utils;

namespace MoreScythesRedux;

[BepInPlugin(PluginGuid, PluginName, MyPluginInfo.PLUGIN_VERSION)]
[BepInDependency("p1xel8ted.sunhaven.keepalive")]
public class Plugin : BaseUnityPlugin
{
    private const string PluginGuid = "p1xel8ted.sunhaven.morescythesredux";
    private const string PluginName = "More Scythes Redux";
    public static ManualLogSource LOG { get; private set; }

    private void Awake()
    {
        SceneManager.sceneLoaded += (_, _) =>
        {
            if (!_loading)
            {
                StartCoroutine(LoadItems());
            }
        };

        LOG = Logger;
        Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), PluginGuid);
        Shared.ModLogging.Init(Config, Logger);
    }
    
    private bool _loading;

    private System.Collections.IEnumerator LoadItems()
    {
        _loading = true;
        try
        {
            var batch = ItemHandler.LoadItems();
            while (batch.MoveNext())
            {
                yield return batch.Current;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnDestroy()
    {
        OnDisable();
    }
    
    private void OnDisable()
    {
        LOG.LogError($"Plugin {PluginName} was disabled/destroyed! Unless you are exiting the game, please install Keep Alive! - https://www.nexusmods.com/sunhaven/mods/31");
    }

}