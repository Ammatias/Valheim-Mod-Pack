using System;
using System.Collections.Generic;
using Midgard.InventorySlotRestore;

public static class TransferCoreTests
{
    private sealed class Item
    {
        public readonly string Name;
        public readonly int Slot;
        public SlotPosition Position;
        public readonly bool Equipped;
        public readonly int Count;
        public Item(string name, int slot, int x, int y, bool equipped = false, int count = 1)
        { Name = name; Slot = slot; Position = new SlotPosition(x, y); Equipped = equipped; Count = count; }
    }

    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static int Move(List<Item> from, List<Item> to, int sourceHeight = 6)
    {
        return SlotTransferCore.Recover(from, to, sourceHeight, 8, 5,
            item => item.Slot, item => item.Position,
            (item, p) => item.Position = p, item => item.Count == 1);
    }
    public static void Main()
    {
        int passed = 0;
        var grave = new List<Item>();
        var bag = new List<Item>();
        for (int y = 0; y < 5; y++) for (int x = 0; x < 8; x++)
            bag.Add(new Item("ordinary", -1, x, y));
        var gear = new List<Item>();
        for (int slot = 0; slot < 5; slot++)
        { var item = new Item("gear" + slot, slot, slot, 5); gear.Add(item); grave.Add(item); }
        Item ordinary = new Item("left in grave", -1, 0, 0, false, 20);
        grave.Add(ordinary);
        Assert(Move(grave, bag) == 5, "Full normal inventory must still recover five equipment items");
        Assert(bag.Count == 45 && grave.Count == 1 && ReferenceEquals(grave[0], ordinary), "Item count conservation");
        foreach (Item item in gear)
        {
            Assert(bag.Contains(item) && !grave.Contains(item), "Original item reference must move exactly once");
            Assert(item.Position.X == item.Slot && item.Position.Y == 10 && !item.Equipped && item.Count == 1,
                "Position changes only; unequipped gear must not be automatically equipped");
        }
        Assert(Move(grave, bag) == 0, "Repeated recovery must be idempotent"); passed++;

        var blocked = new Item("blocked helmet", 0, 0, 5);
        var source = new List<Item> { blocked };
        Assert(Move(source, bag) == 0 && source.Contains(blocked) && blocked.Position.Y == 5,
            "Occupied equipment slot must preserve grave item"); passed++;

        var normalGear = new Item("ordinary row armor", 1, 1, 4);
        var wrongColumn = new Item("wrong column", 2, 1, 5);
        var wrongKind = new Item("not equipment", -1, 0, 5);
        var stacked = new Item("malformed stack", 3, 3, 5, false, 2);
        var wrongRows = new List<Item> { normalGear, wrongColumn, wrongKind, stacked };
        Assert(Move(wrongRows, new List<Item>()) == 0 && wrongRows.Count == 4,
            "Do not move ordinary bag armor, invalid columns/kinds or multi-item stacks"); passed++;

        var outdated = new Item("other grave size", 0, 0, 6);
        Assert(Move(new List<Item> { outdated }, new List<Item>(), 7) == 0,
            "Unexpected grave height must not misclassify a normal row"); passed++;

        var originalRow = new Item("original slot row", 4, 4, 10, true);
        var originalSource = new List<Item> { originalRow };
        var originalDest = new List<Item>();
        Assert(Move(originalSource, originalDest) == 1 && originalRow.Equipped && originalDest[0] == originalRow,
            "Support original equipment row without changing equipped flag"); passed++;

        var duplicate = new Item("duplicate source", 0, 0, 5);
        var duplicateSource = new List<Item> { duplicate, duplicate };
        Assert(Move(duplicateSource, new List<Item>()) == 0 && duplicateSource.Count == 2,
            "Refuse ambiguous duplicate source references");
        var sharedSource = new List<Item> { duplicate };
        var sharedDest = new List<Item> { duplicate };
        Assert(Move(sharedSource, sharedDest) == 0, "Never duplicate an object already in destination");
        Assert(Move(sharedSource, sharedSource) == 0, "Never transfer an inventory to itself"); passed++;

        var rollbackItem = new Item("rollback", 0, 0, 5);
        var rollbackSource = new List<Item> { rollbackItem };
        var rollbackDest = new List<Item>();
        bool threw = false;
        try
        {
            SlotTransferCore.Recover(rollbackSource, rollbackDest, 6, 8, 5, i => i.Slot, i => i.Position,
                (i, p) => { if (p.Y == 10) throw new InvalidOperationException("Injected position failure"); i.Position = p; },
                i => true);
        }
        catch (InvalidOperationException) { threw = true; }
        Assert(threw && rollbackSource.Count == 1 && rollbackDest.Count == 0 && rollbackItem.Position.Y == 5,
            "Roll back a failed transfer before ownership changes"); passed++;
        Console.WriteLine("PASS: " + passed + " equipment-transfer invariant scenarios.");
    }
}
