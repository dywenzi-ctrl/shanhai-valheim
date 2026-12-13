using System;
using System.Collections.Generic;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;

namespace ShanHai.Core.Gameplay
{
    public enum LodgeStage { Screens, Pond, Lamps, Home }

    /// <summary>归巢驿的修缮进度和仓储随世界实体持久化，旧存档从首段开始。</summary>
    public sealed class JingweiLodge
    {
        private static readonly ItemAmount[][] Repairs =
        {
            new[] { new ItemAmount(ItemId.Plank, 4), new ItemAmount(ItemId.Bamboo, 4) },
            new[] { new ItemAmount(ItemId.Stone, 8) },
            new[] { new ItemAmount(ItemId.Bamboo, 4), new ItemAmount(ItemId.Timber, 2) }
        };

        private readonly EntityData _record;
        public LodgeStage Stage => (LodgeStage)_record.GetInt("lodge.stage");
        public bool Complete => Stage == LodgeStage.Home;
        public IReadOnlyList<ItemAmount> Cost => Complete ? Array.Empty<ItemAmount>() : Repairs[(int)Stage];
        public float RestSeconds { get; private set; }

        public JingweiLodge(EntityData record)
        {
            _record = record;
            RestSeconds = record.GetFloat("lodge.rest");
        }

        public bool TryRepair(Backpack pack, bool atLodge, bool hasBench)
        {
            if (Complete || !atLodge || !hasBench || !pack.TryExchange(Cost)) return false;
            _record.SetInt("lodge.stage", (int)Stage + 1);
            if (Complete) Rest();
            return true;
        }

        public void Rest()
        {
            if (Complete) RestSeconds = CombatRules.ComputeRestedDurationSeconds(3);
        }

        public void Tick(float seconds) => RestSeconds = System.Math.Max(0f, RestSeconds - seconds);

        public void WriteTime() => _record.SetFloat("lodge.rest", RestSeconds);

        private static string StockKey(ItemId item) => $"lodge.stock.{(int)item}";
        public int Stored(ItemId item) => _record.GetInt(StockKey(item));

        public int Deposit(Backpack pack, ItemId item)
        {
            int quantity = System.Math.Min(pack.Count(item), Backpack.StackLimit(item));
            int stock = Stored(item);
            if (!Complete || quantity <= 0 || stock > int.MaxValue - quantity) return 0;
            if (!pack.TryExchange(new[] { new ItemAmount(item, quantity) })) return 0;
            _record.SetInt(StockKey(item), stock + quantity);
            return quantity;
        }

        public int Withdraw(Backpack pack, ItemId item)
        {
            if (!Complete) return 0;
            int stock = Stored(item);
            int quantity = pack.AddUpTo(new ItemAmount(item, System.Math.Min(stock, Backpack.StackLimit(item))));
            if (quantity > 0) _record.SetInt(StockKey(item), stock - quantity);
            return quantity;
        }
    }
}
