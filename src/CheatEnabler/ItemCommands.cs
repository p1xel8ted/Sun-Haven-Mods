namespace CheatEnabler;

internal static class ItemCommands
{
    internal static void Add(int first, int range, int amount)
    {
        if (range <= 0 || amount <= 0 || first > int.MaxValue - (range - 1))
        {
            Utils.LogToPlayer("Use a positive item count and amount within the item ID range.");
            return;
        }

        // Database can return without a callback for unknown IDs and incompatible types.
        for (var offset = 0; offset < range; offset++)
        {
            if (!Valid<ItemData>(first + offset)) return;
        }

        var player = Player.Instance;
        var remaining = range;
        var failed = false;

        void Fail(string message)
        {
            if (failed) return;
            failed = true;
            Utils.LogToPlayer(message);
        }

        // Cached callbacks can run inline. Wait for the entire range before granting any item.
        for (var offset = 0; offset < range && !failed; offset++)
        {
            var id = first + offset;
            Load<ItemData>(id, data =>
            {
                if (failed || --remaining != 0 || !player || player != Player.Instance) return;
                for (var index = 0; index < range; index++)
                {
                    player.Inventory.AddItem(first + index, amount, sendNotification: true);
                }
            }, Fail);
        }
    }

    internal static void SpawnPet(int id)
    {
        if (!Valid<PetData>(id)) return;
        var player = Player.Instance;
        Load<PetData>(id, data =>
        {
            if (!player || player != Player.Instance) return;
            SingletonBehaviour<PetManager>.Instance.SpawnPet(player, new PetItem(data.id));
        }, Utils.LogToPlayer);
    }

    private static bool Valid<T>(int id) where T : ItemData
    {
        if (id > 0 && Database.ValidID(id) && Database.Instance.types.TryGetValue(id, out var type) &&
            typeof(T).IsAssignableFrom(type)) return true;

        Utils.LogToPlayer($"Invalid {(typeof(T) == typeof(PetData) ? "pet" : "item")} ID {id}. Use /finditemid to check the name and ID.");
        return false;
    }

    private static void Load<T>(int id, Action<T> loaded, Action<string> fail) where T : ItemData
    {
        void Failed() => fail($"Failed to load item {id}.");

        try
        {
            Database.GetData<T>(id, data =>
            {
                try
                {
                    if (!data || data.ID != id)
                    {
                        Failed();
                    }
                    else if (data.isDLCItem)
                    {
                        fail($"{data.FormattedName} ({id}) is a DLC item and cannot be added via Cheat Enabler.");
                    }
                    else
                    {
                        loaded(data);
                    }
                }
                catch (Exception ex)
                {
                    fail($"Failed to process item {id}: {ex.Message}");
                }
            }, Failed);
        }
        catch (Exception ex)
        {
            fail($"Failed to load item {id}: {ex.Message}");
        }
    }
}
