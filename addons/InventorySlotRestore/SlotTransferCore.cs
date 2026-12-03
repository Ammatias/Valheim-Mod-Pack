using System;
using System.Collections.Generic;

namespace Midgard.InventorySlotRestore
{
    public struct SlotPosition
    {
        public readonly int X;
        public readonly int Y;
        public SlotPosition(int x, int y) { X = x; Y = y; }
    }

    // Independent of Unity so item identity and conservation can be tested.
    public static class SlotTransferCore
    {
        public static int Recover<T>(List<T> source, List<T> destination,
            int sourceHeight, int destinationWidth, int destinationHeight,
            Func<T, int> equipmentSlot, Func<T, SlotPosition> position,
            Action<T, SlotPosition> setPosition, Func<T, bool> singleItem) where T : class
        {
            if (ReferenceEquals(source, destination) || destinationHeight < 1 || destinationHeight >= 10
                || sourceHeight < 1 || destinationWidth < 1) return 0;
            int moved = 0;
            foreach (T item in new List<T>(source))
            {
                if (item == null || !singleItem(item)) continue;
                int slot = equipmentSlot(item);
                if (slot < 0 || slot >= 5 || slot >= destinationWidth) continue;
                SlotPosition old = position(item);
                // Inventory Plus writes equipment to an extra, final grave row.
                // It can also still be in the original equipment row 10.
                if (old.X != slot || !(old.Y == 10 ||
                    (sourceHeight == destinationHeight + 1 && old.Y == sourceHeight - 1))) continue;
                int sourceIndex = UniqueIndex(source, item);
                if (sourceIndex < 0 || ContainsReference(destination, item)) continue;
                bool occupied = false;
                foreach (T existing in destination)
                {
                    if (existing == null) continue;
                    SlotPosition p = position(existing);
                    if (p.X == slot && p.Y == 10) { occupied = true; break; }
                }
                if (occupied) continue;

                // Same object moves between inventories, with no serialization,
                // cloning, stack changes, equipment changes, or extra capacity.
                source.RemoveAt(sourceIndex);
                bool added = false;
                try
                {
                    setPosition(item, new SlotPosition(slot, 10));
                    destination.Add(item);
                    added = true;
                }
                finally
                {
                    if (!added)
                    {
                        try { setPosition(item, old); }
                        finally { source.Insert(sourceIndex, item); }
                    }
                }
                moved++;
            }
            return moved;
        }

        private static bool ContainsReference<T>(List<T> items, T item) where T : class
        {
            foreach (T existing in items) if (ReferenceEquals(existing, item)) return true;
            return false;
        }

        private static int UniqueIndex<T>(List<T> items, T item) where T : class
        {
            int index = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (!ReferenceEquals(items[i], item)) continue;
                if (index >= 0) return -1;
                index = i;
            }
            return index;
        }
    }
}
