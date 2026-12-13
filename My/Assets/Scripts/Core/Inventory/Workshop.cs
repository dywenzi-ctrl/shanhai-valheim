using System;
using System.Collections.Generic;

namespace ShanHai.Core.Inventory
{
    public sealed class WorkshopRecipe
    {
        public readonly ItemId Discovery;
        public readonly int Level;
        public readonly ItemAmount Output;
        public readonly IReadOnlyList<ItemAmount> Costs;

        public WorkshopRecipe(ItemId discovery, int level, ItemAmount output, params ItemAmount[] costs)
        {
            Discovery = discovery;
            Level = level;
            Output = output;
            Costs = Array.AsReadOnly(costs);
        }

        public bool TryCraft(Backpack backpack, int level, bool discovered) =>
            discovered && level >= Level && backpack.TryExchange(Costs, Output);
    }

    public static class Workshop
    {
        public static IReadOnlyList<WorkshopRecipe> Recipes { get; } = Array.AsReadOnly(new[]
        {
            new WorkshopRecipe(ItemId.Timber, 1, new ItemAmount(ItemId.Plank, 4), new ItemAmount(ItemId.Timber, 2)),
            new WorkshopRecipe(ItemId.IronOre, 2, new ItemAmount(ItemId.IronFitting, 2),
                new ItemAmount(ItemId.IronOre, 2), new ItemAmount(ItemId.Stone, 1))
        });

        public static IReadOnlyList<ItemAmount> UpgradeCost { get; } = Array.AsReadOnly(new[]
        {
            new ItemAmount(ItemId.Plank, 4), new ItemAmount(ItemId.Stone, 3)
        });
    }
}
