using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[assembly: AssemblyVersion("1.1.0.0")]

namespace Midgard.InventorySlotRestore
{
    [BepInPlugin("ammatias.midgard.inventoryslotrestore", "Midgard Inventory Slot Restore", "1.1.0")]
    [BepInDependency("inventoryplus.valheim", "1.0.0")]
    public sealed class SlotRestorePlugin : BaseUnityPlugin
    {
        private const string SupportedHash = "9b466401823cf8af769e03bcd13a31765b2034221f7b9ef0ce581963eaf5e290";
        private static ManualLogSource log;
        private static MethodInfo inSlot;
        private static MethodInfo slot;
        private static MethodInfo reapply;
        private static MethodInfo notify;
        private static MethodInfo ownsGrave;
        private static bool restoring;
        private static bool pending;
        private static GraveContext graveContext;
        private Harmony harmony;
        private float nextCheck;

        private sealed class GraveContext
        {
            public readonly Container Container;
            public readonly Player Player;
            public readonly Inventory Source;
            public GraveContext(Container container, Player player, Inventory source)
            { Container = container; Player = player; Source = source; }
        }

        private void Awake()
        {
            log = Logger;
            try
            {
                Type original = Chainloader.PluginInfos["inventoryplus.valheim"].Instance.GetType();
                using (SHA256 sha = SHA256.Create())
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(original.Assembly.Location)))
                        .Replace("-", "").ToLowerInvariant();
                    if (hash != SupportedHash)
                    {
                        Logger.LogWarning("Unsupported InventoryPlus.dll; slot restoration was not enabled.");
                        return;
                    }
                }
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                inSlot = original.GetMethod("InSlot", flags, null, new[] { typeof(ItemDrop.ItemData) }, null);
                slot = original.GetMethod("Slot", flags, null, new[] { typeof(ItemDrop.ItemData) }, null);
                notify = original.GetMethod("Notify", flags, null, new[] { typeof(Inventory) }, null);
                Type equip = original.GetNestedType("Equip", BindingFlags.Public | BindingFlags.NonPublic);
                reapply = equip == null ? null : equip.GetMethod("Postfix", flags, null,
                    new[] { typeof(Humanoid), typeof(ItemDrop.ItemData), typeof(bool) }, null);
                ownsGrave = AccessTools.Method(typeof(TombStone), "IsOwner", Type.EmptyTypes);
                MethodInfo spawn = AccessTools.Method(typeof(Player), "OnSpawned", new[] { typeof(bool) });
                MethodInfo show = AccessTools.Method(typeof(InventoryGui), "Show", new[] { typeof(Container), typeof(int) });
                MethodInfo changed = AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) });
                MethodInfo takeAll = AccessTools.Method(typeof(Container), "RPC_TakeAllResponse", new[] { typeof(long), typeof(bool) });
                MethodInfo moveAll = AccessTools.Method(typeof(Inventory), "MoveAll", new[] { typeof(Inventory) });
                MethodInfo click = original.GetMethod("ClickEquipmentSlot", flags);
                if (inSlot == null || inSlot.ReturnType != typeof(bool) || slot == null || slot.ReturnType != typeof(int)
                    || notify == null || reapply == null || ownsGrave == null || ownsGrave.ReturnType != typeof(bool)
                    || spawn == null || show == null || changed == null || takeAll == null || moveAll == null
                    || click == null || click.GetParameters().Length != 2 || click.GetParameters()[0].ParameterType != typeof(int))
                {
                    Logger.LogWarning("Equipment/transfer API was not found; no patches were installed.");
                    return;
                }
                harmony = new Harmony("ammatias.midgard.inventoryslotrestore");
                harmony.Patch(spawn, postfix: Patch(nameof(AfterSpawn)));
                harmony.Patch(show, postfix: Patch(nameof(AfterInventoryShown)));
                harmony.Patch(changed, postfix: Patch(nameof(AfterInventoryChanged)));
                harmony.Patch(takeAll, prefix: Patch(nameof(BeforeTakeAll)), finalizer: Patch(nameof(AfterTakeAll)));
                harmony.Patch(moveAll, prefix: Patch(nameof(BeforeMoveAll)));
                harmony.Patch(click, prefix: Patch(nameof(BeforeEquipmentSlotClick)));
                pending = true;
                Logger.LogInfo("Equipment-slot restoration and owner-tombstone recovery enabled for Inventory Plus 1.0.0.");
            }
            catch (Exception ex)
            {
                if (harmony != null) harmony.UnpatchSelf();
                Logger.LogError("Could not enable equipment-slot restoration: " + ex);
            }
        }

        private static HarmonyMethod Patch(string method)
        { return new HarmonyMethod(typeof(SlotRestorePlugin), method) { priority = Priority.Last }; }

        private void LateUpdate()
        {
            if (harmony == null || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.25f;
            if (pending || (InventoryGui.instance != null && InventoryGui.IsVisible())) Restore(Player.m_localPlayer);
        }

        private static void AfterSpawn(Player __instance) { pending = true; Restore(__instance); }
        private static void AfterInventoryShown() { pending = true; Restore(Player.m_localPlayer); }
        private static void AfterInventoryChanged(Inventory __instance)
        {
            Player player = Player.m_localPlayer;
            if (!restoring && player != null && ReferenceEquals(__instance, player.GetInventory())) pending = true;
        }

        private static void Restore(Player player)
        {
            if (player == null || player != Player.m_localPlayer || player.IsDead() || player.IsTeleporting() || restoring) return;
            Inventory inventory = player.GetInventory();
            if (inventory == null || inSlot == null || reapply == null) return;
            restoring = true;
            pending = false;
            try
            {
                int moved = 0;
                int repaired = 0;
                foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(inventory.GetAllItems()))
                {
                    if (item == null) continue;
                    bool actuallyEquipped = player.IsItemEquiped(item);
                    if (!actuallyEquipped && !item.m_equipped) continue;
                    if (actuallyEquipped && !item.m_equipped) { item.m_equipped = true; repaired++; }
                    if ((bool)inSlot.Invoke(null, new object[] { item })) continue;
                    Vector2i before = item.m_gridPos;
                    reapply.Invoke(null, new object[] { player, item, true });
                    if (before.x != item.m_gridPos.x || before.y != item.m_gridPos.y) moved++;
                }
                if (repaired > 0) Notify(inventory);
                if (moved > 0 || repaired > 0)
                    log.LogInfo("Restored " + moved + " already-equipped item(s) to equipment slots; synchronized " + repaired + " equipped flag(s).");
            }
            catch (Exception ex) { log.LogError("Equipment-slot restoration failed: " + ex); }
            finally { restoring = false; }
        }

        // Establish context only for a server-granted take-all from our own grave.
        // No inventory writes happen until the original RPC claims ownership.
        private static void BeforeTakeAll(Container __instance, bool __1, ref GraveContext __state)
        {
            __state = graveContext;
            graveContext = null;
            try
            {
                Player player = Player.m_localPlayer;
                if (!__1 || player == null || player.IsDead()) return;
                TombStone grave = __instance.GetComponent<TombStone>();
                if (grave == null || !(bool)ownsGrave.Invoke(grave, null)) return;
                Inventory source = __instance.GetInventory();
                if (source != null && !ReferenceEquals(source, player.GetInventory()))
                    graveContext = new GraveContext(__instance, player, source);
            }
            catch (Exception ex) { log.LogWarning("Could not establish tombstone recovery scope: " + ex); }
        }

        private static Exception AfterTakeAll(Exception __exception, GraveContext __state)
        {
            graveContext = __state;
            pending = true;
            return __exception;
        }

        private static void BeforeMoveAll(Inventory __instance, Inventory __0, bool __runOriginal)
        {
            GraveContext context = graveContext;
            if (!__runOriginal || context == null || restoring || context.Player != Player.m_localPlayer
                || !ReferenceEquals(__instance, context.Player.GetInventory())
                || !ReferenceEquals(__0, context.Source) || context.Container == null
                || !ReferenceEquals(__0, context.Container.GetInventory())) return;
            Restore(context.Player);
            restoring = true;
            try
            {
                int moved = SlotTransferCore.Recover(__0.GetAllItems(), __instance.GetAllItems(),
                    __0.GetHeight(), __instance.GetWidth(), __instance.GetHeight(),
                    item => (int)slot.Invoke(null, new object[] { item }),
                    item => new SlotPosition(item.m_gridPos.x, item.m_gridPos.y),
                    (item, p) => item.m_gridPos = new Vector2i(p.X, p.Y),
                    item => item.m_stack == 1 && item.m_shared.m_maxStackSize == 1);
                if (moved > 0)
                {
                    // Both lists are consistent before their normal change/save callbacks.
                    Notify(__0);
                    Notify(__instance);
                    log.LogInfo("Returned " + moved + " tombstone equipment item(s) to equipment slots.");
                }
            }
            catch (Exception ex) { log.LogError("Tombstone equipment recovery failed: " + ex); }
            finally { restoring = false; pending = true; }
        }

        private static void Notify(Inventory inventory) { notify.Invoke(null, new object[] { inventory }); }

        // A recovered, unequipped item can be in row 10 while normal cells are
        // full. The original handler only tries to move it back into the bag.
        // An explicit right click equips it in place instead; no auto-equip.
        private static bool BeforeEquipmentSlotClick(int __0, object[] __args)
        {
            if (__0 < 0 || __0 >= 5 || __args == null || __args.Length != 2 || Convert.ToInt32(__args[1]) != 1) return true;
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.IsTeleporting()) return true;
            Inventory inventory = player.GetInventory();
            ItemDrop.ItemData item = inventory.GetItemAt(__0, 10);
            if (item == null || item.m_equipped || player.IsItemEquiped(item)
                || (int)slot.Invoke(null, new object[] { item }) != __0) return true;
            if (player.EquipItem(item, true)) Notify(inventory);
            pending = true;
            return false;
        }

        private void OnDestroy()
        {
            if (harmony != null) harmony.UnpatchSelf();
            graveContext = null;
        }
    }
}
