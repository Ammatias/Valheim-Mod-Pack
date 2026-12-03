// Test-only substitutes. Never compiled into the production plugin.
using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public class MonoBehaviour { public object Component; public T GetComponent<T>() where T : class { return Component as T; } }
    public static class Time { public static float unscaledTime; }
}
namespace BepInEx.Logging
{
    public class ManualLogSource
    {
        public readonly List<string> Messages = new List<string>();
        public void LogInfo(object s) { Messages.Add(s.ToString()); }
        public void LogWarning(object s) { Messages.Add(s.ToString()); }
        public void LogError(object s) { Messages.Add(s.ToString()); }
    }
}
namespace BepInEx
{
    public class BaseUnityPlugin : UnityEngine.MonoBehaviour { public BepInEx.Logging.ManualLogSource Logger = new BepInEx.Logging.ManualLogSource(); }
    public class BepInPlugin : Attribute { public BepInPlugin(string a, string b, string c) {} }
    public class BepInDependency : Attribute { public BepInDependency(string a, string b) {} }
}
namespace BepInEx.Bootstrap
{
    public class Info { public object Instance; }
    public static class Chainloader { public static Dictionary<string, Info> PluginInfos = new Dictionary<string, Info>(); }
}
namespace HarmonyLib
{
    public class Harmony { public Harmony(string id) {} public void Patch(System.Reflection.MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null) {} public void UnpatchSelf() {} }
    public class HarmonyMethod { public int priority; public HarmonyMethod(Type t, string s) {} }
    public static class Priority { public const int Last = 0; }
    public static class AccessTools
    { public static System.Reflection.MethodInfo Method(Type t, string s, Type[] p) { return t.GetMethod(s, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, p, null); } }
}
public struct Vector2i { public int x, y; public Vector2i(int a, int b) { x = a; y = b; } }
public class ItemDrop
{
    public class SharedData { public int m_maxStackSize = 1; }
    public class ItemData { public bool m_equipped; public Vector2i m_gridPos; public int m_stack = 1; public SharedData m_shared = new SharedData(); public int TestSlot; }
}
public class Inventory
{
    public readonly List<ItemDrop.ItemData> Items = new List<ItemDrop.ItemData>(); public int Height = 5; public int Notifications;
    public List<ItemDrop.ItemData> GetAllItems() { return Items; }
    public int GetHeight() { return Height; } public int GetWidth() { return 8; }
    public ItemDrop.ItemData GetItemAt(int x, int y) { return Items.Find(i => i.m_gridPos.x == x && i.m_gridPos.y == y); }
}
public class Humanoid : UnityEngine.MonoBehaviour {}
public class Player : Humanoid
{
    public static Player m_localPlayer;
    public Inventory Inventory = new Inventory(); public bool Dead; public bool Teleporting;
    public HashSet<ItemDrop.ItemData> ActuallyEquipped = new HashSet<ItemDrop.ItemData>();
    public Inventory GetInventory() { return Inventory; } public bool IsDead() { return Dead; } public bool IsTeleporting() { return Teleporting; }
    public bool IsItemEquiped(ItemDrop.ItemData item) { return ActuallyEquipped.Contains(item); }
    public bool EquipItem(ItemDrop.ItemData item, bool effects) { if (!Inventory.Items.Contains(item)) return false; ActuallyEquipped.Add(item); item.m_equipped = true; return true; }
}
public class Container : UnityEngine.MonoBehaviour { public Inventory Inventory = new Inventory(); public Inventory GetInventory() { return Inventory; } }
public class TombStone : UnityEngine.MonoBehaviour { public bool Owner; public bool IsOwner() { return Owner; } }
public class InventoryGui { public static InventoryGui instance; public static bool IsVisible() { return false; } }
