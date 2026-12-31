namespace StashUtility
{
    using GameHelper.Utils;
    using ImGuiNET;
    using StashUtility.Models;
    using StashUtility.Utils;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;

    public sealed partial class StashUtilityCore
    {
        private readonly Dictionary<string, string> itemFilterSearchTerms = new();
        private readonly Dictionary<string, bool> itemFilterEnabledOnly = new();
        private readonly Dictionary<string, string> itemFilterSourceFilter = new();
        private readonly Dictionary<string, int> itemFilterSelectedProfileIdx = new();
        private readonly Dictionary<string, (string Text, double ExpireAt, bool IsError)> uiToastMessages = new();

        private void SetUiToast(string key, string text, bool isError = false, double durationSec = 3.0)
        {
            uiToastMessages[key] = (text, ImGui.GetTime() + durationSec, isError);
        }

        private void DrawUiToastInline(string key)
        {
            if (uiToastMessages.TryGetValue(key, out var msg))
            {
                if (ImGui.GetTime() <= msg.ExpireAt)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(msg.IsError ? ColDanger : ColSuccess, msg.Text);
                }
                else
                {
                    uiToastMessages.Remove(key);
                }
            }
        }

        private void DrawUiToastRow(string key)
        {
            if (uiToastMessages.TryGetValue(key, out var msg))
            {
                if (ImGui.GetTime() <= msg.ExpireAt)
                {
                    ImGui.TextColored(msg.IsError ? ColDanger : ColSuccess, msg.Text);
                }
                else
                {
                    uiToastMessages.Remove(key);
                }
            }
        }

        private void DrawJewelrySettingsTab()
        {
            if (ImGui.BeginTabBar("JewelryCategoryTabs"))
            {
                foreach (var cat in Data.ItemModDatabase.JewelryCategories)
                {
                    DrawItemFilterCategoryTabItem(cat);
                }
                ImGui.EndTabBar();
            }
        }

        private void DrawRelicsSettingsTab()
        {
            if (ImGui.BeginTabBar("RelicsCategoryTabs"))
            {
                foreach (var cat in Data.ItemModDatabase.RelicCategories)
                {
                    DrawItemFilterCategoryTabItem(cat);
                }
                ImGui.EndTabBar();
            }
        }

        private void DrawItemFilterCategoryTabItem(string categoryKey)
        {
            Settings.ItemFilterCategories.TryGetValue(categoryKey, out var cfg);
            int activeRules = 0;
            if (cfg?.Profiles != null)
            {
                foreach (var p in cfg.Profiles)
                {
                    if (p != null && p.Enabled && p.ModRules != null)
                    {
                        activeRules += p.ModRules.Count;
                    }
                }
            }
            bool isEnabled = cfg != null && cfg.Enabled;

            string tabLabel = activeRules > 0
                ? $"{categoryKey} ({activeRules})###itemcat_{categoryKey}"
                : $"{categoryKey}###itemcat_{categoryKey}";

            if (isEnabled)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
            }

            bool opened = ImGui.BeginTabItem(tabLabel);

            if (isEnabled)
            {
                ImGui.PopStyleColor();
            }

            if (opened)
            {
                DrawItemFilterCategoryPanel(categoryKey);
                ImGui.EndTabItem();
            }
        }

        private void DrawItemFilterCategoryPanel(string categoryKey)
        {
            if (Settings.ItemFilterCategories == null)
            {
                InitItemFilterCategories();
            }

            if (!Settings.ItemFilterCategories.TryGetValue(categoryKey, out var cfg) || cfg == null)
            {
                InitItemFilterCategories();
                cfg = Settings.ItemFilterCategories[categoryKey];
            }

            cfg.Profiles ??= new List<ItemFilterProfileGroup>();
            if (cfg.Profiles.Count == 0)
            {
                cfg.Profiles.Add(new ItemFilterProfileGroup { Name = "Default", Enabled = true });
            }

            if (!itemFilterSelectedProfileIdx.TryGetValue(categoryKey, out int selIdx)) selIdx = 0;
            selIdx = Math.Clamp(selIdx, 0, cfg.Profiles.Count - 1);
            itemFilterSelectedProfileIdx[categoryKey] = selIdx;

            var profile = cfg.Profiles[selIdx];
            profile.ModRules ??= new Dictionary<string, int>();

            ImGui.PushID($"ItemFilter_{categoryKey}");
            string toastKey = $"item_{categoryKey}";

            // Header Card
            BeginCard($"CardHeader_{categoryKey}");

            // Row 1: Category Enable + Rarity (left) | Export + Import (right)
            if (ImGui.BeginTable($"HdrRow1_{categoryKey}", 2, ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Left", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Right", ImGuiTableColumnFlags.WidthFixed, 126f);
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                bool enabled = cfg.Enabled;
                if (ImGui.Checkbox($"{PluginText.T("stashutility.itemfilter.enable", "Enable")} {categoryKey}", ref enabled))
                {
                    cfg.Enabled = enabled;
                    SaveSettings();
                }

                ImGui.SameLine(0f, 20f);
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled("Rarity:");
                ImGui.SameLine(0f, 8f);
                bool allowMagic = cfg.AllowMagic;
                if (ImGui.Checkbox(PluginText.T("stashutility.itemfilter.magic", "Magic"), ref allowMagic))
                {
                    cfg.AllowMagic = allowMagic;
                    SaveSettings();
                }
                ImGui.SameLine(0f, 12f);
                bool allowRare = cfg.AllowRare;
                if (ImGui.Checkbox(PluginText.T("stashutility.itemfilter.rare", "Rare"), ref allowRare))
                {
                    cfg.AllowRare = allowRare;
                    SaveSettings();
                }
                ImGui.SameLine(0f, 6f);
                ImGui.TextDisabled("(?)");
                ImGuiHelper.ToolTip(PluginText.T("stashutility.itemfilter.normal_unique_tooltip", "Normal & Unique items are always ignored."));

                ImGui.TableSetColumnIndex(1);
                if (ImGui.SmallButton(PluginText.T("stashutility.share.export", "Export")))
                {
                    FilterShareHelper.ExportToClipboard($"ITEM:{categoryKey}", cfg);
                    SetUiToast(toastKey, PluginText.T("stashutility.share.exported", "Copied!"));
                }
                ImGui.SameLine(0f, 6f);
                if (ImGui.SmallButton(PluginText.T("stashutility.share.import", "Import")))
                {
                    if (FilterShareHelper.TryImportFromClipboard<ItemCategoryFilterSettings>($"ITEM:{categoryKey}", out var imported, out var err))
                    {
                        imported.Profiles ??= new List<ItemFilterProfileGroup>();
                        foreach (var p in imported.Profiles) p.ModRules ??= new Dictionary<string, int>();
                        Settings.ItemFilterCategories[categoryKey] = imported;
                        itemFilterSelectedProfileIdx[categoryKey] = 0;
                        cfg = imported;
                        SaveSettings();
                        SetUiToast(toastKey, PluginText.T("stashutility.share.imported", "Imported!"));
                    }
                    else
                    {
                        SetUiToast(toastKey, err, isError: true);
                    }
                }

                ImGui.EndTable();
            }

            DrawUiToastRow(toastKey);
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0f, 2f));

            // Profile Form Grid (4 aligned vertical rails)
            float startX = ImGui.GetCursorPosX();
            const float col1X = 76f;
            const float col2X = 284f;
            const float col3X = 384f;

            string FormatProfileLabel(ItemFilterProfileGroup p)
            {
                int cnt = p.ModRules?.Count ?? 0;
                string offTag = p.Enabled ? "" : " [OFF]";
                string name = string.IsNullOrWhiteSpace(p.Name) ? "Unnamed" : p.Name;
                return $"{name} ({cnt}){offTag}";
            }

            // Grid Row 1: Profile Combo + New / Copy / Del
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, "Profile");
            ImGui.SameLine(startX + col1X);
            ImGui.SetNextItemWidth(188f);
            if (ImGui.BeginCombo("##profileSelect", FormatProfileLabel(profile)))
            {
                for (int i = 0; i < cfg.Profiles.Count; i++)
                {
                    bool isSel = (i == selIdx);
                    if (ImGui.Selectable($"{FormatProfileLabel(cfg.Profiles[i])}##prof_{i}", isSel))
                    {
                        itemFilterSelectedProfileIdx[categoryKey] = i;
                        selIdx = i;
                        profile = cfg.Profiles[i];
                        profile.ModRules ??= new Dictionary<string, int>();
                    }
                    if (isSel) ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }

            ImGui.SameLine(startX + col2X);
            if (ImGui.Button(PluginText.T("stashutility.profile.new", "+ New")))
            {
                cfg.Profiles.Add(new ItemFilterProfileGroup
                {
                    Name = $"Build {cfg.Profiles.Count + 1}",
                    Enabled = true,
                    MinMatchingMods = 2
                });
                itemFilterSelectedProfileIdx[categoryKey] = cfg.Profiles.Count - 1;
                SaveSettings();
                profile = cfg.Profiles[^1];
            }

            ImGui.SameLine(0f, 6f);
            if (ImGui.Button(PluginText.T("stashutility.profile.copy", "Copy")))
            {
                var copy = new ItemFilterProfileGroup
                {
                    Name = $"{profile.Name} Copy",
                    Enabled = profile.Enabled,
                    MinMatchingMods = profile.MinMatchingMods,
                    FilterGreat = profile.FilterGreat,
                    MinGreatMatchingMods = profile.MinGreatMatchingMods,
                    ModRules = new Dictionary<string, int>(profile.ModRules)
                };
                cfg.Profiles.Add(copy);
                itemFilterSelectedProfileIdx[categoryKey] = cfg.Profiles.Count - 1;
                SaveSettings();
                profile = copy;
            }

            if (cfg.Profiles.Count > 1)
            {
                ImGui.SameLine(0f, 6f);
                if (ImGui.Button(PluginText.T("stashutility.profile.del", "Del")))
                {
                    cfg.Profiles.RemoveAt(selIdx);
                    itemFilterSelectedProfileIdx[categoryKey] = Math.Clamp(selIdx, 0, cfg.Profiles.Count - 1);
                    SaveSettings();
                    EndCard();
                    ImGui.PopID();
                    return;
                }
            }

            // Grid Row 2: Name + Default Tier
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, "Name");
            ImGui.SameLine(startX + col1X);
            ImGui.SetNextItemWidth(188f);
            string profName = profile.Name ?? string.Empty;
            if (ImGui.InputText("##profName", ref profName, 40))
            {
                profile.Name = profName;
                SaveSettings();
            }

            ImGui.SameLine(startX + col2X);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, PluginText.T("stashutility.itemfilter.default_tier", "Default Tier"));
            ImGui.SameLine(startX + col3X);
            string[] defaultTierLabels = { "Any", "T1", "T2", "T3", "T4", "T5" };
            int defTierIdx = Math.Clamp(cfg.DefaultMinTier, 0, 5);
            ImGui.SetNextItemWidth(86f);
            if (ImGui.Combo("##defTier", ref defTierIdx, defaultTierLabels, defaultTierLabels.Length))
            {
                cfg.DefaultMinTier = defTierIdx;
                SaveSettings();
            }

            // Grid Row 3: Min Mods + Active + GREAT + Min GREAT
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, PluginText.T("stashutility.itemfilter.min_mods_short", "Min Mods"));
            ImGui.SameLine(startX + col1X);
            ImGui.SetNextItemWidth(104f);
            int minMatch = Math.Clamp(profile.MinMatchingMods, 1, 6);
            if (ImGui.SliderInt("##minMods", ref minMatch, 1, 6))
            {
                profile.MinMatchingMods = minMatch;
                SaveSettings();
            }

            ImGui.SameLine(0f, 12f);
            bool profEnabled = profile.Enabled;
            if (ImGui.Checkbox(PluginText.T("stashutility.profile.active", "Active"), ref profEnabled))
            {
                profile.Enabled = profEnabled;
                SaveSettings();
            }

            ImGui.SameLine(startX + col2X);
            bool filterGreat = profile.FilterGreat;
            if (ImGui.Checkbox(PluginText.T("stashutility.itemfilter.great", "GREAT"), ref filterGreat))
            {
                profile.FilterGreat = filterGreat;
                SaveSettings();
            }
            if (profile.FilterGreat)
            {
                ImGui.SameLine(startX + col3X);
                ImGui.SetNextItemWidth(86f);
                int minGreat = Math.Clamp(profile.MinGreatMatchingMods, 1, 6);
                if (ImGui.SliderInt("##minGreat", ref minGreat, 1, 6))
                {
                    profile.MinGreatMatchingMods = minGreat;
                    SaveSettings();
                }
            }

            EndCard();

            // Toolbar Row 1: Search, Enabled Only, Source Filter
            if (!itemFilterSearchTerms.TryGetValue(categoryKey, out string searchTerm)) searchTerm = string.Empty;
            if (!itemFilterEnabledOnly.TryGetValue(categoryKey, out bool enabledOnly)) enabledOnly = false;
            if (!itemFilterSourceFilter.TryGetValue(categoryKey, out string sourceFilter)) sourceFilter = "All";

            float searchWidth = Math.Clamp(ImGui.GetContentRegionAvail().X * 0.42f, 150f, 260f);
            ImGui.SetNextItemWidth(searchWidth);
            if (ImGui.InputTextWithHint("##searchItemMods", PluginText.T("stashutility.itemfilter.search_mods", "Search mods..."), ref searchTerm, 128))
            {
                itemFilterSearchTerms[categoryKey] = searchTerm;
            }

            ImGui.SameLine();
            if (ImGui.Checkbox(PluginText.T("stashutility.itemfilter.enabled_only", "Enabled only"), ref enabledOnly))
            {
                itemFilterEnabledOnly[categoryKey] = enabledOnly;
            }

            var availableSources = Data.ItemModDatabase.SourcesByCategory.TryGetValue(categoryKey, out var srcList)
                ? srcList
                : new List<string> { "All" };

            if (availableSources.Count > 2)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(145f);
                if (ImGui.BeginCombo("##sourceFilter", sourceFilter))
                {
                    foreach (var src in availableSources)
                    {
                        bool selected = string.Equals(src, sourceFilter, StringComparison.OrdinalIgnoreCase);
                        if (ImGui.Selectable(src, selected))
                        {
                            sourceFilter = src;
                            itemFilterSourceFilter[categoryKey] = src;
                        }
                        if (selected) ImGui.SetItemDefaultFocus();
                    }
                    ImGui.EndCombo();
                }
            }

            var allGroups = Data.ItemModDatabase.GroupsByCategory.TryGetValue(categoryKey, out var catGroups)
                ? catGroups
                : new List<ItemModGroup>();

            // Toolbar Row 2: Active count + Bulk Tier Actions (left) | Clear all (right)
            if (ImGui.BeginTable($"ToolbarRow2_{categoryKey}", 2, ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Left", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Right", ImGuiTableColumnFlags.WidthFixed, 75f);
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                ImGui.AlignTextToFramePadding();
                ImGui.Text(PluginText.F("stashutility.itemfilter.enabled_rules_count", "Enabled rules: {0}", profile.ModRules.Count));

                if (profile.ModRules.Count > 0)
                {
                    ImGui.SameLine();
                    ImGui.TextDisabled("|  Set all:");
                    void BulkTierButton(string label, int targetTier)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton(label))
                        {
                            foreach (var g in allGroups)
                            {
                                if (!profile.ModRules.ContainsKey(g.Id)) continue;
                                int maxT = g.Tiers != null && g.Tiers.Count > 0 ? g.Tiers.Count : 1;
                                profile.ModRules[g.Id] = targetTier == 0 ? maxT : Math.Min(targetTier, maxT);
                            }
                            SaveSettings();
                        }
                    }
                    BulkTierButton("T1", 1);
                    BulkTierButton("T2", 2);
                    BulkTierButton("T3", 3);
                    BulkTierButton("Any", 0);
                }

                ImGui.TableSetColumnIndex(1);
                if (profile.ModRules.Count > 0)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.45f, 0.16f, 0.16f, 0.85f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.62f, 0.22f, 0.22f, 1.0f));
                    if (ImGui.SmallButton(PluginText.T("stashutility.itemfilter.clear_all", "Clear all")))
                    {
                        profile.ModRules.Clear();
                        SaveSettings();
                    }
                    ImGui.PopStyleColor(2);
                }

                ImGui.EndTable();
            }

            var allPrefixes = allGroups.Where(g => string.Equals(g.Affix, "Prefix", StringComparison.OrdinalIgnoreCase)).ToList();
            var allSuffixes = allGroups.Where(g => string.Equals(g.Affix, "Suffix", StringComparison.OrdinalIgnoreCase)).ToList();

            bool MatchesFilter(ItemModGroup g)
            {
                bool isRuleActive = profile.ModRules.ContainsKey(g.Id);
                if (enabledOnly && !isRuleActive) return false;
                if (!string.Equals(sourceFilter, "All", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(g.Source, sourceFilter, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    bool hit = g.Template.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                            || g.Source.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                            || g.Family.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                            || (g.Tiers != null && g.Tiers.Any(t => t.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)));
                    if (!hit) return false;
                }
                return true;
            }

            // Deterministic order without sorting by active state so checking a box never jumps the row!
            var filteredPrefixes = allPrefixes
                .Where(MatchesFilter)
                .OrderBy(g => g.Source, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Template, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var filteredSuffixes = allSuffixes
                .Where(MatchesFilter)
                .OrderBy(g => g.Source, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Template, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int activePrefixes = allPrefixes.Count(g => profile.ModRules.ContainsKey(g.Id));
            int activeSuffixes = allSuffixes.Count(g => profile.ModRules.ContainsKey(g.Id));

            float availY = ImGui.GetContentRegionAvail().Y;
            float listHeight = Math.Max(220f, availY - ImGui.GetFrameHeightWithSpacing() - 8f);

            if (ImGui.BeginTable($"ItemModTable_{categoryKey}", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();

                // Left column: Prefixes
                ImGui.TableSetColumnIndex(0);
                ImGui.TextColored(
                    ColPrefix,
                    $"Prefixes ({filteredPrefixes.Count}/{allPrefixes.Count}) — Active: {activePrefixes}");
                if (ImGui.BeginChild($"PrefixesChild_{categoryKey}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                {
                    DrawItemModGroupList(cfg, profile, filteredPrefixes);
                }
                ImGui.EndChild();

                // Right column: Suffixes
                ImGui.TableSetColumnIndex(1);
                ImGui.TextColored(
                    ColSuffix,
                    $"Suffixes ({filteredSuffixes.Count}/{allSuffixes.Count}) — Active: {activeSuffixes}");
                if (ImGui.BeginChild($"SuffixesChild_{categoryKey}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                {
                    DrawItemModGroupList(cfg, profile, filteredSuffixes);
                }
                ImGui.EndChild();

                ImGui.EndTable();
            }

            ImGui.PopID();
        }

        private void DrawItemModGroupList(ItemCategoryFilterSettings cfg, ItemFilterProfileGroup profile, List<ItemModGroup> groups)
        {
            if (groups.Count == 0)
            {
                ImGui.TextDisabled(PluginText.T("stashutility.itemfilter.no_mods", "No modifiers match the current filter."));
                return;
            }

            foreach (var group in groups)
            {
                ImGui.PushID(group.Id);
                bool isRuleEnabled = profile.ModRules.TryGetValue(group.Id, out int selectedTier);

                if (ImGui.Checkbox("##chk", ref isRuleEnabled))
                {
                    if (isRuleEnabled)
                    {
                        int tierCount = group.Tiers != null && group.Tiers.Count > 0 ? group.Tiers.Count : 1;
                        int initialTier = cfg.DefaultMinTier <= 0 ? tierCount : Math.Min(cfg.DefaultMinTier, tierCount);
                        profile.ModRules[group.Id] = initialTier;
                    }
                    else
                    {
                        profile.ModRules.Remove(group.Id);
                    }
                    SaveSettings();
                }

                ImGui.SameLine();
                if (!string.IsNullOrEmpty(group.SourceTag))
                {
                    ImGui.TextColored(GetSourceTagColor(group.Source), group.SourceTag);
                    ImGui.SameLine();
                }

                if (isRuleEnabled)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
                    ImGui.TextWrapped(group.Template.Replace("%", "%%"));
                    ImGui.PopStyleColor();
                }
                else
                {
                    ImGui.TextWrapped(group.Template.Replace("%", "%%"));
                }

                if (isRuleEnabled && group.Tiers != null && group.Tiers.Count > 0)
                {
                    ImGui.Indent(26f);
                    if (group.Tiers.Count == 1)
                    {
                        string onlyRange = string.IsNullOrEmpty(group.Tiers[0].RangeText) ? "T1" : $"T1 ({group.Tiers[0].RangeText})";
                        ImGui.TextDisabled(onlyRange);
                    }
                    else
                    {
                        selectedTier = Math.Clamp(selectedTier, 1, group.Tiers.Count);
                        var currentTierObj = group.Tiers[selectedTier - 1];
                        string preview = FormatTierOptionLabel(selectedTier, currentTierObj.RangeText);

                        float comboWidth = Math.Max(120f, ImGui.GetContentRegionAvail().X - 58f);
                        ImGui.SetNextItemWidth(comboWidth);
                        if (ImGui.BeginCombo("##tier", preview))
                        {
                            for (int i = 0; i < group.Tiers.Count; i++)
                            {
                                var t = group.Tiers[i];
                                string label = FormatTierOptionLabel(t.Tier, t.RangeText);
                                bool isSelected = (t.Tier == selectedTier);
                                if (ImGui.Selectable(label, isSelected))
                                {
                                    profile.ModRules[group.Id] = t.Tier;
                                    SaveSettings();
                                }
                                if (isSelected) ImGui.SetItemDefaultFocus();
                            }
                            ImGui.EndCombo();
                        }
                        ImGui.SameLine();
                        ImGui.TextDisabled(PluginText.T("stashutility.itemfilter.min_tier", "Min Tier"));
                    }
                    ImGui.Unindent(26f);
                }

                ImGui.Dummy(new Vector2(0f, 2f));
                ImGui.PopID();
            }
        }

        private static string FormatTierOptionLabel(int tier, string rangeText)
        {
            string prefix = tier == 1 ? "T1 only" : $"T{tier} or better";
            return string.IsNullOrEmpty(rangeText) ? prefix : $"{prefix} ({rangeText})";
        }

        private static Vector4 GetSourceTagColor(string source)
        {
            return source switch
            {
                "Genesis Minion" => new Vector4(0.72f, 0.50f, 1.0f, 1.0f),
                "Genesis Caster" => new Vector4(0.72f, 0.50f, 1.0f, 1.0f),
                "Otherworldly" => new Vector4(0.78f, 0.58f, 1.0f, 1.0f),
                "Desecrated" => new Vector4(0.30f, 0.90f, 0.65f, 1.0f),
                "Bloodmark" => new Vector4(1.0f, 0.40f, 0.45f, 1.0f),
                "Essence" => new Vector4(0.40f, 0.85f, 1.0f, 1.0f),
                "Perfect Essence" => new Vector4(0.25f, 0.95f, 1.0f, 1.0f),
                _ => new Vector4(0.75f, 0.75f, 0.75f, 1.0f)
            };
        }
    }
}
