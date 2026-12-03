using System;
using System.Reflection;
using BepInEx.Logging;
using Midgard.InventorySlotRestore;

public static class ScopeTests
{
    private static readonly Type Plugin = typeof(SlotRestorePlugin);
    private static readonly BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Set(string name, object value) { Plugin.GetField(name, PrivateStatic).SetValue(null, value); }
    private static object Call(string name, params object[] args) { return Plugin.GetMethod(name, PrivateStatic).Invoke(null, args); }
    private static object Begin(Container container, bool granted)
    { object[] args = { container, granted, null }; Call("BeforeTakeAll", args); return args[2]; }
    private static void End(object state, Exception error = null)
    { Assert(ReferenceEquals(Call("AfterTakeAll", error, state), error), "Finalizer must preserve the original error"); }
    public static int Slot(ItemDrop.ItemData item) { return item.TestSlot; }
    public static bool InSlot(ItemDrop.ItemData item) { return item.TestSlot >= 0 && item.m_gridPos.x == item.TestSlot && item.m_gridPos.y == 10; }
    public static void Notify(Inventory inventory) { inventory.Notifications++; }
    public static void Place(Humanoid humanoid, ItemDrop.ItemData item, bool success)
    {
        Player player = (Player)humanoid;
        foreach (ItemDrop.ItemData i in player.Inventory.Items)
            if (!ReferenceEquals(i, item) && i.m_gridPos.x == item.TestSlot && i.m_gridPos.y == 10) return;
        if (success && item.TestSlot >= 0) item.m_gridPos = new Vector2i(item.TestSlot, 10);
    }
    private static Container Grave(bool owner)
    {
        var c = new Container { Component = new TombStone { Owner = owner } };
        c.Inventory.Height = 6;
        c.Inventory.Items.Add(new ItemDrop.ItemData { TestSlot = 0, m_gridPos = new Vector2i(0, 5) });
        return c;
    }
    public static void Main()
    {
        Set("log", new ManualLogSource());
        Set("inSlot", typeof(ScopeTests).GetMethod("InSlot"));
        Set("slot", typeof(ScopeTests).GetMethod("Slot"));
        Set("notify", typeof(ScopeTests).GetMethod("Notify"));
        Set("reapply", typeof(ScopeTests).GetMethod("Place"));
        Set("ownsGrave", typeof(TombStone).GetMethod("IsOwner"));
        int passed = 0;
        Player player = Player.m_localPlayer = new Player();
        Container own = Grave(true);
        object state = Begin(own, true);
        Assert(own.Inventory.Items.Count == 1 && player.Inventory.Items.Count == 0, "RPC prefix must not mutate before original ownership claim");
        Call("BeforeMoveAll", player.Inventory, own.Inventory, true);
        Assert(player.Inventory.Items.Count == 1 && own.Inventory.Items.Count == 0, "Granted owner grave must recover equipment");
        Assert(player.Inventory.Notifications == 1 && own.Inventory.Notifications == 1, "Both inventories must notify after consistent transfer");
        Assert(!player.Inventory.Items[0].m_equipped, "Recovery must not equip previously unequipped gear");
        Assert((bool)Call("BeforeEquipmentSlotClick", 0, new object[] { 0, 0 }), "Left click must retain original behavior");
        Assert(!(bool)Call("BeforeEquipmentSlotClick", 0, new object[] { 0, 1 }) && player.Inventory.Items[0].m_equipped,
            "An explicit right click must equip recovered gear in place");
        Assert((bool)Call("BeforeEquipmentSlotClick", 0, new object[] { 0, 1 }), "Equipped gear must retain original unequip behavior");
        player.ActuallyEquipped.Clear();
        End(state); passed++;

        foreach (int kind in new[] { 0, 1, 2 })
        {
            player.Inventory.Items.Clear();
            Container c = Grave(kind != 1);
            if (kind == 2) c.Component = null;
            state = Begin(c, kind != 0);
            Call("BeforeMoveAll", player.Inventory, c.Inventory, true);
            Assert(c.Inventory.Items.Count == 1 && player.Inventory.Items.Count == 0, "Denied, foreign and ordinary containers must not change");
            End(state); passed++;
        }

        own = Grave(true); state = Begin(own, true);
        Call("BeforeMoveAll", player.Inventory, own.Inventory, false);
        Assert(own.Inventory.Items.Count == 1, "Respect earlier patches canceling MoveAll");
        Call("BeforeMoveAll", new Inventory(), own.Inventory, true);
        Assert(own.Inventory.Items.Count == 1, "Never target a different destination inventory");
        Container other = Grave(true);
        Call("BeforeMoveAll", player.Inventory, other.Inventory, true);
        Assert(other.Inventory.Items.Count == 1, "Never intercept an unrelated source during the scope");
        End(state, new Exception("original RPC failure"));
        Call("BeforeMoveAll", player.Inventory, own.Inventory, true);
        Assert(own.Inventory.Items.Count == 1, "Finalizer must close scope even after RPC error"); passed++;

        state = Begin(own, true);
        object nested = Begin(new Container(), true);
        Call("BeforeMoveAll", player.Inventory, own.Inventory, true);
        Assert(own.Inventory.Items.Count == 1, "Nested unrelated RPC must suspend outer scope");
        End(nested);
        Call("BeforeMoveAll", player.Inventory, own.Inventory, true);
        Assert(own.Inventory.Items.Count == 0, "Nested finalizer must restore outer scope");
        End(state); passed++;

        var armor = player.Inventory.Items[0];
        armor.m_gridPos = new Vector2i(3, 2); armor.m_equipped = false;
        player.ActuallyEquipped.Add(armor);
        Call("AfterInventoryShown");
        Assert(armor.m_equipped && armor.m_gridPos.x == 0 && armor.m_gridPos.y == 10,
            "Repair actual equipped armor even when its saved equipped flag is false");
        player.Dead = true; armor.m_gridPos = new Vector2i(3, 2);
        Call("AfterInventoryShown");
        Assert(armor.m_gridPos.y == 2, "Do not restore during death processing"); passed++;
        Console.WriteLine("PASS: " + passed + " production-hook scenarios with test-only game adapters.");
    }
}
