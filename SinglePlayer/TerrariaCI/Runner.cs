using System;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.Social;

namespace TerrariaCI;

public sealed class TerrariaCI : Mod { }

public sealed class Runner : ModSystem
{
    private string root;
    private bool active, reload, started, done;
    private int ticks;

    private void Say(string msg) {
        File.AppendAllText(Path.Combine(root, "events.txt"), msg + Environment.NewLine);
        Mod.Logger.Info(msg);
    }
    private static void Require(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
    private void Fail(Exception error) {
        done = true;
        Say("FAIL " + error);
        Environment.Exit(8);
    }
    public override void PostSetupContent() {
        root = Environment.GetEnvironmentVariable("TML_CI_PROFILE");
        if (string.IsNullOrEmpty(root) || Main.dedServ) return;
        Require(Path.GetFullPath(Main.SavePath) == Path.GetFullPath(root) &&
            File.Exists(Path.Combine(root, ".disposable")), "Expected a disposable save directory.");
        reload = Environment.GetEnvironmentVariable("TML_CI_STAGE") == "reload";
        active = true;
        Require(Main.versionNumber == "v1.4.6.2" && typeof(Main).Assembly.GetName().Version == new Version(1,4,6,2),
            "Wrong Terraria client, expected 1.4.6.2.");
        Say("PASS runtime");
        var expected = File.ReadAllLines(Path.Combine(root,"expected.txt"));
        var actual = ModLoader.Mods.Select(m => m.Name).Except(new[]{"ModLoader", "TerrariaCI"}).OrderBy(s=>s).ToArray();
        Say("Loaded " + string.Join(", ", actual));
        Require(actual.SequenceEqual(expected.OrderBy(s=>s)), "Loaded mod set differs from expected.");
        Require(SocialAPI.Cloud == null, "Cloud must be disabled.");
        Say("PASS load");
    }

    public override void PostUpdateInput() {
        if (!active || done || started || !Main.gameMenu || Main.menuMode != 0) return;
        started = true;
        try {
            Main.autoPause = false;
            if (reload) {
                Enter();
                return;
            }
            Say("Creating local character and small world");
            var p = new Player { name = "LabPlayer", difficulty = 0 };
            PlayerFileData.CreateAndSave(p).SetAsActive();
            WorldGen.SetWorldSize(0);
            Main.GameMode = 0;
            Main.worldName = "LabWorld";
            Main.ActiveWorldFileData = WorldFile.CreateMetadata(Main.worldName, false, 0);
            Main.ActiveWorldFileData.SetSeed("179031");
            WorldGen.CreateNewWorld(afterGeneration: ok => Main.QueueMainThreadAction(() => {
                try {
                    Require(ok, "World generation failed.");
                    Say("PASS worldgen");
                    Enter();
                } catch (Exception ex) { Fail(ex); }
            }));
        } catch (Exception ex) { Fail(ex); }
    }

    private void Enter() {
        WorldGen.clearWorld();
        Main.LoadWorlds();
        Main.WorldList.Single(w => w.Name == "LabWorld" && !w.IsCloudSave).SetAsActive();
        Main.LoadPlayers();
        Main.PlayerList.Single(p => p.Name == "LabPlayer" && !p.IsCloudSave).SetAsActive();
        Say("Entering world");
        WorldGen.playWorld();
    }

    public override void PostUpdateEverything() {
        if (!started || done || Main.gameMenu || !Main.LocalPlayer.active || ++ticks < 120) return;
        done = true;
        try {
            Require(Main.netMode == NetmodeID.SinglePlayer && Main.worldName == "LabWorld" &&
                Main.LocalPlayer.name == "LabPlayer" && Main.maxTilesX == 4200 && Main.maxTilesY == 1200,
                "Unexpected world or player.");
            Say("PASS singleplayer");
            var inventory = Main.LocalPlayer.inventory;
            if (!reload) inventory[15] = new Item(ItemID.GoldBar, 17);
            else Require(inventory[15].type == ItemID.GoldBar && inventory[15].stack == 17, "Inventory did not persist.");
            var keys = Terraria.GameInput.PlayerInput.CurrentProfile.InputModes[Terraria.GameInput.InputMode.Keyboard].KeyStatus;
            Require(keys["OreExcavator/Excavate"].Count > 0 && keys["RecipeBrowser/ToggleRecipeBrowser"].Count > 0, "Unbound mod controls");
            if (!reload) {
                inventory[12] = new Item(ItemID.Wood, 10);
                Recipe.UpdateRecipeList();
                Recipe recipe = Main.recipe.Take(Recipe.numRecipes).First(x => x.createItem.type == ItemID.WorkBench);
                Terraria.GameContent.CraftingRequests.CraftItem(recipe);
                Require(inventory[12].IsAir && Main.mouseItem.type == ItemID.WorkBench &&
                    Main.mouseItem.stack == 1, "Crafting failed to exchange 10 wood for one work bench.");
                inventory[12] = Main.mouseItem;
                Main.mouseItem = new Item();
            } else Require(inventory[12].type == ItemID.WorkBench && inventory[12].stack == 1, "Crafted item lost.");
            Say("PASS crafting");
            GameplayCheck.Run(reload);
            Say("PASS gameplay");
            GameplayCheck.Check146();
            Say("PASS compatibility");
            BrowserCheck.Run(reload);
            Say("PASS browser");
            StorageCheck.Run(reload);
            Say(reload ? "PASS persistence" : "PASS deposit");
            WorldGen.SaveAndQuit(() => {
                Say("PASS save");
                Main.instance.Exit();
            });
        } catch (Exception ex) { Fail(ex); }
    }
}
