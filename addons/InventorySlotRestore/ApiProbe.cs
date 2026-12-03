using System;
using System.IO;
using System.Reflection;

public static class ApiProbe
{
    public static void Main(string[] args)
    {
        string server = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string folder in new[] { server + "/BepInEx/core", server + "/valheim_server_Data/Managed", Path.GetDirectoryName(args[1]) })
            { string path = Path.Combine(folder, name); if (File.Exists(path)) return Assembly.LoadFrom(path); }
            return null;
        };
        Assembly game = Assembly.LoadFrom(server + "/valheim_server_Data/Managed/assembly_valheim.dll");
        Assembly original = Assembly.LoadFrom(server + "/BepInEx/plugins/InventoryPlus/InventoryPlus.dll");
        Assembly plugin = Assembly.LoadFrom(args[1]);
        Type item = game.GetType("ItemDrop+ItemData", true);
        Type inventory = game.GetType("Inventory", true);
        Type player = game.GetType("Player", true);
        Type humanoid = game.GetType("Humanoid", true);
        Type container = game.GetType("Container", true);
        Check(original.GetType("InventoryPlus", true), "InSlot", typeof(bool), item);
        Check(original.GetType("InventoryPlus", true), "Slot", typeof(int), item);
        Check(original.GetType("InventoryPlus", true), "Notify", typeof(void), inventory);
        Check(original.GetType("InventoryPlus+Equip", true), "Postfix", typeof(void), humanoid, item, typeof(bool));
        MethodInfo click = original.GetType("InventoryPlus", true).GetMethod("ClickEquipmentSlot",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        if (click == null || click.ReturnType != typeof(void) || click.GetParameters().Length != 2
            || click.GetParameters()[0].ParameterType != typeof(int)) throw new Exception("Equipment click API mismatch");
        Console.WriteLine("API InventoryPlus." + click);
        Check(player, "OnSpawned", typeof(void), typeof(bool));
        Check(humanoid, "IsItemEquiped", typeof(bool), item);
        Check(game.GetType("InventoryGui", true), "Show", typeof(void), container, typeof(int));
        Check(inventory, "Changed", typeof(void), typeof(bool), typeof(bool));
        Check(inventory, "MoveAll", typeof(void), inventory);
        Check(container, "RPC_TakeAllResponse", typeof(void), typeof(long), typeof(bool));
        Check(game.GetType("TombStone", true), "IsOwner", typeof(bool));
        if (plugin.GetName().Version.ToString() != "1.1.0.0") throw new Exception("Wrong plugin version");
        Type p = plugin.GetType("Midgard.InventorySlotRestore.SlotRestorePlugin", true);
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo before = p.GetMethod("BeforeTakeAll", flags);
        MethodInfo after = p.GetMethod("AfterTakeAll", flags);
        ParameterInfo[] bp = before.GetParameters();
        if (bp[1].Name != "__1" || bp[1].ParameterType != typeof(bool) || !bp[2].ParameterType.IsByRef
            || bp[2].ParameterType.GetElementType() != after.GetParameters()[1].ParameterType)
            throw new Exception("RPC argument/state binding mismatch");
        MethodInfo move = p.GetMethod("BeforeMoveAll", flags);
        if (move.GetParameters()[2].Name != "__runOriginal" || move.GetParameters()[2].ParameterType != typeof(bool))
            throw new Exception("MoveAll cancellation binding mismatch");
        Console.WriteLine("PASS: real Inventory Plus/game APIs and RPC argument/state bindings.");
    }
    private static void Check(Type t, string name, Type result, params Type[] parameters)
    {
        MethodInfo m = t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance,
            null, parameters, null);
        if (m == null || m.ReturnType != result) throw new Exception("Missing or incompatible API: " + t.FullName + "." + name);
        Console.WriteLine("API " + t.FullName + "." + m);
    }
}
