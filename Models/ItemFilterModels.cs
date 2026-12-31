namespace StashUtility.Models
{
    using System;
    using System.Collections.Generic;

    public class ItemModTier
    {
        public int Tier { get; set; }
        public int Level { get; set; }
        public string Name { get; set; } = string.Empty;
        public string RangeText { get; set; } = string.Empty;
        public List<string> GameModIds { get; set; } = new();
    }

    public class ItemModGroup
    {
        public string Id { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Affix { get; set; } = "Prefix";
        public string Source { get; set; } = "Base";
        public string SourceTag { get; set; } = string.Empty;
        public string Family { get; set; } = string.Empty;
        public string Template { get; set; } = string.Empty;
        public List<ItemModTier> Tiers { get; set; } = new();
    }

    public class ItemFilterProfileGroup
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "Default";
        public bool Enabled { get; set; } = true;
        public int MinMatchingMods { get; set; } = 2;
        public bool FilterGreat { get; set; } = false;
        public int MinGreatMatchingMods { get; set; } = 3;
        public Dictionary<string, int> ModRules { get; set; } = new();
    }

    public class ItemCategoryFilterSettings
    {
        public bool Enabled { get; set; } = false;
        public bool AllowMagic { get; set; } = false;
        public bool AllowRare { get; set; } = true;
        public int DefaultMinTier { get; set; } = 3;
        public List<ItemFilterProfileGroup> Profiles { get; set; } = new();

        // Legacy fields preserved for backwards-compatible migration
        public int MinMatchingMods { get; set; } = 2;
        public bool FilterGreat { get; set; } = false;
        public int MinGreatMatchingMods { get; set; } = 3;
        public Dictionary<string, int> ModRules { get; set; } = new();
    }
}
