namespace StashUtility
{
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.RemoteObjects.UiElement;
    using GameHelper.Utils;
    using GameOffsets.Objects.UiElement;
    using ImGuiNET;
    using StashUtility.Models;
    using StashUtility.Utils;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using System.Reflection;

    public sealed partial class StashUtilityCore
    {
        private bool tabletEnabledOnly = false;
        private readonly Dictionary<string, bool> jewelCategoryEnabledOnly = new();

        private void DrawMinMaxFilterTableRow(string label, string id, int maxSliderVal, ref bool filterMin, ref int minVal, ref bool filterMax, ref int maxVal)
        {
            ImGui.PushID(id);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text(PluginText.T($"stashutility.criteria.{id}", label));

            ImGui.TableNextColumn();
            ImGui.Checkbox(PluginText.T("stashutility.min", "Min"), ref filterMin);
            if (filterMin)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(105f);
                ImGui.SliderInt("##minval", ref minVal, 0, maxSliderVal);
            }

            ImGui.TableNextColumn();
            ImGui.Checkbox(PluginText.T("stashutility.max", "Max"), ref filterMax);
            if (filterMax)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(105f);
                ImGui.SliderInt("##maxval", ref maxVal, 0, maxSliderVal);
            }

            ImGui.PopID();
        }

        public override void DrawSettings()
        {
            DrawSettingsStatusBar();
            ImGui.Spacing();

            if (ImGui.BeginTabBar("StashUtilityMainTabs"))
            {
                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.waystones", "Waystones")))
                {
                    DrawWaystonesSettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.tablets", "Tablets")))
                {
                    DrawTabletsSettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.jewels", "Jewels")))
                {
                    DrawJewelsSettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.jewelry", "Jewelry")))
                {
                    DrawJewelrySettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.relics", "Relics")))
                {
                    DrawRelicsSettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.visuals", "Visuals & General")))
                {
                    DrawVisualsSettingsTab();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.tab.debug", "Debug")))
                {
                    DrawDebugSettingsTab();
                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }
        }

        private void DrawSettingsStatusBar()
        {
            int jewelryEnabled = Data.ItemModDatabase.JewelryCategories.Count(c =>
                Settings.ItemFilterCategories != null &&
                Settings.ItemFilterCategories.TryGetValue(c, out var cfg) &&
                cfg != null && cfg.Enabled);

            int relicsEnabled = Data.ItemModDatabase.RelicCategories.Count(c =>
                Settings.ItemFilterCategories != null &&
                Settings.ItemFilterCategories.TryGetValue(c, out var cfg) &&
                cfg != null && cfg.Enabled);

            var chips = new (string Label, string State, bool Active)[]
            {
                ("Waystones", Settings.EnableWaystoneManager ? "ON" : "OFF", Settings.EnableWaystoneManager),
                ("Tablets", Settings.EnableTabletManager ? "ON" : "OFF", Settings.EnableTabletManager),
                ("Jewels", Settings.EnableJewelManager ? "ON" : "OFF", Settings.EnableJewelManager),
                ("Jewelry", $"{jewelryEnabled}/{Data.ItemModDatabase.JewelryCategories.Length}", jewelryEnabled > 0),
                ("Relics", $"{relicsEnabled}/{Data.ItemModDatabase.RelicCategories.Length}", relicsEnabled > 0)
            };

            for (int i = 0; i < chips.Length; i++)
            {
                var c = chips[i];
                if (i > 0)
                {
                    float needed = GetStatusChipWidth(c.Label, c.State) + 6f;
                    if (ImGui.GetContentRegionAvail().X >= needed)
                    {
                        ImGui.SameLine(0f, 6f);
                    }
                }
                DrawStatusChip(c.Label, c.State, c.Active);
            }
        }

        private void DrawWaystonesSettingsTab()
        {
            ImGui.Checkbox(PluginText.T("stashutility.enable_waystone_manager", "Enable Waystone Manager"), ref Settings.EnableWaystoneManager);
            ImGuiHelper.ToolTip(PluginText.T("stashutility.enable_waystone_manager_tooltip", "Enables or disables highlighting of waystones."));

            if (!Settings.EnableWaystoneManager) return;

            ImGui.Spacing();
            if (ImGui.BeginTabBar("WaystoneSubTabs"))
            {
                if (ImGui.BeginTabItem(PluginText.T("stashutility.waystones.tab_criteria", "Criteria & GREAT")))
                {
                    BeginCard("WaystoneCriteriaCard");
                    ImGui.TextColored(ColAccent, PluginText.T("stashutility.waystone_criteria_header", "Waystone Highlight Criteria (Normal)"));
                    ImGui.Spacing();

                    ImGui.SetNextItemWidth(200f);
                    ImGui.SliderInt(PluginText.T("stashutility.min_tier", "Min Tier"), ref Settings.MinTier, 1, 16);
                    ImGuiHelper.ToolTip(PluginText.T("stashutility.min_tier_tooltip", "Minimum Waystone Tier to highlight (Normal rarity is always ignored if Hide Normal Waystones is checked)."));

                    if (ImGui.BeginTable("RevivesTable", 2, ImGuiTableFlags.SizingStretchProp))
                    {
                        ImGui.TableSetupColumn("Label", ImGuiTableColumnFlags.WidthFixed, 245f);
                        ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch);
                        ImGui.TableNextRow();
                        ImGui.TableSetColumnIndex(0);
                        ImGui.Checkbox(PluginText.T("stashutility.filter_revives", "Filter Revives"), ref Settings.FilterMaxRevives);
                        ImGui.TableSetColumnIndex(1);
                        if (Settings.FilterMaxRevives)
                        {
                            ImGui.SetNextItemWidth(150f);
                            ImGui.SliderInt(PluginText.T("stashutility.max_revives", "Max Revives Allowed##val"), ref Settings.MaxRevivesAvailable, 0, 5);
                        }
                        ImGui.EndTable();
                    }

                    if (ImGui.BeginTable("FiltersTable", 3, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.SizingStretchProp))
                    {
                        ImGui.TableSetupColumn(PluginText.T("stashutility.table.criteria", "Criteria"), ImGuiTableColumnFlags.WidthFixed, 155f);
                        ImGui.TableSetupColumn(PluginText.T("stashutility.table.min_limit", "Minimum Limit"), ImGuiTableColumnFlags.WidthStretch);
                        ImGui.TableSetupColumn(PluginText.T("stashutility.table.max_limit", "Maximum Limit"), ImGuiTableColumnFlags.WidthStretch);
                        ImGui.TableHeadersRow();

                        DrawMinMaxFilterTableRow("Explicit Mods", "ExplicitMods", 10, ref Settings.FilterMinExplicitMods, ref Settings.MinExplicitMods, ref Settings.FilterMaxExplicitMods, ref Settings.MaxExplicitMods);
                        DrawMinMaxFilterTableRow("Item Rarity", "ItemRarity", 200, ref Settings.FilterMinItemRarity, ref Settings.MinItemRarity, ref Settings.FilterMaxItemRarity, ref Settings.MaxItemRarity);
                        DrawMinMaxFilterTableRow("Pack Size", "PackSize", 100, ref Settings.FilterMinPackSize, ref Settings.MinPackSize, ref Settings.FilterMaxPackSize, ref Settings.MaxPackSize);
                        DrawMinMaxFilterTableRow("Monster Rarity", "MonsterRarity", 100, ref Settings.FilterMinMonsterRarity, ref Settings.MinMonsterRarity, ref Settings.FilterMaxMonsterRarity, ref Settings.MaxMonsterRarity);
                        DrawMinMaxFilterTableRow("Monster Effectiveness", "MonsterEffectiveness", 100, ref Settings.FilterMinMonsterEffectiveness, ref Settings.MinMonsterEffectiveness, ref Settings.FilterMaxMonsterEffectiveness, ref Settings.MaxMonsterEffectiveness);
                        DrawMinMaxFilterTableRow("Waystone Drop Chance", "DropChance", 300, ref Settings.FilterMinWaystoneDropChance, ref Settings.MinWaystoneDropChance, ref Settings.FilterMaxWaystoneDropChance, ref Settings.MaxWaystoneDropChance);

                        ImGui.EndTable();
                    }
                    EndCard();

                    BeginCard("WaystoneGreatCard");
                    ImGui.TextColored(ColAccent, PluginText.T("stashutility.waystone_great_conditions_header", "Waystone GREAT Highlight Conditions"));
                    ImGui.Spacing();

                    if (ImGui.BeginTable("WaystoneGreatTable", 2, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
                    {
                        ImGui.TableSetupColumn("Label", ImGuiTableColumnFlags.WidthFixed, 225f);
                        ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch);

                        void DrawGreatRow(string checkKey, string checkFallback, ref bool flag, string sliderId, ref int val, int maxVal, bool isPercent)
                        {
                            ImGui.TableNextRow();
                            ImGui.TableSetColumnIndex(0);
                            ImGui.Checkbox(PluginText.T(checkKey, checkFallback), ref flag);
                            ImGui.TableSetColumnIndex(1);
                            if (flag)
                            {
                                ImGui.SetNextItemWidth(160f);
                                ImGui.SliderInt($"##great_{sliderId}", ref val, 0, maxVal, isPercent ? "%d%%" : "%d");
                            }
                        }

                        DrawGreatRow("stashutility.filter_great_explicit_mods", "Min Explicit Mods", ref Settings.FilterGreatExplicitMods, "min_exp", ref Settings.MinGreatExplicitMods, 10, false);
                        DrawGreatRow("stashutility.filter_great_max_explicit_mods", "Max Explicit Mods", ref Settings.FilterGreatMaxExplicitMods, "max_exp", ref Settings.MaxGreatExplicitMods, 10, false);
                        DrawGreatRow("stashutility.filter_great_rarity", "Item Rarity (%)", ref Settings.FilterGreatRarity, "rarity", ref Settings.MinGreatRarity, 200, true);
                        DrawGreatRow("stashutility.filter_great_pack_size", "Pack Size (%)", ref Settings.FilterGreatPackSize, "pack", ref Settings.MinGreatPackSize, 100, true);
                        DrawGreatRow("stashutility.filter_great_monster_rarity", "Monster Rarity (%)", ref Settings.FilterGreatMonstRarity, "mon_rarity", ref Settings.MinGreatMonstRarity, 100, true);
                        DrawGreatRow("stashutility.filter_great_monster_effectiveness", "Monster Effectiveness (%)", ref Settings.FilterGreatEffect, "mon_eff", ref Settings.MinGreatEffect, 100, true);
                        DrawGreatRow("stashutility.filter_great_waystone_drop_chance", "Waystone Drop Chance (%)", ref Settings.FilterGreatDropChance, "drop", ref Settings.MinGreatDropChance, 300, true);

                        ImGui.EndTable();
                    }
                    EndCard();

                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem(PluginText.T("stashutility.waystones.tab_mods", "Mod Filter")))
                {
                    ImGui.Checkbox(PluginText.T("stashutility.filter_bad_mods_only_on_highlighted", "Only Filter Bad Mods on Criteria-Meeting Waystones"), ref Settings.FilterBadModsOnlyOnHighlighted);
                    ImGuiHelper.ToolTip(PluginText.T("stashutility.filter_bad_mods_tooltip", "When checked, bad mod filtering is only applied to waystones that already meet the Tier and other active numerical criteria."));

                    ImGui.SetNextItemWidth(GetResponsiveWidth(140f, 200f, 360f));
                    if (ImGui.BeginCombo(PluginText.T("stashutility.add_waystone_mod", "Add Waystone Mod"), PluginText.T("stashutility.select_from_database", "Select from database...")))
                    {
                        ImGui.InputTextWithHint("##searchWaystone", PluginText.T("stashutility.search_database", "Search database..."), ref waystoneSearchTerm, 64);
                        var filtered = Data.ModDatabase.AllWaystoneMods
                            .Where(m => m.Name.Contains(waystoneSearchTerm, StringComparison.OrdinalIgnoreCase) ||
                                        m.Id.Contains(waystoneSearchTerm, StringComparison.OrdinalIgnoreCase))
                            .ToList();

                        foreach (var mod in filtered)
                        {
                            if (ImGui.Selectable($"{mod.Name}##{mod.Id}"))
                            {
                                if (!Settings.BadModPatterns.Contains(mod.Id) && !Settings.GoodModPatterns.Contains(mod.Id))
                                {
                                    Settings.BadModPatterns.Add(mod.Id);
                                    SaveSettings();
                                }
                            }
                        }
                        ImGui.EndCombo();
                    }

                    ImGui.Spacing();
                    float listHeight = Math.Max(220f, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing() - 8f);

                    if (ImGui.BeginTable("WaystoneModsTable", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame))
                    {
                        ImGui.TableNextRow();

                        ImGui.TableSetColumnIndex(0);
                        ImGui.TextColored(ColDanger, $"{PluginText.T("stashutility.bad_mods_title", "BAD WAYSTONE MODS (RED)")} ({Settings.BadModPatterns.Count})");
                        if (Settings.BadModPatterns.Count > 0)
                        {
                            ImGui.SameLine();
                            if (ImGui.SmallButton("Clear##clearBadWaystone"))
                            {
                                Settings.BadModPatterns.Clear();
                                SaveSettings();
                            }
                        }
                        if (ImGui.BeginChild("WaystoneBadModsChild", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                        {
                            DrawModListUI(string.Empty, Settings.BadModPatterns, Settings.GoodModPatterns, ColDanger, true);
                        }
                        ImGui.EndChild();

                        ImGui.TableSetColumnIndex(1);
                        ImGui.TextColored(ColSuccess, $"{PluginText.T("stashutility.good_mods_title", "GOOD WAYSTONE MODS (GREEN)")} ({Settings.GoodModPatterns.Count})");
                        if (Settings.GoodModPatterns.Count > 0)
                        {
                            ImGui.SameLine();
                            if (ImGui.SmallButton("Clear##clearGoodWaystone"))
                            {
                                Settings.GoodModPatterns.Clear();
                                SaveSettings();
                            }
                        }
                        if (ImGui.BeginChild("WaystoneGoodModsChild", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                        {
                            DrawModListUI(string.Empty, Settings.GoodModPatterns, Settings.BadModPatterns, ColSuccess, false);
                        }
                        ImGui.EndChild();

                        ImGui.EndTable();
                    }

                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }
        }

        private void DrawTabletsSettingsTab()
        {
            BeginCard("TabletGlobalCard");
            float tStartX = ImGui.GetCursorPosX();
            const float tCol1X = 96f;
            const float tCol2X = 232f;
            const float tCol3X = 342f;

            ImGui.Checkbox(PluginText.T("stashutility.enable_tablet_manager", "Enable Tablet Manager"), ref Settings.EnableTabletManager);
            ImGuiHelper.ToolTip(PluginText.T("stashutility.enable_tablet_manager_tooltip", "Enables or disables highlighting of precursor/breach tablets."));

            if (!Settings.EnableTabletManager)
            {
                EndCard();
                return;
            }

            ImGui.SameLine(tStartX + tCol2X);
            ImGui.Checkbox(PluginText.T("stashutility.disable_bad_tablet_highlight", "Disable Bad Highlight"), ref Settings.DisableBadTabletHighlight);

            ImGui.Separator();
            ImGui.Dummy(new Vector2(0f, 2f));

            // Row 2: Min Good + Ignore Bad >=
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, "Min Good");
            ImGui.SameLine(tStartX + tCol1X);
            ImGui.SetNextItemWidth(110f);
            if (ImGui.SliderInt("##minTabGood", ref Settings.MinTabletGoodModsToHighlight, 1, 5)) SaveSettings();

            ImGui.SameLine(tStartX + tCol2X);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ColMuted, "Ignore Bad >=");
            ImGuiHelper.ToolTip(PluginText.T("stashutility.min_good_mods_to_ignore_bad_tooltip", "If a tablet has this many good mods, it will ignore any bad mods and still be highlighted as Good/Great."));
            ImGui.SameLine(tStartX + tCol3X);
            ImGui.SetNextItemWidth(110f);
            if (ImGui.SliderInt("##minTabIgnoreBad", ref Settings.MinGoodModsToIgnoreBad, 0, 6)) SaveSettings();

            // Row 3: Filter Great + Min Great
            if (ImGui.Checkbox(PluginText.T("stashutility.filter_tablet_great", "Filter Great"), ref Settings.FilterTabletGreat)) SaveSettings();
            if (Settings.FilterTabletGreat)
            {
                ImGui.SameLine(tStartX + tCol2X);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(ColMuted, "Min Great");
                ImGui.SameLine(tStartX + tCol3X);
                ImGui.SetNextItemWidth(110f);
                if (ImGui.SliderInt("##minTabGreat", ref Settings.MinTabletGoodMods, 1, 5)) SaveSettings();
            }

            EndCard();

            if (ImGui.BeginTabBar("TabletMechanicsTabs"))
            {
                foreach (var tabletType in StashUtilitySettings.TabletTypes)
                {
                    string shortName = tabletType.Replace(" Tablet", "");
                    string tabId = tabletType.Replace(" ", "");
                    var profile = Settings.TabletProfiles[tabletType];
                    int activeRules = (profile.GoodModPatterns?.Count ?? 0)
                                    + (profile.BadModPatterns?.Count ?? 0)
                                    + (profile.GodModPatterns?.Count ?? 0);

                    string tabLabel = activeRules > 0
                        ? $"{shortName} ({activeRules})###tab_{tabId}"
                        : $"{shortName}###tab_{tabId}";

                    if (activeRules > 0) ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
                    bool opened = ImGui.BeginTabItem(tabLabel);
                    if (activeRules > 0) ImGui.PopStyleColor();
                    ImGuiHelper.ToolTip(PluginText.T($"stashutility.tablet.category.{tabId}", tabletType));

                    if (opened)
                    {
                        Func<TabletMod, bool> filterFunc = tabletType switch
                        {
                            "Breach Tablet" => m => m.Category == "General" || m.Category == "Breach",
                            "Expedition Tablet" => m => m.Category == "General" || m.Category == "Expedition",
                            "Delirium Tablet" => m => m.Category == "General" || m.Category == "Delirium",
                            "Ritual Tablet" => m => m.Category == "General" || m.Category == "Ritual",
                            "Abyss Tablet" => m => m.Category == "General" || m.Category == "Abyss",
                            "Temple Tablet" => m => m.Category == "General" || m.Category == "Temple" || m.Category == "Incursion",
                            "Overseer Tablet" => m => m.Category == "General" || m.Category == "Overseer",
                            "Irradiated Tablet" => m => m.Category == "General" || m.Category == "Irradiated",
                            _ => m => m.Category == "General"
                        };

                        var tabMods = Data.ModDatabase.AllTabletMods.Where(filterFunc).ToList();
                        string toastKey = $"tablet_{tabId}";

                        if (ImGui.BeginTable($"TabToolbar_{tabId}", 2, ImGuiTableFlags.SizingStretchProp))
                        {
                            ImGui.TableSetupColumn("Left", ImGuiTableColumnFlags.WidthStretch);
                            ImGui.TableSetupColumn("Right", ImGuiTableColumnFlags.WidthFixed, 190f);
                            ImGui.TableNextRow();

                            ImGui.TableSetColumnIndex(0);
                            ImGui.SetNextItemWidth(Math.Clamp(ImGui.GetContentRegionAvail().X * 0.55f, 140f, 240f));
                            ImGui.InputTextWithHint($"##search{tabId}", PluginText.F("stashutility.tablet.search_category", "Search {0} Mods...", shortName), ref tabletSearchTerm, 64);
                            ImGui.SameLine();
                            ImGui.Checkbox(PluginText.T("stashutility.itemfilter.enabled_only", "Enabled only"), ref tabletEnabledOnly);

                            ImGui.TableSetColumnIndex(1);
                            if (activeRules > 0)
                            {
                                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.45f, 0.16f, 0.16f, 0.85f));
                                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.62f, 0.22f, 0.22f, 1.0f));
                                if (ImGui.SmallButton($"{PluginText.T("stashutility.itemfilter.clear_all", "Clear all")}##clear_{tabId}"))
                                {
                                    profile.GoodModPatterns.Clear();
                                    profile.BadModPatterns.Clear();
                                    profile.GodModPatterns.Clear();
                                    profile.ModRequiredMinRolls.Clear();
                                    SaveSettings();
                                }
                                ImGui.PopStyleColor(2);
                                ImGui.SameLine();
                            }

                            if (ImGui.SmallButton($"{PluginText.T("stashutility.share.export", "Export")}##exp_{tabId}"))
                            {
                                FilterShareHelper.ExportToClipboard($"TABLET:{tabletType}", profile);
                                SetUiToast(toastKey, PluginText.T("stashutility.share.exported", "Copied!"));
                            }
                            ImGui.SameLine();
                            if (ImGui.SmallButton($"{PluginText.T("stashutility.share.import", "Import")}##imp_{tabId}"))
                            {
                                if (FilterShareHelper.TryImportFromClipboard<TabletProfile>($"TABLET:{tabletType}", out var imported, out var err))
                                {
                                    imported.GoodModPatterns ??= new List<string>();
                                    imported.BadModPatterns ??= new List<string>();
                                    imported.GodModPatterns ??= new List<string>();
                                    imported.ModRequiredMinRolls ??= new Dictionary<string, float>();
                                    Settings.TabletProfiles[tabletType] = imported;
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

                        var filtered = tabMods.Where(m =>
                        {
                            bool isConfigured = profile.GoodModPatterns.Contains(m.Id)
                                             || profile.BadModPatterns.Contains(m.Id)
                                             || profile.GodModPatterns.Contains(m.Id);
                            if (tabletEnabledOnly && !isConfigured) return false;
                            if (!string.IsNullOrWhiteSpace(tabletSearchTerm))
                            {
                                return m.Name.Contains(tabletSearchTerm, StringComparison.OrdinalIgnoreCase)
                                    || m.Id.Contains(tabletSearchTerm, StringComparison.OrdinalIgnoreCase);
                            }
                            return true;
                        }).ToList();

                        var prefixes = filtered.Where(m => m.Affix == "prefix").ToList();
                        var suffixes = filtered.Where(m => m.Affix == "suffix").ToList();

                        float listHeight = Math.Max(220f, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing() - 8f);

                        if (ImGui.BeginTable($"Table_{tabId}", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame))
                        {
                            ImGui.TableNextRow();

                            ImGui.TableSetColumnIndex(0);
                            ImGui.TextColored(ColPrefix, $"{PluginText.T("stashutility.tablet.prefixes", "Base Prefixes")} ({prefixes.Count})");
                            if (ImGui.BeginChild($"ChildPrefix_{tabId}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                            {
                                foreach (var mod in prefixes)
                                {
                                    DrawModConfigRow(profile, tabId, mod);
                                }
                            }
                            ImGui.EndChild();

                            ImGui.TableSetColumnIndex(1);
                            ImGui.TextColored(ColSuffix, $"{PluginText.T("stashutility.tablet.suffixes", "Base Suffixes")} ({suffixes.Count})");
                            if (ImGui.BeginChild($"ChildSuffix_{tabId}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                            {
                                foreach (var mod in suffixes)
                                {
                                    DrawModConfigRow(profile, tabId, mod);
                                }
                            }
                            ImGui.EndChild();

                            ImGui.EndTable();
                        }
                        ImGui.EndTabItem();
                    }
                }
                ImGui.EndTabBar();
            }
        }

        private void DrawJewelsSettingsTab()
        {
            BeginCard("JewelGlobalCard");
            ImGui.Checkbox(PluginText.T("stashutility.enable_jewel_manager", "Enable Jewel Manager"), ref Settings.EnableJewelManager);
            ImGuiHelper.ToolTip(PluginText.T("stashutility.enable_jewel_manager_tooltip", "Enables or disables highlighting of Jewels in stash tabs."));

            if (!Settings.EnableJewelManager)
            {
                EndCard();
                return;
            }

            if (ImGui.GetContentRegionAvail().X >= 360f)
            {
                ImGui.SameLine();
            }
            if (ImGui.Checkbox(PluginText.T("stashutility.filter_jewel_great", "Filter Jewel Great"), ref Settings.FilterJewelGreat)) SaveSettings();
            if (Settings.FilterJewelGreat)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(100f);
                if (ImGui.SliderInt(PluginText.T("stashutility.min_good_jewel_mods", "Min Great"), ref Settings.MinJewelGoodMods, 1, 4)) SaveSettings();
            }
            EndCard();

            if (ImGui.BeginTabBar("JewelCategoryTabs"))
            {
                var categories = new (string Key, string ShortLabel, Func<JewelMod, bool> Filter)[]
                {
                    ("Sapphire", "Sapphire", m => m.Category == "Sapphire"),
                    ("Ruby", "Ruby", m => m.Category == "Ruby"),
                    ("Emerald", "Emerald", m => m.Category == "Emerald"),
                    ("Diamond", "Diamond", m => m.Category == "Diamond"),
                    ("Time-Lost Sapphire", "TL Sapphire", m => m.Category == "Time-Lost Sapphire"),
                    ("Time-Lost Ruby", "TL Ruby", m => m.Category == "Time-Lost Ruby"),
                    ("Time-Lost Emerald", "TL Emerald", m => m.Category == "Time-Lost Emerald"),
                    ("Time-Lost Diamond", "TL Diamond", m => m.Category == "Time-Lost Diamond")
                };

                foreach (var entry in categories)
                {
                    string cat = entry.Key;
                    var allCatMods = Data.ModDatabase.AllJewelMods.Where(entry.Filter).ToList();

                    if (!Settings.JewelCategoryGroups.TryGetValue(cat, out var groupList) || groupList == null)
                    {
                        groupList = new List<JewelGroup>();
                        Settings.JewelCategoryGroups[cat] = groupList;
                    }

                    if (groupList.Count == 0)
                    {
                        var defGroup = new JewelGroup { Name = "Default Profile", MinMatchCount = Settings.MinJewelGoodModsToHighlight };
                        var catModIds = allCatMods.Select(m => m.Id).ToHashSet();
                        defGroup.ModPatternIds = Settings.JewelGoodModPatterns.Where(id => catModIds.Contains(id)).ToList();
                        foreach (var id in defGroup.ModPatternIds)
                        {
                            if (Settings.JewelModRequiredMinRolls.TryGetValue(id, out float roll))
                                defGroup.ModRequiredMinRolls[id] = roll;
                        }
                        groupList.Add(defGroup);
                        SaveSettings();
                    }

                    int totalRules = groupList.Sum(g => g.ModPatternIds?.Count ?? 0);
                    string tabLabel = totalRules > 0
                        ? $"{entry.ShortLabel} ({totalRules})###jcat_{cat}"
                        : $"{entry.ShortLabel}###jcat_{cat}";

                    if (totalRules > 0) ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
                    bool opened = ImGui.BeginTabItem(tabLabel);
                    if (totalRules > 0) ImGui.PopStyleColor();
                    ImGuiHelper.ToolTip(cat);

                    if (opened)
                    {
                        ImGui.PushID($"JewelCat_{cat}");

                        if (!jewelCategorySelectedIndices.TryGetValue(cat, out int selIdx)) selIdx = 0;
                        selIdx = Math.Clamp(selIdx, 0, groupList.Count - 1);
                        jewelCategorySelectedIndices[cat] = selIdx;

                        var group = groupList[selIdx];
                        group.ModPatternIds ??= new List<string>();
                        group.ModRequiredMinRolls ??= new Dictionary<string, float>();

                        string FormatJewelProfileLabel(JewelGroup g)
                        {
                            string gName = string.IsNullOrWhiteSpace(g.Name) ? "Profile" : g.Name;
                            return $"{gName} ({g.ModPatternIds?.Count ?? 0})";
                        }

                        string toastKey = $"jewel_{cat}";
                        BeginCard($"JewelHeader_{cat}");

                        float jStartX = ImGui.GetCursorPosX();
                        float jAvailW = ImGui.GetContentRegionAvail().X;
                        const float jCol1X = 76f;
                        const float jCol2X = 284f;
                        const float jCol3X = 384f;

                        // Row 1: Profile + Combo + New / Del | Export / Import
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextColored(ColMuted, "Profile");
                        ImGui.SameLine(jStartX + jCol1X);
                        ImGui.SetNextItemWidth(188f);
                        if (ImGui.BeginCombo("##jewelProfSelect", FormatJewelProfileLabel(group)))
                        {
                            for (int i = 0; i < groupList.Count; i++)
                            {
                                bool isSel = (i == selIdx);
                                if (ImGui.Selectable($"{FormatJewelProfileLabel(groupList[i])}##jp_{i}", isSel))
                                {
                                    jewelCategorySelectedIndices[cat] = i;
                                    selIdx = i;
                                    group = groupList[i];
                                    group.ModPatternIds ??= new List<string>();
                                    group.ModRequiredMinRolls ??= new Dictionary<string, float>();
                                }
                                if (isSel) ImGui.SetItemDefaultFocus();
                            }
                            ImGui.EndCombo();
                        }

                        ImGui.SameLine(jStartX + jCol2X);
                        if (ImGui.Button(PluginText.T("stashutility.profile.new", "+ New")))
                        {
                            groupList.Add(new JewelGroup { Name = $"Profile {groupList.Count + 1}", MinMatchCount = 2 });
                            jewelCategorySelectedIndices[cat] = groupList.Count - 1;
                            SaveSettings();
                            group = groupList[^1];
                        }

                        if (groupList.Count > 1)
                        {
                            ImGui.SameLine(0f, 6f);
                            if (ImGui.Button(PluginText.T("stashutility.profile.del", "Del")))
                            {
                                groupList.RemoveAt(selIdx);
                                jewelCategorySelectedIndices[cat] = Math.Clamp(selIdx, 0, groupList.Count - 1);
                                SaveSettings();
                                EndCard();
                                ImGui.PopID();
                                ImGui.EndTabItem();
                                continue;
                            }
                        }

                        float rightEdgeX = Math.Max(jStartX + jCol2X + 125f, jStartX + jAvailW - 122f);
                        ImGui.SameLine(rightEdgeX);
                        if (ImGui.SmallButton(PluginText.T("stashutility.share.export", "Export")))
                        {
                            FilterShareHelper.ExportToClipboard($"JEWEL:{cat}", groupList);
                            SetUiToast(toastKey, PluginText.T("stashutility.share.exported", "Copied!"));
                        }
                        ImGui.SameLine(0f, 6f);
                        if (ImGui.SmallButton(PluginText.T("stashutility.share.import", "Import")))
                        {
                            if (FilterShareHelper.TryImportFromClipboard<List<JewelGroup>>($"JEWEL:{cat}", out var imported, out var err) && imported.Count > 0)
                            {
                                foreach (var g in imported)
                                {
                                    g.ModPatternIds ??= new List<string>();
                                    g.ModRequiredMinRolls ??= new Dictionary<string, float>();
                                }
                                Settings.JewelCategoryGroups[cat] = imported;
                                jewelCategorySelectedIndices[cat] = 0;
                                groupList = imported;
                                group = groupList[0];
                                SaveSettings();
                                SetUiToast(toastKey, PluginText.T("stashutility.share.imported", "Imported!"));
                            }
                            else
                            {
                                SetUiToast(toastKey, string.IsNullOrEmpty(err) ? "Imported list was empty." : err, isError: true);
                            }
                        }

                        DrawUiToastRow(toastKey);

                        // Row 2: Name + Min Match
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextColored(ColMuted, "Name");
                        ImGui.SameLine(jStartX + jCol1X);
                        string nameBuf = group.Name ?? string.Empty;
                        ImGui.SetNextItemWidth(188f);
                        if (ImGui.InputText("##jewelName", ref nameBuf, 50))
                        {
                            group.Name = nameBuf;
                            SaveSettings();
                        }

                        ImGui.SameLine(jStartX + jCol2X);
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextColored(ColMuted, PluginText.T("stashutility.jewel.min_match", "Min Match"));
                        ImGui.SameLine(jStartX + jCol3X);
                        ImGui.SetNextItemWidth(86f);
                        int minMatch = Math.Clamp(group.MinMatchCount, 1, 4);
                        if (ImGui.SliderInt("##jewelMinMatch", ref minMatch, 1, 4))
                        {
                            group.MinMatchCount = minMatch;
                            SaveSettings();
                        }
                        EndCard();

                        // Toolbar: Search, Enabled Only, Clear All
                        if (!jewelCategorySearchTerms.TryGetValue(cat, out string filter)) filter = string.Empty;
                        if (!jewelCategoryEnabledOnly.TryGetValue(cat, out bool enabledOnly)) enabledOnly = false;

                        if (ImGui.BeginTable($"JewelToolbar_{cat}", 2, ImGuiTableFlags.SizingStretchProp))
                        {
                            ImGui.TableSetupColumn("Left", ImGuiTableColumnFlags.WidthStretch);
                            ImGui.TableSetupColumn("Right", ImGuiTableColumnFlags.WidthFixed, 165f);
                            ImGui.TableNextRow();

                            ImGui.TableSetColumnIndex(0);
                            ImGui.SetNextItemWidth(Math.Clamp(ImGui.GetContentRegionAvail().X * 0.55f, 140f, 240f));
                            if (ImGui.InputTextWithHint("##searchJewelMods", PluginText.T("stashutility.itemfilter.search_mods", "Search mods..."), ref filter, 100))
                            {
                                jewelCategorySearchTerms[cat] = filter;
                            }
                            ImGui.SameLine();
                            if (ImGui.Checkbox(PluginText.T("stashutility.itemfilter.enabled_only", "Enabled only"), ref enabledOnly))
                            {
                                jewelCategoryEnabledOnly[cat] = enabledOnly;
                            }

                            ImGui.TableSetColumnIndex(1);
                            ImGui.AlignTextToFramePadding();
                            ImGui.Text($"Active: {group.ModPatternIds.Count}");
                            if (group.ModPatternIds.Count > 0)
                            {
                                ImGui.SameLine();
                                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.45f, 0.16f, 0.16f, 0.85f));
                                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.62f, 0.22f, 0.22f, 1.0f));
                                if (ImGui.SmallButton(PluginText.T("stashutility.itemfilter.clear_all", "Clear all")))
                                {
                                    group.ModPatternIds.Clear();
                                    SaveSettings();
                                }
                                ImGui.PopStyleColor(2);
                            }

                            ImGui.EndTable();
                        }

                        var allPrefixes = allCatMods.Where(m => string.Equals(m.Type, "Prefix", StringComparison.OrdinalIgnoreCase)).ToList();
                        var allSuffixes = allCatMods.Where(m => string.Equals(m.Type, "Suffix", StringComparison.OrdinalIgnoreCase)).ToList();

                        bool MatchesJewelFilter(JewelMod m)
                        {
                            bool isSelected = group.ModPatternIds.Contains(m.Id);
                            if (enabledOnly && !isSelected) return false;
                            if (!string.IsNullOrWhiteSpace(filter))
                            {
                                return m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                    || m.Id.Contains(filter, StringComparison.OrdinalIgnoreCase);
                            }
                            return true;
                        }

                        var filteredPrefixes = allPrefixes.Where(MatchesJewelFilter).OrderBy(m => GetJewelStatText(m.Name), StringComparer.OrdinalIgnoreCase).ToList();
                        var filteredSuffixes = allSuffixes.Where(MatchesJewelFilter).OrderBy(m => GetJewelStatText(m.Name), StringComparer.OrdinalIgnoreCase).ToList();

                        int activePrefixes = allPrefixes.Count(m => group.ModPatternIds.Contains(m.Id));
                        int activeSuffixes = allSuffixes.Count(m => group.ModPatternIds.Contains(m.Id));

                        float listHeight = Math.Max(220f, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing() - 8f);

                        if (ImGui.BeginTable($"JewelModTable_{cat}", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame))
                        {
                            ImGui.TableNextRow();

                            ImGui.TableSetColumnIndex(0);
                            ImGui.TextColored(ColPrefix, $"Prefixes ({filteredPrefixes.Count}/{allPrefixes.Count}) — Active: {activePrefixes}");
                            if (ImGui.BeginChild($"JewelPrefixes_{cat}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                            {
                                DrawJewelModChecklist(group, filteredPrefixes);
                            }
                            ImGui.EndChild();

                            ImGui.TableSetColumnIndex(1);
                            ImGui.TextColored(ColSuffix, $"Suffixes ({filteredSuffixes.Count}/{allSuffixes.Count}) — Active: {activeSuffixes}");
                            if (ImGui.BeginChild($"JewelSuffixes_{cat}", new Vector2(0, listHeight), ImGuiChildFlags.Borders))
                            {
                                DrawJewelModChecklist(group, filteredSuffixes);
                            }
                            ImGui.EndChild();

                            ImGui.EndTable();
                        }

                        ImGui.PopID();
                        ImGui.EndTabItem();
                    }
                }
                ImGui.EndTabBar();
            }
        }

        private static void ExtractJewelAffixAndStat(string rawName, out string affixLabel, out string statText)
        {
            rawName ??= string.Empty;
            affixLabel = string.Empty;
            statText = rawName;
            int colonIdx = rawName.IndexOf("):", StringComparison.Ordinal);
            if (colonIdx > 0)
            {
                int parenIdx = rawName.IndexOf('(');
                affixLabel = parenIdx > 0 ? rawName.Substring(0, parenIdx).Trim() : string.Empty;
                statText = rawName.Substring(colonIdx + 2).Trim();
            }
        }

        private static string GetJewelStatText(string rawName)
        {
            ExtractJewelAffixAndStat(rawName, out _, out string statText);
            return statText;
        }

        private void DrawJewelModChecklist(JewelGroup group, List<JewelMod> mods)
        {
            if (mods.Count == 0)
            {
                ImGui.TextDisabled(PluginText.T("stashutility.itemfilter.no_mods", "No modifiers match the current filter."));
                return;
            }

            foreach (var mod in mods)
            {
                ImGui.PushID(mod.Id);
                bool isSelected = group.ModPatternIds.Contains(mod.Id);
                if (ImGui.Checkbox("##chk", ref isSelected))
                {
                    if (isSelected)
                    {
                        if (!group.ModPatternIds.Contains(mod.Id))
                            group.ModPatternIds.Add(mod.Id);
                    }
                    else
                    {
                        group.ModPatternIds.Remove(mod.Id);
                    }
                    SaveSettings();
                }

                ExtractJewelAffixAndStat(mod.Name, out string affixLabel, out string statText);

                ImGui.SameLine();
                if (isSelected)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
                    ImGui.TextWrapped(statText.Replace("%", "%%"));
                    ImGui.PopStyleColor();
                }
                else
                {
                    ImGui.TextWrapped(statText.Replace("%", "%%"));
                }

                if (!string.IsNullOrEmpty(affixLabel))
                {
                    ImGuiHelper.ToolTip($"Affix: {affixLabel}");
                }

                if (isSelected && mod.MinRoll != mod.MaxRoll)
                {
                    ImGui.Indent(26f);
                    if (!group.ModRequiredMinRolls.ContainsKey(mod.Id))
                        group.ModRequiredMinRolls[mod.Id] = mod.MinRoll;

                    int intRoll = (int)group.ModRequiredMinRolls[mod.Id];
                    ImGui.SetNextItemWidth(Math.Max(110f, ImGui.GetContentRegionAvail().X - 95f));
                    if (ImGui.SliderInt("Req. Min Roll##min", ref intRoll, (int)mod.MinRoll, (int)mod.MaxRoll))
                    {
                        group.ModRequiredMinRolls[mod.Id] = intRoll;
                        SaveSettings();
                    }
                    ImGui.Unindent(26f);
                }

                ImGui.Dummy(new Vector2(0f, 2f));
                ImGui.PopID();
            }
        }

        private void DrawVisualsSettingsTab()
        {
            // Card 1: General & Visibility
            BeginCard("VisualsGeneralCard");
            ImGui.TextColored(ColAccent, PluginText.T("stashutility.general_section", "General & Visibility"));
            ImGui.Spacing();

            if (ImGui.BeginTable("VisualTogglesTable", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.Checkbox(PluginText.T("stashutility.show_in_bg", "Show Overlay in Background"), ref Settings.ShowOverlayInBackground);
                ImGuiHelper.ToolTip(PluginText.T("stashutility.show_in_bg_tooltip", "If checked, the highlights remain visible even when the game window is in the background."));
                ImGui.Checkbox(PluginText.T("stashutility.hide_normal_waystones", "Hide Normal Waystones"), ref Settings.HideNormalWaystones);
                ImGui.Checkbox(PluginText.T("stashutility.show_waystone_mod_border", "Waystone Mod Border"), ref Settings.ShowModBorder);
                ImGui.Checkbox(PluginText.T("stashutility.show_jewelry_mod_border", "Jewelry Mod Border"), ref Settings.ShowJewelryModBorder);
                ImGui.Checkbox(PluginText.T("stashutility.show_rarity_border", "Show Rarity Corner"), ref Settings.ShowRarityBorder);

                ImGui.TableSetColumnIndex(1);
                ImGui.Checkbox(PluginText.T("stashutility.enable_merchant_purchase", "Merchant Purchase Overlay"), ref Settings.EnableMerchantPurchasePanel);
                ImGuiHelper.ToolTip(PluginText.T("stashutility.enable_merchant_purchase_tooltip", "When checked, items in the active merchant purchase panel tab will be highlighted based on your criteria."));
                if (ImGui.Checkbox(PluginText.T("stashutility.show_match_count_badge", "Show Match Count Badge"), ref Settings.ShowMatchCountBadge)) SaveSettings();
                ImGui.Checkbox(PluginText.T("stashutility.show_tablet_mod_border", "Tablet Mod Border"), ref Settings.ShowTabletModBorder);
                ImGui.Checkbox(PluginText.T("stashutility.show_relic_mod_border", "Relic Mod Border"), ref Settings.ShowRelicModBorder);

                ImGui.EndTable();
            }
            EndCard();

            // Card 2: Border & Indicator Sizing
            BeginCard("VisualsSizingCard");
            ImGui.TextColored(ColAccent, PluginText.T("stashutility.visual_settings_header", "Border & Indicator Sizing"));
            ImGui.Spacing();

            string[] borderStyles = {
                PluginText.T("stashutility.style_solid", "Solid"),
                PluginText.T("stashutility.style_dashed", "Dashed"),
                PluginText.T("stashutility.style_dotted", "Dotted")
            };
            string[] arrowPositions = {
                PluginText.T("stashutility.pos_top_left", "Top-Left"),
                PluginText.T("stashutility.pos_top_right", "Top-Right"),
                PluginText.T("stashutility.pos_bottom_left", "Bottom-Left"),
                PluginText.T("stashutility.pos_bottom_right", "Bottom-Right")
            };

            if (ImGui.BeginTable("VisualSizingTable", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.SetNextItemWidth(135f);
                ImGui.SliderFloat(PluginText.T("stashutility.border_thickness", "Border Thickness"), ref Settings.BorderThickness, 1f, 10f);
                ImGui.SetNextItemWidth(135f);
                ImGui.SliderFloat(PluginText.T("stashutility.border_margin", "Border Margin"), ref Settings.BorderMargin, 0f, 10f);
                if (Settings.ShowRarityBorder)
                {
                    ImGui.SetNextItemWidth(135f);
                    ImGui.SliderFloat(PluginText.T("stashutility.rarity_indicator_size", "Rarity Corner Size"), ref Settings.RarityIndicatorSize, 5f, 30f);
                }
                ImGui.SetNextItemWidth(135f);
                ImGui.SliderFloat(PluginText.T("stashutility.great_arrow_size", "GREAT Arrow Size"), ref Settings.GreatIndicatorSize, 5f, 40f);

                ImGui.TableSetColumnIndex(1);
                ImGui.SetNextItemWidth(135f);
                ImGui.Combo(PluginText.T("stashutility.good_border_style", "Good Border Style"), ref Settings.FrameStyleGood, borderStyles, borderStyles.Length);
                ImGui.SetNextItemWidth(135f);
                ImGui.Combo(PluginText.T("stashutility.bad_border_style", "Bad Border Style"), ref Settings.FrameStyleBad, borderStyles, borderStyles.Length);
                ImGui.SetNextItemWidth(135f);
                ImGui.Combo(PluginText.T("stashutility.great_arrow_position", "GREAT Position"), ref Settings.GreatIndicatorPosition, arrowPositions, arrowPositions.Length);

                ImGui.EndTable();
            }
            EndCard();

            // Card 3: Colors (3 compact swatch columns)
            BeginCard("VisualsColorsCard");
            ImGui.TextColored(ColAccent, PluginText.T("stashutility.colors_section", "Colors"));
            ImGui.Spacing();

            if (ImGui.BeginTable("ColorsTable", 3, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableSetupColumn("Good", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Bad / Rarity", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("GREAT Arrow", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableHeadersRow();

                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                if (DrawCompactColorPicker(PluginText.T("stashutility.good_color", "Waystone Good"), ref Settings.GoodColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.tablet_good_color", "Tablet Good"), ref Settings.TabletGoodColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.jewel_good_color", "Jewel Good"), ref Settings.JewelGoodColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.jewelry_good_color", "Jewelry Good"), ref Settings.JewelryGoodColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.relic_good_color", "Relic Good"), ref Settings.RelicGoodColor)) SaveSettings();

                ImGui.TableSetColumnIndex(1);
                if (DrawCompactColorPicker(PluginText.T("stashutility.bad_color", "Waystone Bad"), ref Settings.BadColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.tablet_bad_color", "Tablet Bad"), ref Settings.TabletBadColor)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.jewel_bad_color", "Jewel Bad"), ref Settings.JewelBadColor)) SaveSettings();
                DrawCompactColorPicker(PluginText.T("stashutility.rare_color", "Rare Rarity"), ref Settings.RareRarityColor);
                DrawCompactColorPicker(PluginText.T("stashutility.magic_color", "Magic Rarity"), ref Settings.MagicRarityColor);
                DrawCompactColorPicker(PluginText.T("stashutility.normal_color", "Normal Rarity"), ref Settings.NormalRarityColor);

                ImGui.TableSetColumnIndex(2);
                if (DrawCompactColorPicker(PluginText.T("stashutility.waystone_great_color", "Waystone GREAT"), ref Settings.ColorGreat)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.tablet_great_color", "Tablet GREAT"), ref Settings.TabletColorGreat)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.jewel_great_color", "Jewel GREAT"), ref Settings.JewelColorGreat)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.jewelry_great_color", "Jewelry GREAT"), ref Settings.JewelryColorGreat)) SaveSettings();
                if (DrawCompactColorPicker(PluginText.T("stashutility.relic_great_color", "Relic GREAT"), ref Settings.RelicColorGreat)) SaveSettings();

                ImGui.EndTable();
            }
            EndCard();
        }

        private void DrawDebugSettingsTab()
        {
            ImGui.Checkbox(PluginText.T("stashutility.enable_debug", "Enable Debug Settings"), ref Settings.EnableDebugProbe);
            ImGuiHelper.ToolTip(PluginText.T("stashutility.enable_debug_tooltip", "Enables advanced debugging options, interactive explorer, and hovered item inspector."));

            if (!Settings.EnableDebugProbe) return;

            var settingsGameUi = GameHelper.Core.States.InGameStateObject.GameUi;
            if (settingsGameUi != null && settingsGameUi.Address != IntPtr.Zero)
            {
                ImGui.SeparatorText("Active Stash Processing Debug Info");
                bool isCoopMode = GameHelper.Core.GHSettings.EnableControllerMode && settingsGameUi.LeftPanel.Address != IntPtr.Zero;
                if (isCoopMode)
                {
                    ImGui.Text("Coop Mode: TRUE");
                    ImGui.Text($"P1 LeftPanel: 0x{coopDebug.P1LeftPanel.ToInt64():X}");
                    ImGui.Text($"P1 StashTabsContainer: 0x{coopDebug.P1StashTabsContainer.ToInt64():X}");
                    ImGui.Text($"P1 ActiveTab: 0x{coopDebug.P1ActiveTab.ToInt64():X}");
                    ImGui.Text($"P1 Status: {coopDebug.P1Status}");

                    if (coopDebug.P1TabsInfo != null && coopDebug.P1TabsInfo.Count > 0 && ImGui.TreeNode("P1 Tabs List Details"))
                    {
                        foreach (var info in coopDebug.P1TabsInfo)
                        {
                            ImGui.Text(info);
                        }
                        ImGui.TreePop();
                    }

                    ImGui.Separator();
                    ImGui.Text($"P2 RightPanel: 0x{coopDebug.P2RightPanel.ToInt64():X}");
                    ImGui.Text($"P2 StashTabsContainer: 0x{coopDebug.P2StashTabsContainer.ToInt64():X}");
                    ImGui.Text($"P2 ActiveTab: 0x{coopDebug.P2ActiveTab.ToInt64():X}");
                    ImGui.Text($"P2 Status: {coopDebug.P2Status}");

                    if (coopDebug.P2TabsInfo != null && coopDebug.P2TabsInfo.Count > 0 && ImGui.TreeNode("P2 Tabs List Details"))
                    {
                        foreach (var info in coopDebug.P2TabsInfo)
                        {
                            ImGui.Text(info);
                        }
                        ImGui.TreePop();
                    }
                }
                else
                {
                    ImGui.Text("Coop Mode: FALSE (Single Player)");
                    ImGui.Text($"LeftPanel: 0x{spDebug.LeftPanel.ToInt64():X}");
                    ImGui.Text($"StashTabsPath: {spDebug.StashTabsPath}");
                    ImGui.Text($"StashTabsContainer: 0x{spDebug.StashTabsContainer.ToInt64():X}");
                    ImGui.Text($"ActiveTab: 0x{spDebug.ActiveTab.ToInt64():X}");
                    ImGui.Text($"Status: {spDebug.Status}");
                }
                ImGui.Spacing();
            }

            debugHoveredCurrentElement = false;
            debugHoveredAllChildren = false;
            debugHoveredChildIndex = -1;

            if (ImGui.CollapsingHeader(PluginText.T("stashutility.debug.explorer_header", "UI Path Offsets (Debug Explorer)")))
            {
                ImGui.SeparatorText(PluginText.T("stashutility.debug.path_nav", "Path Navigation"));

                string expectedPathStr = string.Join(",", currentDebugPath);
                if (Settings.PathString != expectedPathStr)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(Settings.PathString))
                        {
                            currentDebugPath.Clear();
                        }
                        else
                        {
                            currentDebugPath.Clear();
                            currentDebugPath.AddRange(Settings.PathString
                                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                .Select(int.Parse));
                        }
                    }
                    catch
                    {
                        // Invalid input, don't update list
                    }
                }

                ImGui.InputText(PluginText.T("stashutility.debug.path_indices", "Path Indices"), ref Settings.PathString, 128);
                ImGuiHelper.ToolTip(PluginText.T("stashutility.debug.path_indices_tooltip", "Comma-separated indices starting from the LeftPanel root. Edit manually or click through the explorer."));

                if (ImGui.Button(PluginText.T("stashutility.debug.reset_path", "Reset Path to Default")))
                {
                    Settings.PathString = "2,0,0,0,1,1,45,0,1";
                }
                ImGui.SameLine();
                if (ImGui.Button(PluginText.T("stashutility.debug.dump_tree", "Dump UI Tree to File")))
                {
                    var gameUi = GameHelper.Core.States.InGameStateObject.GameUi;
                    if (gameUi != null && gameUi.Address != IntPtr.Zero)
                    {
                        if (this.handleObj == null)
                        {
                            InitReflection();
                        }
                        if (this.handleObj != null)
                        {
                            try
                            {
                                var pathIndices = Settings.PathString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                    .Select(int.Parse)
                                    .ToArray();
                                var resolved = ResolvePath(gameUi.LeftPanel.Address, pathIndices);
                                if (resolved != IntPtr.Zero)
                                {
                                    DumpUiTreeToFile(resolved);
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[StashUtility] Dump error: {ex}");
                            }
                        }
                    }
                }

                ImGui.SeparatorText(PluginText.T("stashutility.debug.interactive_explorer", "Interactive Explorer"));

                ImGui.InputText(PluginText.T("stashutility.debug.custom_root", "Custom Root Address (Hex)"), ref explorerRootAddressStr, 64);
                ImGuiHelper.ToolTip(PluginText.T("stashutility.debug.custom_root_tooltip", "Leave empty to use gameUi.LeftPanel.Address as root."));

                ImGui.Text(PluginText.T("stashutility.debug.breadcrumbs", "Breadcrumbs:"));
                ImGui.SameLine();
                if (ImGui.Button(PluginText.T("stashutility.debug.root", "Root")))
                {
                    currentDebugPath.Clear();
                    Settings.PathString = string.Join(",", currentDebugPath);
                }
                for (int i = 0; i < currentDebugPath.Count; i++)
                {
                    ImGui.SameLine();
                    ImGui.Text("->");
                    ImGui.SameLine();
                    if (ImGui.Button($"[{currentDebugPath[i]}]##path_{i}"))
                    {
                        var truncated = currentDebugPath.Take(i + 1).ToList();
                        currentDebugPath.Clear();
                        currentDebugPath.AddRange(truncated);
                        Settings.PathString = string.Join(",", currentDebugPath);
                    }
                }

                var root = GetExplorerRootAddress();
                var current = root;
                bool pathValid = true;
                int failedIndex = -1;

                for (int i = 0; i < currentDebugPath.Count; i++)
                {
                    if (current == IntPtr.Zero)
                    {
                        pathValid = false;
                        failedIndex = i;
                        break;
                    }
                    var off = ReadMemory<UiElementBaseOffset>(current);
                    var kids = ReadStdVector<IntPtr>(off.ChildrensPtr);
                    var idx = currentDebugPath[i];
                    if (idx < 0 || idx >= kids.Length)
                    {
                        pathValid = false;
                        failedIndex = i;
                        break;
                    }
                    current = kids[idx];
                }

                this.debugCurrentAddress = current;

                if (root == IntPtr.Zero)
                {
                    ImGui.TextColored(new Vector4(1, 0, 0, 1), PluginText.T("stashutility.debug.root_null", "Root address is null. (Game UI not loaded?)"));
                }
                else if (!pathValid)
                {
                    ImGui.TextColored(new Vector4(1, 0, 0, 1), PluginText.F("stashutility.debug.path_failed", "Path resolution failed at index step {0}.", failedIndex));
                }
                else if (current != IntPtr.Zero)
                {
                    var off = ReadMemory<UiElementBaseOffset>(current);
                    var stringId = ReadStdWString(off.StringIdPtr);
                    var isVis = UiElementBaseFuncs.IsVisibleChecker(off.Flags);

                    ImGui.TextColored(new Vector4(0, 1, 0, 1), PluginText.T("stashutility.debug.path_success", "Path resolved successfully!"));
                    ImGui.SameLine();
                    ImGui.SmallButton(PluginText.T("stashutility.debug.hover_active", "Hover me to highlight active node in game"));
                    if (ImGui.IsItemHovered())
                    {
                        debugHoveredCurrentElement = true;
                    }

                    ImGuiHelper.IntPtrToImGui(PluginText.T("stashutility.debug.active_node_addr", "Active Node Addr"), current);
                    ImGui.Text(PluginText.F("stashutility.debug.string_id_visible", "String ID: {0}  |  Visible: {1}", stringId, isVis));

                    var kids = ReadStdVector<IntPtr>(off.ChildrensPtr);
                    ImGui.SeparatorText(PluginText.F("stashutility.debug.children_count", "Children ({0})", kids.Length));

                    ImGui.SmallButton(PluginText.T("stashutility.debug.hover_all_children", "Hover me to highlight all children bounds"));
                    if (ImGui.IsItemHovered())
                    {
                        debugHoveredAllChildren = true;
                    }

                    if (ImGui.BeginChild("ExplorerChildrenList", new Vector2(0, 200), ImGuiChildFlags.Borders))
                    {
                        debugChildrenAddresses.Clear();
                        for (int j = 0; j < kids.Length; j++)
                        {
                            var childAddr = kids[j];
                            debugChildrenAddresses.Add(childAddr);
                            if (childAddr == IntPtr.Zero)
                            {
                                ImGui.Text(PluginText.F("stashutility.debug.null_pointer", "[{0}] Null Pointer", j));
                                continue;
                            }

                            var childOff = ReadMemory<UiElementBaseOffset>(childAddr);
                            var childId = ReadStdWString(childOff.StringIdPtr);
                            var childVis = UiElementBaseFuncs.IsVisibleChecker(childOff.Flags);

                            if (childVis)
                            {
                                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0, 1, 0, 1));
                            }
                            else
                            {
                                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.7f, 0.7f, 0.7f, 1));
                            }

                            if (ImGui.Selectable($"[{j}] Addr: 0x{childAddr.ToInt64():X} | ID: {childId}##child_{j}"))
                            {
                                currentDebugPath.Add(j);
                                Settings.PathString = string.Join(",", currentDebugPath);
                            }
                            if (ImGui.IsItemHovered())
                            {
                                debugHoveredChildIndex = j;
                            }

                            ImGui.PopStyleColor();
                        }
                    }
                    ImGui.EndChild();
                }
            }

            if (ImGui.CollapsingHeader(PluginText.T("stashutility.debug.item_inspector_header", "Hovered Item Inspector (Debug)")))
            {
                ImGui.Checkbox(PluginText.T("stashutility.debug.freeze_waystone", "Freeze Hovered Item"), ref freezeHoveredWaystone);
                ImGui.SameLine();
                if (ImGui.Button(PluginText.T("stashutility.debug.clear", "Clear")))
                {
                    lastHoveredWaystone = null;
                }

                if (lastHoveredWaystone != null)
                {
                    ImGui.SeparatorText(PluginText.T("stashutility.debug.item_details", "Item Details"));
                    ImGuiHelper.IntPtrToImGui(PluginText.T("stashutility.debug.entity_address", "Entity Address"), lastHoveredWaystone.Address);
                    ImGuiHelper.DisplayTextAndCopyOnClick($"Path: {lastHoveredWaystone.Path}", lastHoveredWaystone.Path);

                    if (lastHoveredWaystone.TryGetComponent<Base>(out var baseComp))
                    {
                        ImGuiHelper.DisplayTextAndCopyOnClick($"Base Name: {baseComp.BaseItemName}", baseComp.BaseItemName);
                        ImGuiHelper.DisplayTextAndCopyOnClick($"Internal Name: {baseComp.InternalName}", baseComp.InternalName);
                    }

                    if (lastHoveredWaystone.TryGetComponent<Mods>(out var modsComp))
                    {
                        ImGui.Text($"Rarity: {modsComp.Rarity}");

                        if (modsComp.ImplicitMods.Count > 0 && ImGui.TreeNode("Implicit Mods"))
                        {
                            foreach (var mod in modsComp.ImplicitMods)
                            {
                                ImGui.Text($"{mod.name}: ({mod.values.value0}, {mod.values.value1})");
                            }
                            ImGui.TreePop();
                        }
                        if (modsComp.ExplicitMods.Count > 0 && ImGui.TreeNode("Explicit Mods"))
                        {
                            foreach (var mod in modsComp.ExplicitMods)
                            {
                                ImGui.Text($"{mod.name}: ({mod.values.value0}, {mod.values.value1})");
                            }
                            ImGui.TreePop();
                        }
                        if (modsComp.EnchantMods.Count > 0 && ImGui.TreeNode("Enchant Mods"))
                        {
                            foreach (var mod in modsComp.EnchantMods)
                            {
                                ImGui.Text($"{mod.name}: ({mod.values.value0}, {mod.values.value1})");
                            }
                            ImGui.TreePop();
                        }
                        var statsFromMods = GetStatsFromMods(modsComp);
                        if (statsFromMods.Count > 0)
                        {
                            ImGuiHelper.StatsWidget(statsFromMods, "Stats From Mods");
                        }
                    }

                    if (lastHoveredWaystone.TryGetComponent<ObjectMagicProperties>(out var omp))
                    {
                        if (omp.ModStats.Count > 0)
                        {
                            ImGuiHelper.StatsWidget(omp.ModStats, "Stats From Magic Properties");
                        }
                    }

                    if (lastHoveredWaystone.TryGetComponent<Mods>(out var modsCompForDebug))
                    {
                        var allRawMods = modsCompForDebug.ImplicitMods.Concat(modsCompForDebug.ExplicitMods).Concat(modsCompForDebug.EnchantMods).ToList();
                        if (allRawMods.Count > 0 && ImGui.TreeNode("Raw Game Memory Mods (For Matching)"))
                        {
                            foreach (var mod in allRawMods)
                            {
                                ImGui.Text($"Raw ID: {mod.name}");
                            }
                            ImGui.TreePop();
                        }
                    }

                    ImGui.SeparatorText(PluginText.T("stashutility.debug.advanced", "Advanced"));
                    if (ImGui.Button(PluginText.T("stashutility.debug.dump_full_memory", "Dump Full Memory To File")))
                    {
                        DumpAllWaystonesMemory(lastHoveredWaystone);
                    }

                    var field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (field != null)
                    {
                        if (field.GetValue(lastHoveredWaystone) is System.Collections.Concurrent.ConcurrentDictionary<string, IntPtr> dict)
                        {
                            if (ImGui.TreeNode("All Components (Raw Addresses)"))
                            {
                                foreach (var kv in dict)
                                {
                                    ImGuiHelper.IntPtrToImGui(kv.Key, kv.Value);
                                }
                                ImGui.TreePop();
                            }
                        }
                    }
                }
                else
                {
                    ImGui.TextColored(new Vector4(1, 1, 0, 1), PluginText.T("stashutility.debug.hover_item_hint", "Hover over a filtered item in your Stash Tab or Inventory to inspect it."));
                }
            }
        }
    }
}
