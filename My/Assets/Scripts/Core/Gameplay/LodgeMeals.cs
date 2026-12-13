using System;
using System.Collections.Generic;
using ShanHai.Core.Persistence;

namespace ShanHai.Core.Gameplay
{
    /// <summary>修缮后的驿亭提供三味家常膳。按菜名键保存剩余秒数，旧档默认空槽。</summary>
    public sealed class LodgeMeals
    {
        public static IReadOnlyList<FoodRecipe> Menu { get; } = Array.AsReadOnly(new[]
        {
            new FoodRecipe("jujube", "红枣粟粥", FoodCategory.HealthFocused, 32, 8, 2, 900),
            new FoodRecipe("tea", "翠竹清茶", FoodCategory.StaminaFocused, 8, 32, 1, 600),
            new FoodRecipe("lotus", "莲子羹", FoodCategory.Balanced, 18, 18, 2, 720)
        });

        private readonly FoodStatusManager _food = new FoodStatusManager();
        public float MaxHealth => _food.ComputeMaxHealth();
        public float MaxStamina => _food.ComputeMaxStamina();

        public LodgeMeals(EntityData record)
        {
            foreach (FoodRecipe recipe in Menu)
            {
                float time = record.GetFloat("meal."+recipe.Id);
                if (time > 0) _food.Restore(recipe,System.Math.Min(recipe.DurationSeconds,time));
            }
        }

        public float Remaining(int index)
        {
            var slots = _food.ActiveSlots;
            for (int i=0; i<slots.Count; i++)
                if (slots[i].Recipe.Id == Menu[index].Id) return slots[i].RemainingSeconds;
            return 0;
        }

        public bool TryServe(int index, bool insideRestoredLodge) =>
            insideRestoredLodge && index >= 0 && index < Menu.Count && _food.TryEat(Menu[index]);

        public void Tick(float seconds)
        {
            if (seconds > 0) _food.Tick(seconds);
        }

        public void Write(EntityData record)
        {
            for (int i=0; i<Menu.Count; i++) record.SetFloat("meal."+Menu[i].Id,Remaining(i));
        }
    }
}
