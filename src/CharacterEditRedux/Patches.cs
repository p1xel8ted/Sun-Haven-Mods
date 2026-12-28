using System.Collections.Generic;
using MemoryPack;

namespace CharacterEditRedux;

[Harmony]
public static class Patches
{
    private static SaveEdit _edit;
    private static GameSaveData _working;
    private static GameSaveData _previous;
    private static bool _busy;
    private static readonly ArmorType[] VanityTypes = [ArmorType.Hat, ArmorType.Chest, ArmorType.Gloves, ArmorType.Pants, ArmorType.Back];
    internal static Sprite MouseOverImage;
    internal static Sprite DefaultImage;
    private static MainMenuController MainMenuController => MainMenuController.Instance;
    private static GameSave GameSave => SingletonBehaviour<GameSave>.Instance;
    private static CharacterClothingStyles CharacterClothingStyles => SingletonBehaviour<CharacterClothingStyles>.Instance;
    private static NewCharacterCreator NewCharacterCreator => MainMenuController.newCharacterCreator;
    private static CharacterData CurrentCharacterData => NewCharacterCreator.CurrentCharacter;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(SavePanel), nameof(SavePanel.SetPlayerImage))]
    private static void SavePanel_SetPlayerImage(SavePanel __instance, CharacterData character)
    {
        AddEditButton(__instance, character);
    }

    private static void AddEditButton(SavePanel savePanel, CharacterData character)
    {
        var saves = GameSave.Saves;
        var index = saves.FindIndex(s => s.characterData == character);
        if (index < 0) return;

        var fileName = saves[index].fileName;

        var buttonObject = Object.Instantiate(savePanel.deleteButton.gameObject, savePanel.deleteButton.transform.parent);
        buttonObject.name = "CharacterEditRedux";

        var rect = buttonObject.GetComponent<RectTransform>();
        rect.anchoredPosition = new Vector2(20, -65);

        var wishButton = buttonObject.GetComponent<UIButton>();
        wishButton.defaultImage = DefaultImage;
        wishButton.hoverOverImage = MouseOverImage;
        wishButton.pressedImage = MouseOverImage;

        var button = buttonObject.GetComponent<Button>();
        button.image.sprite = DefaultImage;

        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => BeginEdit(fileName, character));
    }

    private static void BeginEdit(string fileName, CharacterData selected)
    {
        if (_edit != null || !GameSave.Saves.Any(s => s.characterData == selected && s.fileName == fileName)) return;
        try
        {
            // Edit a detached full save. Menu entries may only be cached headers.
            var edit = new SaveEdit(Path.Combine(Application.persistentDataPath, "Saves"), fileName);
            var data = SaveLoadingSystem.LoadFullSaveFile(Path.Combine("CE_Backups", Path.GetFileName(edit.Backup)));
            if (data?.isFullSave != true || data.worldData == null || data.characterData == null ||
                data.characterData.characterName != selected.characterName)
            {
                throw new IOException("Could not load the selected character in full.");
            }

            data.fileName = fileName;
            _previous = GameSave.CurrentSave;
            _working = data;
            _edit = edit;
            GameSave.CurrentSave = data;
            NewCharacterCreator.CurrentCharacter = data.characterData;
            MainMenuController.EnableMenu(MainMenuController.newCharacterMenu);
            MainMenuController.backCharacterButton.onClick.AddListener(CancelEdit);
            MainMenuController.confirmCharacterButton.onClick.RemoveAllListeners();
            MainMenuController.confirmCharacterButton.onClick.AddListener(ConfirmCharacterEdit);
            var ids = VanityTypes.Select(type => (short)PlayerInventory.GetVanityIndexByArmorType(type))
                .Select(slot => data.characterData.Items.TryGetValue(slot, out var entry) && entry?.Item is ArmorItem armor ? armor.ID() : 0);
            ResolveArmor(ids, SetupCharacter);
        }
        catch (Exception ex)
        {
            AbortEdit(ex);
        }
    }

    private static void ResolveArmor(IEnumerable<int> ids, Action<Dictionary<int, ArmorData>> ready)
    {
        var edit = _edit;
        var pending = new HashSet<int>(ids.Where(id => id != 0));
        var loaded = new Dictionary<int, ArmorData>();
        _busy = true;
        if (pending.Count == 0)
        {
            _busy = false;
            ready(loaded);
            return;
        }

        foreach (var id in pending.ToArray())
        {
            if (_edit != edit) return;
            if (!PSS.Database.ValidID(id) || !PSS.Database.Instance.types.TryGetValue(id, out var type) ||
                !typeof(ArmorData).IsAssignableFrom(type))
            {
                throw new IOException($"Unknown armor ID {id}.");
            }
            PSS.Database.GetData<ArmorData>(id, Complete, () => Complete(null));

            void Complete(ArmorData armor)
            {
                if (_edit != edit || !pending.Remove(id)) return;
                try
                {
                    if (GameSave.CurrentSave != _working || CurrentCharacterData != _working.characterData)
                    {
                        throw new IOException("The active character changed.");
                    }
                    if (!armor || armor.id != id || !armor.clothingLayerData)
                    {
                        throw new IOException($"Could not load armor {id}.");
                    }
                    loaded.Add(id, armor);
                    if (pending.Count != 0) return;
                    _busy = false;
                    ready(loaded);
                }
                catch (Exception ex)
                {
                    AbortEdit(ex);
                }
            }
        }
    }

    private static void ConfirmCharacterEdit()
    {
        if (_busy || _edit == null) return;
        try
        {
            var snapshot = NewCharacterCreator.currentClothingDictionary.ToArray();
            var styles = snapshot
                .Where(pair => pair.Key is ClothingLayer.FrontGloves or ClothingLayer.Back or ClothingLayer.Hat or ClothingLayer.Chest or ClothingLayer.Pants)
                .Where(pair => pair.Value && (pair.Value.armorDataID > 0 || pair.Value.armorData))
                .ToDictionary(pair => pair.Key, pair => pair.Value.armorDataID > 0 ? pair.Value.armorDataID : pair.Value.armorData.id);
            ResolveArmor(styles.Values, loaded =>
            {
                if (!snapshot.SequenceEqual(NewCharacterCreator.currentClothingDictionary))
                {
                    throw new IOException("Clothing changed while loading.");
                }
                foreach (var id in styles.Values.Distinct())
                {
                    var armor = loaded[id];
                    if (!VanityTypes.Contains(armor.armorType))
                    {
                        throw new IOException("Invalid vanity type.");
                    }
                    var slot = (short)PlayerInventory.GetVanityIndexByArmorType(armor.armorType);
                    if (!CurrentCharacterData.Items.TryGetValue(slot, out var existing) || existing?.Item?.ID() != id)
                    {
                        CurrentCharacterData.Items[slot] = new InventoryItemData { Amount = 1, Item = armor.GenerateArmorItem() };
                    }

                    var layer = armor.clothingLayerData.clothingLayers[0];
                    NewCharacterCreator.SetClothingLayerData(NewCharacterCreator.defaultLayers[layer], layer, false);
                }
                SaveChanges();
            });
        }
        catch (Exception ex)
        {
            AbortEdit(ex);
        }
    }

    private static void SaveChanges()
    {
        var data = _working;
        if (GameSave.CurrentSave != data || CurrentCharacterData != data.characterData)
        {
            throw new IOException("The active character changed.");
        }
        var character = data.characterData;
        if (string.IsNullOrWhiteSpace(character.characterName))
        {
            throw new IOException("A character name is required.");
        }
        var name = SaveLoadingSystem.SanitizeFileName(character.characterName);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new IOException("Invalid character name.");
        }
        var suffix = character.characterIndex == 0 ? "" : character.characterIndex.ToString();
        data.fileName = name + suffix + ".save";
        var bytes = SaveLoadingSystem.CompressBytes(MemoryPackSerializer.Serialize(in data));
        data.fileName = _edit.Commit(data.fileName, bytes, path =>
        {
            var check = SaveLoadingSystem.LoadFullSaveFile(Path.GetFileName(path));
            return check?.isFullSave == true && check.worldData != null &&
                   check.characterData?.characterName == character.characterName &&
                   check.characterData.characterIndex == character.characterIndex;
        });

        // LoadAllCharacters enables caching. Invalidate both keys first so it
        // rebuilds the edited header from disk, even for a case-only change.
        SaveLoadingSystem.UseCaching = true;
        var headers = SaveLoadingSystem.GetCacheHeaders();
        headers?.Remove(Path.GetFileName(_edit.Source));
        headers?.Remove(data.fileName);
        GameSave.LoadAllCharacters();
        _previous = data;
        CancelEdit();
        MainMenuController.EnableMenu(MainMenuController.homeMenu);
    }

    private static void AbortEdit(Exception ex)
    {
        Plugin.Log.LogError($"Character edit stopped: {ex}");
        if (_edit == null) return;
        CancelEdit();
        MainMenuController.EnableMenu(MainMenuController.homeMenu);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MainMenuController), nameof(MainMenuController.EnableMenu))]
    private static void MenuChanged(GameObject menu)
    {
        if (_edit != null && menu != MainMenuController.newCharacterMenu)
        {
            CancelEdit();
        }
    }

    private static void CancelEdit()
    {
        if (_edit == null) return;
        if (GameSave.CurrentSave == _working)
        {
            GameSave.CurrentSave = _previous;
        }
        if (NewCharacterCreator.CurrentCharacter == _working.characterData)
        {
            NewCharacterCreator.CurrentCharacter = _previous?.characterData;
        }
        _edit = null;
        _working = _previous = null;
        _busy = false;
        MainMenuController.backCharacterButton.onClick.RemoveListener(CancelEdit);
        MainMenuController.SetupButtons();
    }

    private static void RestoreBirthday()
    {
        var seasonName = CurrentCharacterData.BirthdaySeason;
        var day = CurrentCharacterData.BirthdayDay;

        if (!Enum.TryParse<Season>(seasonName, out var season))
        {
            Plugin.Log.LogWarning($"Could not parse birthday season '{seasonName}', leaving picker unset");
            return;
        }

        // Mirrors what the game does once a player picks a birthday during creation:
        // updates lastSelectedMonth/Day, refreshes the icon, and re-stamps the
        // CurrentCharacter properties. inSalon is false here because EnableMenu
        // already triggered NewCharacterCreator.OnEnable.
        NewCharacterCreator.SetBirthdayMonthDay(season, day);
        NewCharacterCreator.SetBirthdayConfirmed();

        // Pre-seed the picker popup so re-opening it shows the current birthday
        // instead of stale state from a previous session. The picker stores the
        // day zero-indexed; SetBirthday writes (birthDay + 1) on close.
        var birthdayUI = PlayerBirthdayUI.Instance;
        if (birthdayUI)
        {
            birthdayUI.birthMonth = seasonName;
            birthdayUI.birthDay = day - 1;
        }
    }

    private static void SetupCharacter(Dictionary<int, ArmorData> loaded)
    {
        var originalStyles = new Dictionary<byte, string>(CurrentCharacterData.StyleData);
        NewCharacterCreator.currentClothingDictionary.Clear();
        NewCharacterCreator.currentClothingColorDictionary.Clear();
        NewCharacterCreator.nameInputField.text = CurrentCharacterData.characterName;

        RestoreBirthday();

        if (!CurrentCharacterData.male)
        {
            NewCharacterCreator.SetFemale();
        }
        else
        {
            NewCharacterCreator.SetMale();
        }

        var currentClothingDictionary = NewCharacterCreator.currentClothingDictionary;

        foreach (var layer in (ClothingLayer[]) Enum.GetValues(typeof(ClothingLayer)))
        {
            if (!originalStyles.TryGetValue((byte)layer, out var key)) continue;
            var style = CharacterClothingStyles.GetStyle(layer, key);

            if (!style) continue;

            currentClothingDictionary[layer] = style;
            NewCharacterCreator.SetClothingLayerData(style, layer);
        }

        foreach (var armor in loaded.Values)
        {
            foreach (var layer in armor.clothingLayerData.clothingLayers)
            {
                NewCharacterCreator.SetClothingLayerData(armor.clothingLayerData, layer);
            }
        }

        NewCharacterCreator.UpdateStartingItems();
    }
}
