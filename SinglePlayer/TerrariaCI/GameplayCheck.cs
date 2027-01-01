using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaCI;

public static class GameplayCheck
{
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    private static void Check(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static Mod Loaded(string name) => ModLoader.TryGetMod(name, out var mod) && mod?.Code != null
        ? mod : throw new InvalidOperationException(name + " missing from smoke test");

    private static FieldInfo Field(Type t, string name) => t.GetField(name, Static | BindingFlags.Instance)
        ?? throw new MissingFieldException(t.FullName, name);

    private static T Value<T>(object obj, string name) => obj != null &&
        Field(obj.GetType(), name).GetValue(obj) is T value ? value : throw new InvalidOperationException("Missing " + name);

    public static void Run(bool afterReload) {
        var player = Main.LocalPlayer;
        Check(player != null && player.active && !Main.gameMenu && Main.netMode == NetmodeID.SinglePlayer, "Expected an active single player");
        CheckMunchies(player);
        CheckReforge(player);
        CheckExcavator(player);
        CheckTrash();
        Loaded("TerrariaCI").Logger.Info("PASS gameplay " + (afterReload ? "reload" : "fresh") +
            " Munchies life crystal counter, AutoReforge stack price, OreExcavator whitelist and drop teleport, AutoTrash pickup");
    }

    public static void Check146() {
        var minion = new Projectile();
        minion.SetDefaults(ProjectileID.BabySlime);
        int slots = minion.minionSlots;
        Check(minion.minion && slots == 1 && ItemID.Sets.StaffMinionSlotsRequired[ItemID.SlimeStaff] == slots,
            "Slime Staff and summoned minion slot counts differ");

        // Coins held in separate banks must not wrap at Int32.MaxValue.
        var dummy = new Player();
        dummy.inventory[0] = new Item(ItemID.CopperCoin, 12);
        dummy.bank.item[0] = new Item(ItemID.PlatinumCoin, 3000);
        dummy.bank4.item[0] = new Item(ItemID.GoldCoin, 5);
        var total = Loaded("AutoReforge").Code.GetType("GadgetBox.GadgetMethods", true).GetMethod("GetTotalMoney", Static);
        Check((long)total.Invoke(null, new object[] { dummy }) == 3000050012L, "Auto Reforge bank total");

        var ore = Loaded("OreExcavator");
        var config = Field(ore.GetType(), "ServerConfig").GetValue(null);
        var amount = Field(config.GetType(), "manaConsumption");
        var oldCost = amount.GetValue(config);
        var pay = ore.Code.GetType("OreExcavator.Alteration", true).GetMethod("HasAndConsumeMana", Static);
        var player = Main.LocalPlayer;
        int original = player.statMana;
        try {
            amount.SetValue(config, 1f);
            player.statMana = 10;
            Check((bool)pay.Invoke(null, new object[] { 3f, Main.myPlayer }) && player.statMana == 7, "Ore Excavator mana debit");
            Check(!(bool)pay.Invoke(null, new object[] { 9f, Main.myPlayer }) && player.statMana == 7, "Ore Excavator insufficient mana");
        } finally {
            amount.SetValue(config, oldCost);
            player.statMana = original;
        }
        var dropped = new WorldItem(new Item(ModContent.ItemType<MagicStorage.Items.StorageComponent>()));
        Check(dropped.width == 16 && dropped.height == 16, "Magic Storage world item size");
    }

    private static void CheckMunchies(Player player) {
        var mod = Loaded("Munchies");
        var type = mod.Code.GetType("Munchies.Models.Report", true);
        var list = Field(type, "ConsumablesList").GetValue(null) as IEnumerable;
        Check(list != null && Field(mod.GetType(), "ToggleReportHotKey").GetValue(null) is ModKeybind, "Munchies registration failed");
        var crystal = list.Cast<object>().SelectMany(e => Value<IEnumerable>(e, "Consumables").Cast<object>())
            .FirstOrDefault(c => Value<int>(c, "ID") == ItemID.LifeCrystal);
        Check(crystal != null && Value<Func<int>>(crystal, "CurrentCount")() == player.ConsumedLifeCrystals &&
            Value<Func<int>>(crystal, "TotalCount")() == 15, "Munchies life crystal count");
    }

    private static void CheckReforge(Player player) {
        var type = Loaded("AutoReforge").Code.GetType("GadgetBox.GadgetMethods", true);
        var price = type.GetMethod("ReforgePrice", Static);
        Check(price != null, "AutoReforge price hook missing");
        var item = new Item(ItemID.Shuriken, 20);
        long expected = (long)item.stack * item.value;
        if (player.discountAvailable) expected = (long)(expected * 0.8);
        expected = (long)((float)expected * player.currentShoppingSettings.PriceAdjustment) / 3;
        Check(expected > 0 && price.Invoke(null, new object[] { item, player }) is long cost && cost == expected,
            "AutoReforge stack price mismatch");
    }

    private static void CheckExcavator(Player player) {
        var mod = Loaded("OreExcavator");
        var type = mod.GetType();
        var action = Enum.Parse(mod.Code.GetType("OreExcavator.Enumerations.ActionType", true), "TileWhiteListed");
        var allowed = type.GetMethod("CheckIfAllowed", Static);
        Check(allowed?.Invoke(null, new object[] { (int)TileID.Iron, action, -1, true }) is true,
            "OreExcavator failed default Iron whitelist check");
        var config = Field(type, "ServerConfig").GetValue(null) ?? throw new InvalidOperationException("OreExcavator config missing");
        var teleport = Field(config.GetType(), "teleportLoot");
        var excavating = Field(type, "KillCalled");
        var previousTeleport = teleport.GetValue(config);
        var previousExcavating = excavating.GetValue(null);
        var drop = new WorldItem(new Item(ItemID.IronOre)) {
            position = player.position + new Vector2(80, 0), grabDelayTime = 30
        };
        try {
            teleport.SetValue(config, true);
            excavating.SetValue(null, true);
            mod.Find<GlobalItem>("ExcavatorItem").OnSpawn(drop, new EntitySource_TileBreak(20, 20));
            Check(drop.position == player.position && drop.grabDelayTime == 0, "OreExcavator drop teleport failed");
        } finally {
            excavating.SetValue(null, previousExcavating);
            teleport.SetValue(config, previousTeleport);
        }
    }

    private static void CheckTrash() {
        var mod = Loaded("AutoTrash");
        var testPlayer = new Player { whoAmI = Main.myPlayer };
        var state = testPlayer.GetModPlayer(mod.Find<ModPlayer>("AutoTrashPlayer"));
        Field(state.GetType(), "AutoTrashEnabled").SetValue(state, true);
        Value<List<Item>>(state, "AutoTrashItems").Add(new Item(ItemID.DirtBlock));
        var leftover = testPlayer.GetItem(new Item(ItemID.DirtBlock, 7), GetItemSettings.PickupItemFromWorld);
        var last = Value<Item>(state, "LastAutoTrashItem");
        Check(leftover != null && leftover.IsAir && last.type == ItemID.DirtBlock && last.stack == 7 &&
            !testPlayer.inventory.Any(i => i?.type == ItemID.DirtBlock), "AutoTrash did not intercept pickup");
    }
}
