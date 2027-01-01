using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace TerrariaCI;

public static class BrowserCheck
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static Mod Get(string name) => ModLoader.TryGetMod(name, out var mod) ? mod : throw new Exception("Missing " + name);
    private static Type Class(string mod, string name) => Get(mod).Code.GetType(mod + "." + name, true);
    private static void Check(bool passed, string description) {
        if (!passed) throw new InvalidOperationException(description);
    }

    public static void Run(bool afterReload) {
        var ci = Get("TerrariaCI");
        var bosses = (Dictionary<string, Dictionary<string, object>>)Get("BossChecklist").Call("GetBossInfoDictionary", ci, "2.2.4");
        var eye = bosses.Values.First(b => (bool)b["isBoss"] && ((List<int>)b["npcIDs"]).Contains(NPCID.EyeofCthulhu));
        Check(((Func<bool>)eye["downed"])() == NPC.downedBoss1, "BossChecklist: wrong Eye of Cthulhu status");

        var isBoss = Class("BossCursor", "UI.UiCursorElement").GetMethod("IsBoss", Static);
        bool HasArrow(int id) => (bool)isBoss.Invoke(null, new object[] { ContentSamples.NpcsByNetId[id] });
        Check(HasArrow(NPCID.EyeofCthulhu) && !HasArrow(NPCID.Guide), "BossCursor: boss vs town NPC detection failed");

        var census = Class("Census", "CensusSystem");
        var system = census.GetField("instance", Static).GetValue(null);
        var townsfolk = (IEnumerable)census.GetField("realTownNPCsInfos", Instance).GetValue(system);
        var merchant = townsfolk.Cast<object>().First(x => (int)x.GetType().GetField("type", Instance).GetValue(x) == NPCID.Merchant);
        var criteria = (LocalizedText)merchant.GetType().GetField("conditions", Instance).GetValue(merchant);
        Check(!string.IsNullOrWhiteSpace(criteria.Value) && !criteria.Key.EndsWith(".Unknown"), "Census: no Merchant conditions");

        var io = Class("RecipeBrowser", "RecipeIO");
        var torch = Enumerable.Range(0, Recipe.numRecipes).First(i => Main.recipe[i].createItem.type == ItemID.Torch);
        var stored = io.GetMethod("Save", Static).Invoke(null, new object[] { Main.recipe[torch] });
        int restored = (int)io.GetMethod("Load", Static).Invoke(null, new[] { stored });
        Check(restored >= 0 && Main.recipe[restored].createItem.type == ItemID.Torch, "RecipeBrowser: torch query round-trip");

        var sync = Class("RecipeFavoritesSync", "RecipeFavoritesSync");
        var hook = Class("RecipeFavoritesSync", "Integration.MagicStorage.MagicStorageFavoriteHook")
            .GetField("favoriteChangedHook", Static).GetValue(null);
        Check(hook != null && (bool)hook.GetType().GetProperty("IsApplied").GetValue(hook), "RecipeFavoritesSync: missing Magic Storage hook");
        var stations = Class("RecipeFavoritesSync", "Integration.RecipeBrowser.RecipeBrowserNestedCraftingStationHook")
            .GetField("stationPredicateHook", Static).GetValue(null);
        Check(stations != null && (bool)stations.GetType().GetProperty("IsApplied").GetValue(stations), "RecipeFavoritesSync: missing nested station hook");
        var missingStation = Class("RecipeBrowser", "RecipePath").GetMethod("IsMissingCraftingStation", Static);
        Check(!(bool)missingStation.Invoke(null, new object[] { -1 }), "Recipe Browser: no-station recipe rejected");
        bool[] seenTiles = (bool[])Class("RecipeBrowser", "RecipeBrowserPlayer").GetField("seenTiles", Static).GetValue(null);
        Check((bool)missingStation.Invoke(null, new object[] { (int)TileID.WorkBenches }) == !seenTiles[TileID.WorkBenches],
            "Recipe Browser: wrong Work Bench availability in a fresh environment");
        List<int> Favorites() => (List<int>)sync.GetMethod("GetRecipeBrowserFavorites", Static).Invoke(null, null);
        var favorites = Favorites();
        var rb = Class("RecipeBrowser", "RecipeBrowserUI");
        var ui = rb.GetField("instance", Static).GetValue(null);
        var original = (List<int>)rb.GetProperty("localPlayerFavoritedRecipes", Instance).GetValue(ui);
        Check(ReferenceEquals(favorites, original) && favorites != null, "RecipeFavoritesSync: wrong player or list");
        int probe = Enumerable.Range(0, Recipe.numRecipes).First(i => !favorites.Contains(i));
        var panel = rb.GetProperty("ShowFavoritePanel", Instance);
        bool shown = (bool)panel.GetValue(ui);
        var prior = favorites.ToArray();
        bool Set(bool value) => (bool)sync.GetMethod("SetRecipeBrowserFavorite", Static).Invoke(null, new object[] { probe, value });
        try {
            Check(Set(true) && Favorites().Contains(probe), "RecipeFavoritesSync: could not add favorite");
            Check(Set(false) && favorites.SequenceEqual(prior), "RecipeFavoritesSync: could not clear favorite");
        } finally {
            favorites.Remove(probe);
            if (!shown) panel.SetValue(ui, false);
        }
        var syncPlayer = (ModPlayer)Activator.CreateInstance(Class("RecipeFavoritesSync", "Integration.RecipeBrowser.RecipeFavoritesSyncPlayer"));
        syncPlayer.LoadData(new TagCompound { ["SyncedMagicStorageTypes"] = new List<int> { ItemID.Torch } });
        var migrated = new TagCompound();
        syncPlayer.SaveData(migrated);
        var stableNames = migrated.GetList<string>("SyncedMagicStorageItemNames");
        Check(stableNames.Count == 1 && stableNames[0] == "Terraria/Torch", "Favorites: incorrect legacy item migration");
        syncPlayer.LoadData(migrated);
        var saved = new TagCompound();
        syncPlayer.SaveData(saved);
        Check(saved.GetList<string>("SyncedMagicStorageItemNames").SequenceEqual(stableNames), "Favorites: names did not persist");

        var catalogueType = Class("RecipeBrowser", "RecipeCatalogueUI");
        var catalogue = catalogueType.GetField("instance", Static).GetValue(null);
        var slot = catalogueType.GetField("queryItem", Instance).GetValue(catalogue);
        var itemField = slot.GetType().GetField("item", Instance);
        var oldQuery = itemField.GetValue(slot);
        var browser = rb.GetProperty("ShowRecipeBrowser", Instance);
        bool open = (bool)browser.GetValue(ui);
        try {
            if (!open) browser.SetValue(ui, true);
            itemField.SetValue(slot, new Item(ItemID.Torch));
            catalogueType.GetField("updateNeeded", Instance).SetValue(catalogue, true);
            catalogueType.GetMethod("UpdateGrid", Instance).Invoke(catalogue, null);
            var grid = catalogueType.GetField("recipeGrid", Instance).GetValue(catalogue);
            var slots = (IList)grid.GetType().GetField("_items", Instance).GetValue(grid);
            Check(slots.Count > 0 && slots.Count < Recipe.numRecipes, "Recipe Browser: unfiltered or empty recipe grid");
            Check(slots.Cast<object>().Any(s => (int)s.GetType().GetField("index", Instance).GetValue(s) == torch),
                "Recipe Browser: torch query omitted its own recipe");
            ci.Logger.Info($"PASS Recipe Browser torch catalogue query ({slots.Count} matches) and favorites save migration");
        } finally {
            itemField.SetValue(slot, oldQuery);
            catalogueType.GetField("updateNeeded", Instance).SetValue(catalogue, true);
            if (!open) browser.SetValue(ui, false);
        }
        ci.Logger.Info("PASS browser mods, boss detection, town conditions, recipe lookup, favorites and integration hook " +
            (afterReload ? "after reload" : "on first load"));
    }
}
