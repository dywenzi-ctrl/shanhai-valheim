using System;
using System.Collections.Generic;

namespace ShanHai.Core.Inventory
{
    // 数值与存档键绑定，新增物品时保留既有编号。
    public enum ItemId { Bamboo = 1, Timber, Stone, CopperOre, Plank, IronFitting, IronOre }

    public readonly struct ItemAmount
    {
        public readonly ItemId Item;
        public readonly int Count;

        public ItemAmount(ItemId item, int count)
        {
            Item = item;
            Count = count;
        }
    }

    public sealed class Backpack
    {
        public static IReadOnlyList<ItemId> Items { get; } =
            Array.AsReadOnly((ItemId[])Enum.GetValues(typeof(ItemId)));

        private readonly int[] _counts = new int[Items.Count + 1];
        public int SlotLimit { get; }
        public int WeightLimit { get; private set; }
        private int _mountainBonus;

        public void UnlockCarryingBonus()
        {
            if (_mountainBonus!=0) return;
            _mountainBonus=30;
            WeightLimit+=_mountainBonus;
        }
        public int Weight { get; private set; }
        public int UsedSlots { get; private set; }

        public Backpack(int slots = 12, int weight = 100)
        {
            if (slots < 1) throw new ArgumentOutOfRangeException(nameof(slots));
            if (weight < 1) throw new ArgumentOutOfRangeException(nameof(weight));
            SlotLimit = slots;
            WeightLimit = weight;
        }

        public int Count(ItemId item) => _counts[Index(item)];
        public static int StackLimit(ItemId item) => item == ItemId.CopperOre || item == ItemId.IronOre ? 10 : 20;

        public static int UnitWeight(ItemId item) => item switch
        {
            ItemId.Stone => 3,
            ItemId.CopperOre => 4,
            ItemId.IronOre => 4,
            ItemId.Timber => 2,
            ItemId.IronFitting => 2,
            _ => 1
        };

        public static string Name(ItemId item) => item switch
        {
            ItemId.Bamboo => "楠竹",
            ItemId.Timber => "松木",
            ItemId.Stone => "青石",
            ItemId.CopperOre => "铜矿",
            ItemId.Plank => "木板",
            ItemId.IronFitting => "玄铁榫件",
            ItemId.IronOre => "玄铁矿",
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        public bool CanAfford(ItemAmount cost) => Count(cost.Item) >= cost.Count;

        public int AddUpTo(ItemAmount amount)
        {
            int index = Index(amount.Item);
            int stack = StackLimit(amount.Item);
            int freeInStack = (stack - _counts[index] % stack) % stack;
            long space = (long)(SlotLimit - UsedSlots) * stack + freeInStack;
            int added = (int)System.Math.Min(space,
                System.Math.Min(amount.Count, (WeightLimit - Weight) / UnitWeight(amount.Item)));
            if (added > 0) TryExchange(Array.Empty<ItemAmount>(), new ItemAmount(amount.Item, added));
            return System.Math.Max(0, added);
        }

        /// <summary>先扣除全部材料，再按最终重量和堆叠槽位核验，失败时保留原背包。</summary>
        public bool TryExchange(IReadOnlyList<ItemAmount> costs, ItemAmount? output = null)
        {
            var next = (int[])_counts.Clone();
            foreach (ItemAmount cost in costs)
            {
                int index = Index(cost.Item);
                if (cost.Count <= 0 || next[index] < cost.Count) return false;
                next[index] -= cost.Count;
            }

            if (output.HasValue)
            {
                ItemAmount gain = output.Value;
                int index = Index(gain.Item);
                if (gain.Count <= 0 || gain.Count > int.MaxValue - next[index]) return false;
                next[index] += gain.Count;
            }

            long weight = 0;
            long slots = 0;
            foreach (ItemId item in Items)
            {
                int count = next[Index(item)];
                weight += (long)count * UnitWeight(item);
                slots += ((long)count + StackLimit(item) - 1) / StackLimit(item);
            }
            if (weight > WeightLimit || slots > SlotLimit) return false;

            Array.Copy(next, _counts, next.Length);
            Weight = (int)weight;
            UsedSlots = (int)slots;
            return true;
        }

        private static int Index(ItemId item)
        {
            int index = (int)item;
            if (index < 1 || index > Items.Count) throw new ArgumentOutOfRangeException(nameof(item));
            return index;
        }
    }
}
