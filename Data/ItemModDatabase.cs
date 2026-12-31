namespace StashUtility.Data
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Newtonsoft.Json;
    using StashUtility.Models;

    public static class ItemModDatabase
    {
        public static readonly string[] JewelryCategories = new[]
        {
            "Rings",
            "Amulets",
            "Belts"
        };

        public static readonly string[] RelicCategories = new[]
        {
            "Amphora Relic",
            "Vase Relic",
            "Seal Relic",
            "Tapestry Relic"
        };

        public static readonly string[] AllCategories = new[]
        {
            "Rings",
            "Amulets",
            "Belts",
            "Amphora Relic",
            "Vase Relic",
            "Seal Relic",
            "Tapestry Relic"
        };

        public static readonly Dictionary<string, List<ItemModGroup>> GroupsByCategory;
        public static readonly Dictionary<string, Dictionary<string, List<(string GroupId, int Tier)>>> ModIdLookupByCategory;
        public static readonly Dictionary<string, List<string>> SourcesByCategory;

        static ItemModDatabase()
        {
            GroupsByCategory = LoadItemModTiers();
            ModIdLookupByCategory = new Dictionary<string, Dictionary<string, List<(string GroupId, int Tier)>>>(StringComparer.OrdinalIgnoreCase);
            SourcesByCategory = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var cat in AllCategories)
            {
                if (!GroupsByCategory.TryGetValue(cat, out var groups) || groups == null)
                {
                    groups = new List<ItemModGroup>();
                    GroupsByCategory[cat] = groups;
                }

                var lookup = new Dictionary<string, List<(string GroupId, int Tier)>>(StringComparer.OrdinalIgnoreCase);
                var sources = new List<string> { "All" };
                var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var group in groups)
                {
                    if (!string.IsNullOrEmpty(group.Source) && seenSources.Add(group.Source))
                    {
                        sources.Add(group.Source);
                    }

                    if (group.Tiers == null) continue;
                    foreach (var tier in group.Tiers)
                    {
                        if (tier.GameModIds == null) continue;
                        foreach (var gameModId in tier.GameModIds)
                        {
                            if (string.IsNullOrWhiteSpace(gameModId)) continue;
                            if (!lookup.TryGetValue(gameModId, out var matches))
                            {
                                matches = new List<(string GroupId, int Tier)>();
                                lookup[gameModId] = matches;
                            }
                            matches.Add((group.Id, tier.Tier));
                        }
                    }
                }

                ModIdLookupByCategory[cat] = lookup;
                SourcesByCategory[cat] = sources;
            }
        }

        public static bool IsRelicCategory(string categoryKey)
        {
            foreach (var relic in RelicCategories)
            {
                if (string.Equals(relic, categoryKey, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static Dictionary<string, List<ItemModGroup>> LoadItemModTiers()
        {
            try
            {
                var asmDir = Path.GetDirectoryName(typeof(ItemModDatabase).Assembly.Location) ?? string.Empty;
                string[] candidatePaths = new[]
                {
                    Path.Combine(asmDir, "Data", "item_mod_tiers.json"),
                    Path.Combine(asmDir, "item_mod_tiers.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "StashUtility", "Data", "item_mod_tiers.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "StashUtility", "item_mod_tiers.json"),
                    @"c:\Users\Zhu Xian\source\repos\GameHelper2\Plugins\StashUtility\Data\item_mod_tiers.json"
                };

                foreach (var p in candidatePaths)
                {
                    if (File.Exists(p))
                    {
                        string json = File.ReadAllText(p);
                        var parsed = JsonConvert.DeserializeObject<Dictionary<string, List<ItemModGroup>>>(json);
                        if (parsed != null && parsed.Count > 0)
                            return parsed;
                    }
                }
            }
            catch
            {
                // Fallback to empty dictionary if file reading fails
            }

            return new Dictionary<string, List<ItemModGroup>>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
