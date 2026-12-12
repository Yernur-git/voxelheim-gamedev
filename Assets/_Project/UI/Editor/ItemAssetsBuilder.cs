using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Items;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Creates or updates the canonical item definitions (8 base items + 3 stage-6 rewards) and the item catalog.
    /// Batch: -executeMethod Voxelheim.UI.EditorTools.ItemAssetsBuilder.BuildFromExistingSprites
    /// </summary>
    public static class ItemAssetsBuilder
    {
        public const string DataFolder = "Assets/_Project/Items/Data";
        public const string CatalogPath = DataFolder + "/ItemCatalog.asset";

        private struct Row
        {
            public string Id, Asset, Name, Icon;
            public ItemCategory Category;
            public int MaxStack, Buy, Sell;
            public float Damage, Range, Cooldown, Hp, Mp;
            public DamageType Type;
        }

        // Starting balance (tune here, then re-run the builder). Sell < buy everywhere.
        private static readonly Row[] Rows =
        {
            new Row { Id = "item.wood", Asset = "Item_Wood", Name = "Wood", Icon = "ui_icon_wood", Category = ItemCategory.Resource, MaxStack = 50, Sell = 2 },
            new Row { Id = "item.stone", Asset = "Item_Stone", Name = "Stone", Icon = "ui_icon_stone", Category = ItemCategory.Resource, MaxStack = 50, Sell = 2 },
            new Row { Id = "item.iron_ore", Asset = "Item_IronOre", Name = "Iron ore", Icon = "ui_icon_iron_ore", Category = ItemCategory.Resource, MaxStack = 30, Sell = 6 },
            // Sword: balanced physical. Axe: slower, stronger. Staff: magic, ranged.
            new Row { Id = "item.sword", Asset = "Item_Sword", Name = "Sword", Icon = "ui_icon_sword", Category = ItemCategory.Weapon, MaxStack = 1, Buy = 60, Sell = 25, Damage = 12f, Type = DamageType.Physical, Range = 2.0f, Cooldown = 0.6f },
            new Row { Id = "item.axe", Asset = "Item_Axe", Name = "Axe", Icon = "ui_icon_axe", Category = ItemCategory.Weapon, MaxStack = 1, Buy = 90, Sell = 35, Damage = 20f, Type = DamageType.Physical, Range = 2.2f, Cooldown = 1.1f },
            new Row { Id = "item.staff", Asset = "Item_Staff", Name = "Magic staff", Icon = "ui_icon_staff", Category = ItemCategory.Weapon, MaxStack = 1, Buy = 110, Sell = 45, Damage = 14f, Type = DamageType.Magic, Range = 12f, Cooldown = 0.9f },
            new Row { Id = "item.potion_health", Asset = "Item_PotionHealth", Name = "Health potion", Icon = "ui_icon_potion_health", Category = ItemCategory.Consumable, MaxStack = 10, Buy = 15, Sell = 5, Hp = 40f },
            new Row { Id = "item.potion_mana", Asset = "Item_PotionMana", Name = "Mana potion", Icon = "ui_icon_potion_mana", Category = ItemCategory.Consumable, MaxStack = 10, Buy = 15, Sell = 5, Mp = 40f },
            // Stage 6 rewards (Docs/STORY_AND_CONTENT.md): never sold by the vendor (Buy = 0), can be sold back.
            // Knight's Blade (Iron Order): the sword's reach, heavier hits. Hunter's Axe (Wildborn): faster than the axe.
            // Rune Staff (floor 2): the staff's range, a little stronger.
            new Row { Id = "item.knight_sword", Asset = "Item_KnightSword", Name = "Knight's Blade", Icon = "ui_icon_knight_sword", Category = ItemCategory.Weapon, MaxStack = 1, Sell = 30, Damage = 16f, Type = DamageType.Physical, Range = 2.0f, Cooldown = 0.6f },
            new Row { Id = "item.hunter_axe", Asset = "Item_HunterAxe", Name = "Hunter's Axe", Icon = "ui_icon_hunter_axe", Category = ItemCategory.Weapon, MaxStack = 1, Sell = 30, Damage = 26f, Type = DamageType.Physical, Range = 2.2f, Cooldown = 1.0f },
            new Row { Id = "item.rune_staff", Asset = "Item_RuneStaff", Name = "Rune Staff", Icon = "ui_icon_rune_staff", Category = ItemCategory.Weapon, MaxStack = 1, Sell = 40, Damage = 20f, Type = DamageType.Magic, Range = 12f, Cooldown = 0.9f },
        };

        /// <summary>All item IDs the builder creates, in catalog order.</summary>
        public static IEnumerable<string> ItemIds
        {
            get
            {
                foreach (var row in Rows) yield return row.Id;
            }
        }

        /// <summary>
        /// Builds the items with the sprites already on disk (no sprite is regenerated; run
        /// <see cref="UIArtGenerator.GenerateAll"/> first for new icons).
        /// </summary>
        [MenuItem("Voxelheim/UI/Stage 6/Build item assets")]
        public static void BuildFromExistingSprites()
        {
            var sprites = new Dictionary<string, Sprite>();
            foreach (var row in Rows)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UIArtGenerator.SpriteFolder}/{row.Icon}.png");
                if (sprite != null) sprites[row.Icon] = sprite;
                else Debug.LogWarning($"[UI build] ITEMS missing icon {row.Icon} for {row.Id}");
            }

            Build(sprites);
        }

        public static ItemCatalog Build(IReadOnlyDictionary<string, Sprite> sprites)
        {
            Directory.CreateDirectory(DataFolder);
            var definitions = new List<ItemDefinition>();

            foreach (var row in Rows)
            {
                var path = $"{DataFolder}/{row.Asset}.asset";
                var definition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                if (definition == null)
                {
                    definition = ScriptableObject.CreateInstance<ItemDefinition>();
                    AssetDatabase.CreateAsset(definition, path);
                }

                var so = new SerializedObject(definition);
                Set(so, "id").stringValue = row.Id;
                Set(so, "category").enumValueIndex = (int)row.Category;
                Set(so, "maxStack").intValue = row.MaxStack;
                Set(so, "buyPrice").intValue = row.Buy;
                Set(so, "sellPrice").intValue = row.Sell;
                Set(so, "nameKey").stringValue = string.Empty;
                Set(so, "descriptionKey").stringValue = string.Empty;
                Set(so, "defaultName").stringValue = row.Name;
                Set(so, "icon").objectReferenceValue = sprites != null && sprites.TryGetValue(row.Icon, out var icon) ? icon : null;
                Set(so, "baseDamage").floatValue = row.Damage;
                Set(so, "damageType").enumValueIndex = (int)row.Type;
                Set(so, "range").floatValue = row.Category == ItemCategory.Weapon ? row.Range : 0f;
                Set(so, "cooldown").floatValue = row.Category == ItemCategory.Weapon ? row.Cooldown : 0f;
                Set(so, "restoreHealth").floatValue = row.Hp;
                Set(so, "restoreMana").floatValue = row.Mp;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(definition);

                if (!definition.HasValidId) throw new InvalidOperationException($"Item {row.Asset} has invalid id {definition.Id}");
                definitions.Add(definition);
            }

            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ItemCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            var catalogSo = new SerializedObject(catalog);
            var list = Set(catalogSo, "items");
            list.arraySize = definitions.Count;
            for (var i = 0; i < definitions.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            catalogSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            Debug.Log($"[UI build] ITEMS {definitions.Count} definitions, catalog {CatalogPath}");
            return catalog;
        }

        private static SerializedProperty Set(SerializedObject so, string name)
        {
            var property = so.FindProperty(name);
            if (property == null) throw new InvalidOperationException($"Property '{name}' not found on {so.targetObject.GetType().Name}");
            return property;
        }
    }
}
