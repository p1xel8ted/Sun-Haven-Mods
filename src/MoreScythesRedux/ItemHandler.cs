namespace MoreScythesRedux;

public static class ItemHandler
{
    internal const int OriginalScytheId = 3000;
    internal const int AdamantScytheId = 21810;
    internal const int MithrilScytheId = 21811;
    internal const int SuniteScytheId = 21812;
    internal const int GloriteScytheId = 21813;
    internal const string RecipeListAnvil = "new_Anvil";
    internal const string RecipeListMonsterAnvil = "monster_anvil";
    
    internal static readonly List<(int id, int speed, int damage, string craftingStation, List<ItemInfo> inputs, float craftingHours, ItemData data)> CustomScythes = [];

    private static readonly Dictionary<int, ItemSellInfo> SellInfo = new();

    internal static System.Collections.IEnumerator LoadItems()
    {
        // One batch at a time. Callbacks only populate this batch, never a later save.
        while (true)
        {
            var database = Database.Instance;
            if (!database || SingletonBehaviour<ItemInfoDatabase>.Instance?.allItemSellInfos == null ||
                Utils.GetItemSellInfo(OriginalScytheId) == null)
            {
                yield return null;
                continue;
            }

            foreach (var entry in CustomScythes)
            {
                Register(entry.data, SellInfo[entry.id]);
            }

            (int id, int bar, int speed, int damage, string station, float hours)[] definitions =
            {
                (id: AdamantScytheId, bar: ItemID.AdamantBar, speed: 13, damage: 14, station: RecipeListAnvil, hours: 6f),
                (MithrilScytheId, ItemID.MithrilBar, 14, 18, RecipeListAnvil, 12f),
                (SuniteScytheId, ItemID.SuniteBar, 15, 22, RecipeListAnvil, 24f),
                (GloriteScytheId, ItemID.GloriteBar, 16, 26, RecipeListMonsterAnvil, 48f)
            };
            var missing = definitions.Where(d => !database.validIDs.Contains(d.id) && !database.ids.ContainsValue(d.id)).ToList();
            if (missing.Count == 0) yield break;

            var loaded = new Dictionary<int, ItemData>();
            foreach (var id in missing.Select(d => d.bar).Append(OriginalScytheId))
            {
                if (!database.validIDs.Contains(id))
                {
                    Plugin.LOG.LogError($"Missing scythe dependency {id}");
                    loaded[id] = null;
                    continue;
                }
                Database.GetData<ItemData>(id, data => loaded[id] = data, () => loaded[id] = null);
            }

            while (database && database == Database.Instance && missing.Count > 0)
            {
                if (SingletonBehaviour<ItemInfoDatabase>.Instance?.allItemSellInfos == null ||
                    Utils.GetItemSellInfo(OriginalScytheId) == null)
                {
                    yield return null;
                    continue;
                }
                if (loaded.TryGetValue(OriginalScytheId, out var original))
                {
                    if (!original || !original.useItem) yield break;
                    var previousCount = CustomScythes.Count;
                    foreach (var definition in missing.ToArray())
                    {
                        if (!loaded.TryGetValue(definition.bar, out var bar)) continue;
                        missing.Remove(definition);
                        if (!bar || database.validIDs.Contains(definition.id) || database.ids.ContainsValue(definition.id)) continue;
                        try
                        {
                            CreateAndConfigureItem((definition.id, definition.speed, definition.damage, definition.station,
                                [new ItemInfo { item = bar, amount = 10 }], definition.hours), original);
                        }
                        catch (Exception e)
                        {
                            Plugin.LOG.LogError($"Failed to create scythe {definition.id}: {e}");
                        }
                    }
                    if (CustomScythes.Count != previousCount)
                    {
                        Patches.RefreshTables();
                    }
                }
                if (missing.Count > 0) yield return null;
            }
            if (database && database == Database.Instance) yield break;
        }
    }

