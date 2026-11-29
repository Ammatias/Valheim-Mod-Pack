using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

[assembly: AssemblyVersion("1.0.0.0")]

namespace Midgard.InventorySlotRestore
{
    [BepInPlugin("ammatias.midgard.inventoryslotrestore", "Midgard Inventory Slot Restore", "1.0.0")]
    [BepInDependency("inventoryplus.valheim", "1.0.0")]
    public sealed class SlotRestorePlugin : BaseUnityPlugin
    {
        private const string SupportedHash = "9b466401823cf8af769e03bcd13a31765b2034221f7b9ef0ce581963eaf5e290";
        private static ManualLogSource log;
        private static MethodInfo inSlot;
        private static MethodInfo reapply;
        private static bool restoring;
        private Harmony harmony;

        private void Awake()
        {
            log = Logger;
            try
            {
                var original = Chainloader.PluginInfos["inventoryplus.valheim"].Instance.GetType();
                using (var sha = SHA256.Create())
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(original.Assembly.Location))).Replace("-", "").ToLowerInvariant();
                    if (hash != SupportedHash)
                    {
                        Logger.LogWarning("Unsupported InventoryPlus.dll; slot restoration was not enabled.");
                        return;
                    }
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                inSlot = original.GetMethod("InSlot", flags, null, new[] { typeof(ItemDrop.ItemData) }, null);
                var equip = original.GetNestedType("Equip", BindingFlags.Public | BindingFlags.NonPublic);
                reapply = equip == null ? null : equip.GetMethod("Postfix", flags, null,
                    new[] { typeof(Humanoid), typeof(ItemDrop.ItemData), typeof(bool) }, null);
                if (inSlot == null || inSlot.ReturnType != typeof(bool) || reapply == null)
                {
                    Logger.LogWarning("Inventory Plus equipment API was not found; no patches were installed.");
                    return;
                }

                var spawn = AccessTools.Method(typeof(Player), "OnSpawned");
                var show = AccessTools.Method(typeof(InventoryGui), "Show");
                if (spawn == null || show == null)
                {
                    Logger.LogWarning("Player/UI lifecycle API was not found; no patches were installed.");
                    return;
                }

                harmony = new Harmony("ammatias.midgard.inventoryslotrestore");
                harmony.Patch(spawn, postfix: new HarmonyMethod(typeof(SlotRestorePlugin), nameof(AfterSpawn)) { priority = Priority.Last });
                harmony.Patch(show, postfix: new HarmonyMethod(typeof(SlotRestorePlugin), nameof(AfterInventoryShown)) { priority = Priority.Last });
                Logger.LogInfo("Equipment-slot restoration enabled for Inventory Plus 1.0.0.");
            }
            catch (Exception ex)
            {
                if (harmony != null) harmony.UnpatchSelf();
                Logger.LogError("Could not enable equipment-slot restoration: " + ex);
            }
        }

        private static void AfterSpawn(Player __instance)
        {
            Restore(__instance);
        }

        private static void AfterInventoryShown()
        {
            Restore(Player.m_localPlayer);
        }

        private static void Restore(Player player)
        {
            if (player == null || player != Player.m_localPlayer || restoring) return;
            var inventory = player.GetInventory();
            if (inventory == null || inSlot == null || reapply == null) return;

            restoring = true;
            try
            {
                int moved = 0;
                var items = new List<ItemDrop.ItemData>(inventory.GetAllItems());
                foreach (var item in items)
                {
                    if (item == null || !item.m_equipped || (bool)inSlot.Invoke(null, new object[] { item })) continue;
                    var before = item.m_gridPos;
                    // Reuse the original mod's placement and occupied-slot checks.
                    // Passing true re-applies placement only: it does not equip an item.
                    reapply.Invoke(null, new object[] { player, item, true });
                    if (before.x != item.m_gridPos.x || before.y != item.m_gridPos.y) moved++;
                }
                if (moved > 0) log.LogInfo("Restored " + moved + " already-equipped item(s) to equipment slots.");
            }
            catch (Exception ex)
            {
                log.LogError("Equipment-slot restoration failed: " + ex);
            }
            finally
            {
                restoring = false;
            }
        }

        private void OnDestroy()
        {
            if (harmony != null) harmony.UnpatchSelf();
        }
    }
}
