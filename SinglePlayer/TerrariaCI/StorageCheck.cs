using System;
using System.Linq;
using MagicStorage.Components;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

public static class StorageCheck
{
    public static void Run(bool afterReload)
    {
        if (Main.netMode != NetmodeID.SinglePlayer || Main.gameMenu)
            throw new InvalidOperationException("Magic Storage check requires a disposable single-player world.");

        var hearts = TileEntity.ByPosition.Values.OfType<TEStorageHeart>().ToArray();
        if (hearts.Length != (afterReload ? 1 : 0))
            throw new InvalidOperationException($"Unexpected Magic Storage heart count: {hearts.Length}, afterReload={afterReload}.");

        int componentType = ModContent.ItemType<MagicStorage.Items.StorageComponent>();
        TEStorageHeart heart;
        if (!afterReload) {
            var (x,y) = FindVacantArea();
            Place<StorageHeart>(x,y);
            Place<StorageUnit>(x+2,y);
            heart = (TEStorageHeart)TileEntity.ByPosition[new Point16(x,y)];
            if (heart.GetStorageUnits().SingleOrDefault() is not TEStorageUnit unit || unit.Capacity < 2)
                throw new InvalidOperationException("Magic Storage failed to connect a usable storage unit.");
            Deposit(heart, ItemID.StoneBlock, 25);
            Deposit(heart, ItemID.StoneBlock, 17);
            Deposit(heart, componentType, 1);
        } else {
            heart = hearts.Single();
        }

        int ax = heart.Position.X - 2, ay = heart.Position.Y;
        if (!afterReload) Place<CraftingAccess>(ax, ay);
        var access = (TECraftingAccess)TileEntity.ByPosition[new Point16(ax,ay)];
        if (access.GetHeart() != heart)
            throw new InvalidOperationException("Crafting Access did not connect to the storage heart.");
        if (!afterReload) {
            Item station = new(ItemID.WorkBench, 2);
            access.TryDepositStation(station);
            access.TryDepositStation(station);
            if (station.stack != 1) throw new InvalidOperationException("Duplicate work bench accepted.");
        }
        if (access.stations.Count != 1 || access.stations[0].type != ItemID.WorkBench)
            throw new InvalidOperationException("Storage work bench not retained.");
        Item[] contents = heart.GetStoredItems().ToArray();
        if (contents.Length != 2 || !contents.Any(i => i.type == ItemID.StoneBlock && i.stack == 42)
            || !contents.Any(i => i.type == componentType && i.stack == 1 && i.ModItem is MagicStorage.Items.StorageComponent))
            throw new InvalidOperationException($"Incorrect stored items, afterReload={afterReload}: " + string.Join(", ", contents.Select(i => $"{i.type}x{i.stack}")));

        if (!afterReload)
            return;
        Withdraw(heart, ItemID.StoneBlock, 11);
        Withdraw(heart, ItemID.StoneBlock, 31);
        Withdraw(heart, componentType, 1);
        if (heart.GetStoredItems().Any())
            throw new InvalidOperationException("Storage not empty after complete withdrawal.");
    }

    private static (int,int) FindVacantArea()
    {
        for (int dy = 6; dy < 70; dy++)
            for (int dx = 12; dx < 60; dx++) {
                int x = Main.spawnTileX + dx, y = Main.spawnTileY - dy;
                if (!WorldGen.InWorld(x, y, 10))
                    continue;
                bool empty = true;
                for (int i = x-3; i <= x+4 && empty; i++)
                    for (int j = y-1; j <= y+2; j++) {
                        var tile = Main.tile[i,j];
                        if (tile.HasTile || tile.LiquidAmount != 0 || TileEntity.ByPosition.ContainsKey(new Point16(i,j)))
                            empty = false;
                    }
                if (empty)
                    return (x,y);
            }
        throw new InvalidOperationException("No unoccupied area for storage test.");
    }

    private static void Place<T>(int x, int y) where T : StorageComponent
    {
        var tile = ModContent.GetInstance<T>();
        if (!WorldGen.PlaceObject(x+1, y+1, tile.Type, mute: true))
            throw new InvalidOperationException($"Failed to place {tile.Name} at {x},{y}.");
        if (!TileEntity.ByPosition.ContainsKey(new Point16(x,y)))
            tile.GetTileEntity().Hook_AfterPlacement(x+1, y+1, tile.Type, 0, -1, 0);
    }

    private static void Deposit(TEStorageHeart heart, int type, int count)
    {
        var item = new Item(type, count);
        heart.TryDeposit(item, Main.LocalPlayer);
        if (!item.IsAir)
            throw new InvalidOperationException($"Magic Storage deposit left {item.stack} of item {type}.");
    }

    private static void Withdraw(TEStorageHeart heart, int type, int count)
    {
        Item item = heart.TryWithdraw(new Item(type, count), false, Main.LocalPlayer);
        if (item.type != type || item.stack != count)
            throw new InvalidOperationException($"Magic Storage withdrawal expected {type}x{count}, got {item.type}x{item.stack}.");
    }
}