    private static void Register(ItemData item, ItemSellInfo info)
    {
        var db = Database.Instance;
        SellInfo[item.id] = info;
        SingletonBehaviour<ItemInfoDatabase>.Instance.allItemSellInfos[item.id] = info;
        db.ids[item.name.RemoveWhitespace().ToLowerInvariant()] = item.id;
        db.types[item.id] = typeof(ToolData);
        db.validIDs.Add(item.id);

        // Both cache keys must point to the same live LRU node.
        LinkedListNode<Database.CacheItem> node = null;
        foreach (var type in new[] { typeof(ItemData), typeof(ToolData) })
        {
            if (!db.cache.TryGetValue(type, out var cache))
            {
                db.cache[type] = cache = new Dictionary<object, LinkedListNode<Database.CacheItem>>();
            }
            if (cache.TryGetValue(item.id, out var existing) && existing.List == db.lruList)
            {
                if (ReferenceEquals(existing.Value.Data, item) && node == null)
                {
                    node = existing;
                }
                else if (existing != node)
                {
                    db.lruList.Remove(existing);
                }
            }
            node ??= db.lruList.AddFirst(new Database.CacheItem(item.id, item));
            cache[item.id] = node;
        }
    }

    private static void CreateAndConfigureItem((int id, int speed, int damage, string craftingStation, List<ItemInfo> inputs, float craftingHours) scythe, ItemData data)
    {
        var originalSellInfo = Utils.GetItemSellInfo(data.id);
        if (originalSellInfo == null) return;
        var jsonData = FileLoader.LoadFile(Assembly.GetExecutingAssembly(), $"data.{scythe.id}.json");
        if (string.IsNullOrEmpty(jsonData))
        {
            Plugin.LOG.LogError($"Failed to load JSON data for item {scythe.id}");
            return;
        }

        var iconData = FileLoader.LoadFileBytes(Assembly.GetExecutingAssembly(), $"img.{scythe.id}.png");
        if (iconData == null)
        {
            Plugin.LOG.LogError($"Failed to load icon data for item {scythe.id}");
            return;
        }

        var item = ScriptableObject.CreateInstance<ToolData>();
        JsonUtility.FromJsonOverwrite(jsonData, item);
        item.icon = SpriteUtil.CreateSprite(iconData, $"Modded item icon {scythe.id}");

        var useItem = Object.Instantiate(data.useItem);
        var weaponComponent = useItem.GetComponent<Weapon>();
        var damageSourceComponent = useItem.GetComponent<DamageSource>();
        if (!weaponComponent || !damageSourceComponent)
        {
            Object.Destroy(useItem.gameObject);
            Object.Destroy(item);
            Plugin.LOG.LogError("Required components not found on useItem");
            return;
        }

        Object.DontDestroyOnLoad(useItem.gameObject);
        Object.DontDestroyOnLoad(item);
        item.useItem = useItem;
        useItem.gameObject.AddComponent<CustomScythe>();

        weaponComponent._frameRate = scythe.speed;
        damageSourceComponent._damageRange.Set(scythe.damage - 8, scythe.damage);
        useItem.gameObject.SetActive(false);

        var itemSellInfo = new ItemSellInfo
        {
            name = item.name,
            keyName = item.name,
            sellPrice = item.sellPrice,
            orbSellPrice = item.orbsSellPrice,
            ticketSellPrice = item.ticketSellPrice,
            stackSize = item.stackSize,
            isMeal = originalSellInfo.isMeal,
            isFruit = originalSellInfo.isFruit,
            isArtisanryItem = originalSellInfo.isArtisanryItem,
            isForageable = item.isForageable,
            isPotion = originalSellInfo.isPotion,
            isGem = item.isGem,
            isAnimalProduct = item.isAnimalProduct,
            itemType = originalSellInfo.itemType,
            rarity = item.rarity,
            decorationType = item.decorationType,
        };

        Register(item, itemSellInfo);
        var newScythe = (scythe.id, scythe.speed, scythe.damage, scythe.craftingStation, scythe.inputs, scythe.craftingHours, item);

        CustomScythes.Add(newScythe);
        Plugin.LOG.LogInfo($"Created item {item.id} with name {item.name}");
    }
}

internal sealed class CustomScythe : MonoBehaviour { }
