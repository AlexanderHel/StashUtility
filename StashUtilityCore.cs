namespace StashUtility
{
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.RemoteObjects.UiElement;
    using GameHelper.Utils;
    using GameOffsets.Objects.UiElement;
    using GameOffsets.Natives;
    using ImGuiNET;
    using Newtonsoft.Json;
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Reflection;
    using System.Runtime.InteropServices;

    public sealed partial class StashUtilityCore : PCore<StashUtilitySettings>
    {
        private object handleObj;
        private MethodInfo readStdWStringMethod;
        private object uiParentsObj;   // Parent cache for P1 / Single-Player slots
        private object uiParentsObjP2; // Separate parent cache for P2 slots (avoids cross-panel position corruption)
        private object currentUiParentsObj; // Points to either uiParentsObj or uiParentsObjP2 during processing
        private MethodInfo updateCacheMethod;

        private readonly Dictionary<Type, MethodInfo> readMemoryMethods = new();
        private readonly Dictionary<Type, MethodInfo> readStdVectorMethods = new();
        private readonly Dictionary<Type, MethodInfo> tryReadMemoryMethods = new();

        private struct CoopDebugInfo
        {
            public bool IsCoopMode;
            public IntPtr P1LeftPanel;
            public IntPtr P1StashTabsContainer;
            public IntPtr P1ActiveTab;
            public string P1Status;
            public List<string> P1TabsInfo;
            public IntPtr P2RightPanel;
            public IntPtr P2StashTabsContainer;
            public IntPtr P2ActiveTab;
            public string P2Status;
            public List<string> P2TabsInfo;
        }
        private CoopDebugInfo coopDebug = new() { P1TabsInfo = new(), P2TabsInfo = new() };

        private struct SinglePlayerDebugInfo
        {
            public IntPtr LeftPanel;
            public string StashTabsPath;
            public IntPtr StashTabsContainer;
            public IntPtr ActiveTab;
            public string Status;
        }
        private SinglePlayerDebugInfo spDebug = new();

        private readonly List<string> probeLog = new();
        private string waystoneSearchTerm = string.Empty;
        private string tabletSearchTerm = string.Empty;

        // Jewel UI State
        private readonly Dictionary<string, string> jewelCategorySearchTerms = new();
        private readonly Dictionary<string, int> jewelCategorySelectedIndices = new();

        // Debug UI Path Explorer State
        private readonly List<int> currentDebugPath = new();
        private string explorerRootAddressStr = string.Empty;
        private bool debugHoveredCurrentElement = false;
        private bool debugHoveredAllChildren = false;
        private int debugHoveredChildIndex = -1;
        private IntPtr debugCurrentAddress = IntPtr.Zero;
        private readonly List<IntPtr> debugChildrenAddresses = new();

        // Debug Hovered Waystone Inspector State
        private Item lastHoveredWaystone = null;
        private bool freezeHoveredWaystone = false;

        private string SettingPathname => Path.Combine(DllDirectory, "config", "settings.txt");

        public override void OnDisable()
        {
        }

        public override void OnEnable(bool isGameOpened)
        {
            hasClearedDumpFile = false;
            if (File.Exists(SettingPathname))
            {
                try
                {
                    var content = File.ReadAllText(SettingPathname);
                    Settings = JsonConvert.DeserializeObject<StashUtilitySettings>(content) ?? new StashUtilitySettings();
                }
                catch
                {
                    // Fallback to defaults
                }
            }

            if (Settings.ScanEndOffset < 0x500)
            {
                Settings.ScanEndOffset = 0x600;
            }

            if (Settings.TabletProfiles == null)
            {
                Settings.TabletProfiles = new Dictionary<string, TabletProfile>();
            }
            foreach (var type in StashUtilitySettings.TabletTypes)
            {
                if (!Settings.TabletProfiles.ContainsKey(type))
                {
                    Settings.TabletProfiles[type] = new TabletProfile();
                }
            }

            // Migrate old global tablet settings to all profiles
            if (Settings.TabletGoodModPatterns != null && Settings.TabletGoodModPatterns.Count > 0)
            {
                foreach (var type in StashUtilitySettings.TabletTypes)
                {
                    var profile = Settings.TabletProfiles[type];
                    foreach (var pat in Settings.TabletGoodModPatterns)
                    {
                        if (!profile.GoodModPatterns.Contains(pat))
                            profile.GoodModPatterns.Add(pat);
                    }
                }
                Settings.TabletGoodModPatterns.Clear();
                SaveSettings();
            }

            if (Settings.TabletBadModPatterns != null && Settings.TabletBadModPatterns.Count > 0)
            {
                foreach (var type in StashUtilitySettings.TabletTypes)
                {
                    var profile = Settings.TabletProfiles[type];
                    foreach (var pat in Settings.TabletBadModPatterns)
                    {
                        if (!profile.BadModPatterns.Contains(pat))
                            profile.BadModPatterns.Add(pat);
                    }
                }
                Settings.TabletBadModPatterns.Clear();
                SaveSettings();
            }

            if (Settings.TabletGodModPatterns != null && Settings.TabletGodModPatterns.Count > 0)
            {
                foreach (var type in StashUtilitySettings.TabletTypes)
                {
                    var profile = Settings.TabletProfiles[type];
                    foreach (var pat in Settings.TabletGodModPatterns)
                    {
                        if (!profile.GodModPatterns.Contains(pat))
                            profile.GodModPatterns.Add(pat);
                    }
                }
                Settings.TabletGodModPatterns.Clear();
                SaveSettings();
            }

            if (Settings.TabletModRequiredMinRolls != null && Settings.TabletModRequiredMinRolls.Count > 0)
            {
                foreach (var type in StashUtilitySettings.TabletTypes)
                {
                    var profile = Settings.TabletProfiles[type];
                    foreach (var kvp in Settings.TabletModRequiredMinRolls)
                    {
                        profile.ModRequiredMinRolls[kvp.Key] = kvp.Value;
                    }
                }
                Settings.TabletModRequiredMinRolls.Clear();
                SaveSettings();
            }

            // Migration code: Convert old text patterns to new mod database IDs
            if (Settings.BadModPatterns.Count > 0)
            {
                for (int i = 0; i < Settings.BadModPatterns.Count; i++)
                {
                    var pattern = Settings.BadModPatterns[i];
                    var normalizedPat = NormalizeForMatching(pattern);
                    var match = Data.ModDatabase.AllWaystoneMods.FirstOrDefault(dbMod => 
                        NormalizeForMatching(dbMod.Name) == normalizedPat ||
                        dbMod.Id.Equals(pattern, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                    {
                        Settings.BadModPatterns[i] = match.Id;
                    }
                }
            }
            if (Settings.GoodModPatterns.Count > 0)
            {
                for (int i = 0; i < Settings.GoodModPatterns.Count; i++)
                {
                    var pattern = Settings.GoodModPatterns[i];
                    var normalizedPat = NormalizeForMatching(pattern);
                    var match = Data.ModDatabase.AllWaystoneMods.FirstOrDefault(dbMod => 
                        NormalizeForMatching(dbMod.Name) == normalizedPat ||
                        dbMod.Id.Equals(pattern, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                    {
                        Settings.GoodModPatterns[i] = match.Id;
                    }
                }
            }

            InitItemFilterCategories();
            InitReflection();
        }

        private void InitItemFilterCategories()
        {
            if (Settings.ItemFilterCategories == null)
            {
                Settings.ItemFilterCategories = new Dictionary<string, Models.ItemCategoryFilterSettings>();
            }

            foreach (var cat in Data.ItemModDatabase.AllCategories)
            {
                if (!Settings.ItemFilterCategories.TryGetValue(cat, out var cfg) || cfg == null)
                {
                    bool isRelic = Data.ItemModDatabase.IsRelicCategory(cat);
                    cfg = new Models.ItemCategoryFilterSettings
                    {
                        Enabled = false,
                        AllowMagic = isRelic,
                        AllowRare = !isRelic,
                        DefaultMinTier = 3,
                        Profiles = new List<Models.ItemFilterProfileGroup>
                        {
                            new Models.ItemFilterProfileGroup
                            {
                                Name = "Default",
                                Enabled = true,
                                MinMatchingMods = 2,
                                FilterGreat = false,
                                MinGreatMatchingMods = 3
                            }
                        }
                    };
                    Settings.ItemFilterCategories[cat] = cfg;
                }
                else
                {
                    cfg.Profiles ??= new List<Models.ItemFilterProfileGroup>();
                    cfg.ModRules ??= new Dictionary<string, int>();
                    if (cfg.DefaultMinTier < 0) cfg.DefaultMinTier = 3;

                    if (cfg.Profiles.Count == 0)
                    {
                        var migrated = new Models.ItemFilterProfileGroup
                        {
                            Name = "Default",
                            Enabled = true,
                            MinMatchingMods = Math.Clamp(cfg.MinMatchingMods, 1, 6),
                            FilterGreat = cfg.FilterGreat,
                            MinGreatMatchingMods = Math.Clamp(cfg.MinGreatMatchingMods, 1, 6),
                            ModRules = new Dictionary<string, int>(cfg.ModRules)
                        };
                        cfg.Profiles.Add(migrated);
                        cfg.ModRules.Clear();
                    }

                    foreach (var p in cfg.Profiles)
                    {
                        p.ModRules ??= new Dictionary<string, int>();
                    }
                }
            }
        }

        private bool HasAnyItemFilterEnabled()
        {
            if (Settings.ItemFilterCategories == null) return false;
            foreach (var cfg in Settings.ItemFilterCategories.Values)
            {
                if (cfg != null && cfg.Enabled) return true;
            }
            return false;
        }

        private static bool TryGetItemFilterCategory(string baseName, string path, out string categoryKey, out bool isRelic)
        {
            categoryKey = string.Empty;
            isRelic = false;

            string p = path ?? string.Empty;
            string n = baseName ?? string.Empty;

            if (p.StartsWith("Metadata/Items/Rings/", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Rings";
                return true;
            }
            if (p.StartsWith("Metadata/Items/Amulets/", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Amulets";
                return true;
            }
            if (p.StartsWith("Metadata/Items/Belts/", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Belts";
                return true;
            }

            if (p.Equals("Metadata/Items/Relics/SanctumRelic1x3", StringComparison.OrdinalIgnoreCase) || n.Equals("Amphora Relic", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Amphora Relic";
                isRelic = true;
                return true;
            }
            if (p.Equals("Metadata/Items/Relics/SanctumRelic1x4", StringComparison.OrdinalIgnoreCase) || n.Equals("Vase Relic", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Vase Relic";
                isRelic = true;
                return true;
            }
            if (p.Equals("Metadata/Items/Relics/SanctumRelic2x1", StringComparison.OrdinalIgnoreCase) || n.Equals("Seal Relic", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Seal Relic";
                isRelic = true;
                return true;
            }
            if (p.Equals("Metadata/Items/Relics/SanctumRelic3x1", StringComparison.OrdinalIgnoreCase) || n.Equals("Tapestry Relic", StringComparison.OrdinalIgnoreCase))
            {
                categoryKey = "Tapestry Relic";
                isRelic = true;
                return true;
            }

            return false;
        }

        public override void SaveSettings()
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingPathname);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var settingsData = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                File.WriteAllText(SettingPathname, settingsData);
            }
            catch
            {
                // Ignored
            }
        }

        private IntPtr GetExplorerRootAddress()
        {
            if (string.IsNullOrWhiteSpace(explorerRootAddressStr))
            {
                var gameUi = Core.States.InGameStateObject.GameUi;
                return gameUi != null ? gameUi.LeftPanel.Address : IntPtr.Zero;
            }

            string cleanAddr = explorerRootAddressStr.Trim();
            if (cleanAddr.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                cleanAddr = cleanAddr.Substring(2);
            }

            if (IntPtr.TryParse(cleanAddr, System.Globalization.NumberStyles.HexNumber, null, out var addr))
            {
                return addr;
            }

            return IntPtr.Zero;
        }

        private bool IsElementVisible(IntPtr address)
        {
            if (address == IntPtr.Zero) return false;
            var current = address;
            int depth = 0;
            while (current != IntPtr.Zero && depth < 20)
            {
                var off = ReadMemory<UiElementBaseOffset>(current);
                if (off.Self != IntPtr.Zero && off.Self != current)
                {
                    return false;
                }
                if (!UiElementBaseFuncs.IsVisibleChecker(off.Flags))
                {
                    return false;
                }
                current = off.ParentPtr;
                depth++;
            }
            return true;
        }

        private bool IsTabVisible(IntPtr address)
        {
            if (address == IntPtr.Zero) return false;
            var off = ReadMemory<UiElementBaseOffset>(address);
            if (off.Self != IntPtr.Zero && off.Self != address)
            {
                return false;
            }
            return UiElementBaseFuncs.IsVisibleChecker(off.Flags);
        }

        private bool IsActiveTab(IntPtr tab, out string tabType)
        {
            // IMPORTANT: Do NOT call CreateUiElement anywhere in this method.
            // CreateUiElement calls parents.AddIfNotExists() on its parent pointer, which contaminates
            // the shared uiParentsObj parent cache. When item slots are later created with CreateUiElement
            // they walk the poisoned cache and compute wrong absolute positions => overlay offset.
            // We check visibility and size exclusively through raw memory (UiElementBaseOffset).

            tabType = "Unknown";
            if (tab == IntPtr.Zero) return false;

            // First check if the tab itself is visible
            if (!IsElementVisible(tab)) return false;

            // Helper: check if a resolved address is visible with non-zero UnscaledSize.X
            bool HasNonZeroSize(IntPtr addr)
            {
                if (addr == IntPtr.Zero) return false;
                var off = ReadMemory<UiElementBaseOffset>(addr);
                return UiElementBaseFuncs.IsVisibleChecker(off.Flags) && off.UnscaledSize.X > 0f;
            }

            // 1. Check Waystone tab: tab -> 0 -> 1 has 16 children (tiers)
            var child01 = ResolvePath(tab, new int[] { 0, 1 });
            if (child01 != IntPtr.Zero)
            {
                var off01 = ReadMemory<UiElementBaseOffset>(child01);
                var kids01 = ReadStdVector<IntPtr>(off01.ChildrensPtr);
                if (kids01.Length == 16 && HasNonZeroSize(child01))
                {
                    tabType = "Waystone";
                    return true;
                }
            }

            // 2. Check Fragment tab: tab -> 0 -> 0 -> 0 -> 1 has 6 children (pages)
            var childFrag = ResolvePath(tab, new int[] { 0, 0, 0, 1 });
            if (childFrag != IntPtr.Zero)
            {
                var offFrag = ReadMemory<UiElementBaseOffset>(childFrag);
                var kidsFrag = ReadStdVector<IntPtr>(offFrag.ChildrensPtr);
                if (kidsFrag.Length == 6 && HasNonZeroSize(childFrag))
                {
                    tabType = "Fragment";
                    return true;
                }
            }

            // 4. Check normal grid: tab -> 0 -> 0 visible, non-zero size, and has item slots
            var child00 = ResolvePath(tab, new int[] { 0, 0 });
            if (child00 != IntPtr.Zero && HasNonZeroSize(child00))
            {
                var off00 = ReadMemory<UiElementBaseOffset>(child00);
                var slots00 = ReadStdVector<IntPtr>(off00.ChildrensPtr);
                if (slots00.Length > 0 && slots00.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                {
                    tabType = "Normal/Quad (0->0)";
                    return true;
                }
            }

            // 5. Normal grid flat: tab -> 0 directly
            var child0 = ResolvePath(tab, new int[] { 0 });
            if (child0 != IntPtr.Zero && HasNonZeroSize(child0))
            {
                var off0 = ReadMemory<UiElementBaseOffset>(child0);
                var slots = ReadStdVector<IntPtr>(off0.ChildrensPtr);
                if (slots.Length > 0 && slots.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                {
                    tabType = "Normal/Quad (Flat 0)";
                    return true;
                }
            }

            // 6. Normal grid self: tab directly
            var offSelf = ReadMemory<UiElementBaseOffset>(tab);
            var slotsSelf = ReadStdVector<IntPtr>(offSelf.ChildrensPtr);
            if (slotsSelf.Length > 0 && slotsSelf.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
            {
                tabType = "Normal/Quad (Self)";
                return true;
            }

            return false;
        }

        public override void DrawUI()
        {
            if (!Settings.EnableWaystoneManager && !Settings.EnableTabletManager && !Settings.EnableJewelManager && !HasAnyItemFilterEnabled() && !Settings.EnableDebugProbe && !Settings.EnableMerchantPurchasePanel) return;

            if (!Settings.ShowOverlayInBackground && !Core.Process.Foreground)
            {
                return;
            }

            if (this.handleObj == null)
            {
                InitReflection();
                if (this.handleObj == null) return;
            }

            var gameUi = Core.States.InGameStateObject.GameUi;
            if (gameUi == null || gameUi.Address == IntPtr.Zero) return;

            // Update the parent caches every frame to refresh stale parent positions/coordinates.
            // This is extremely fast (parallel memory reads) and avoids GC allocations from clearing the cache.
            if (this.updateCacheMethod != null)
            {
                if (this.uiParentsObj != null) this.updateCacheMethod.Invoke(this.uiParentsObj, null);
                if (this.uiParentsObjP2 != null) this.updateCacheMethod.Invoke(this.uiParentsObjP2, null);
            }

            if (Settings.EnableDebugProbe)
            {
                DrawDebugOverlay();
            }

            if (Settings.EnableWaystoneManager || Settings.EnableTabletManager || Settings.EnableJewelManager || HasAnyItemFilterEnabled())
            {
                bool isCoopMode = Core.GHSettings.EnableControllerMode && gameUi.LeftPanel.Address != IntPtr.Zero;

                if (isCoopMode)
                {
                    coopDebug.IsCoopMode = true;
                    coopDebug.P1LeftPanel = gameUi.LeftPanel.Address;
                    coopDebug.P2RightPanel = gameUi.RightPanel.Address;

                    // Player 1 (LeftPanel)
                    if (gameUi.LeftPanel.Address != IntPtr.Zero && IsElementVisible(gameUi.LeftPanel.Address))
                    {
                        this.currentUiParentsObj = this.uiParentsObj;

                        // 1. Player 1 inventory: LeftPanel -> 3 -> 0 -> 0 -> 1 -> 0 -> 2
                        // Check inventory panel container (3 -> 0 -> 0 -> 1) is visible first
                        var invPanelContainerP1 = ResolvePath(gameUi.LeftPanel.Address, new int[] { 3, 0, 0, 1 });
                        var inventoryGridRoot = (invPanelContainerP1 != IntPtr.Zero && IsElementVisible(invPanelContainerP1))
                            ? ResolvePath(invPanelContainerP1, new int[] { 0, 2 })
                            : IntPtr.Zero;
                        if (inventoryGridRoot != IntPtr.Zero)
                        {
                            ProcessNormalTab(inventoryGridRoot);
                        }

                        // 2. Player 1 stash tabs: LeftPanel -> 3 -> 0 -> 0 -> 0 -> 2
                        // Check the stash panel container (3 -> 0 -> 0 -> 0) is visible before processing stash tabs
                        var stashPanelContainerP1 = ResolvePath(gameUi.LeftPanel.Address, new int[] { 3, 0, 0, 0 });
                        var stashTabsContainer = (stashPanelContainerP1 != IntPtr.Zero && IsElementVisible(stashPanelContainerP1))
                            ? ResolvePath(stashPanelContainerP1, new int[] { 2 })
                            : IntPtr.Zero;
                        if (stashTabsContainer != IntPtr.Zero)
                        {
                            ProcessCoopStashTabs(stashTabsContainer, 1);
                        }
                        else
                        {
                            coopDebug.P1StashTabsContainer = IntPtr.Zero;
                            coopDebug.P1Status = stashPanelContainerP1 == IntPtr.Zero
                                ? "Stash panel container path resolution failed (LeftPanel -> 3 -> 0 -> 0 -> 0)"
                                : "Stash panel is not visible (closed)";
                        }
                    }
                    else
                    {
                        coopDebug.P1Status = gameUi.LeftPanel.Address == IntPtr.Zero ? "LeftPanel address is null" : "LeftPanel is not visible";
                    }

                    // Player 2 (RightPanel)
                    if (gameUi.RightPanel.Address != IntPtr.Zero && IsElementVisible(gameUi.RightPanel.Address))
                    {
                        this.currentUiParentsObj = this.uiParentsObjP2;

                        // 1. Player 2 inventory: RightPanel -> 3 -> 0 -> 0 -> 1 -> 0 -> 2
                        // Check inventory panel container (3 -> 0 -> 0 -> 1) is visible first
                        var invPanelContainerP2 = ResolvePath(gameUi.RightPanel.Address, new int[] { 3, 0, 0, 1 });
                        var inventoryGridRoot = (invPanelContainerP2 != IntPtr.Zero && IsElementVisible(invPanelContainerP2))
                            ? ResolvePath(invPanelContainerP2, new int[] { 0, 2 })
                            : IntPtr.Zero;
                        if (inventoryGridRoot != IntPtr.Zero)
                        {
                            ProcessNormalTab(inventoryGridRoot);
                        }

                        // 2. Player 2 stash tabs: RightPanel -> 3 -> 0 -> 0 -> 0 -> 2
                        // Check the stash panel container (3 -> 0 -> 0 -> 0) is visible before processing stash tabs
                        var stashPanelContainerP2 = ResolvePath(gameUi.RightPanel.Address, new int[] { 3, 0, 0, 0 });
                        var stashTabsContainerP2 = (stashPanelContainerP2 != IntPtr.Zero && IsElementVisible(stashPanelContainerP2))
                            ? ResolvePath(stashPanelContainerP2, new int[] { 2 })
                            : IntPtr.Zero;
                        if (stashTabsContainerP2 != IntPtr.Zero)
                        {
                            ProcessCoopStashTabs(stashTabsContainerP2, 2);
                        }
                        else
                        {
                            coopDebug.P2StashTabsContainer = IntPtr.Zero;
                            coopDebug.P2Status = stashPanelContainerP2 == IntPtr.Zero
                                ? "Stash panel container path resolution failed (RightPanel -> 3 -> 0 -> 0 -> 0)"
                                : "Stash panel is not visible (closed)";
                        }
                    }
                    else
                    {
                        coopDebug.P2Status = gameUi.RightPanel.Address == IntPtr.Zero ? "RightPanel address is null" : "RightPanel is not visible";
                    }
                }
                else
                {
                    coopDebug.IsCoopMode = false;
                    spDebug.LeftPanel = gameUi.LeftPanel.Address;
                    this.currentUiParentsObj = this.uiParentsObj;

                    // Resolve Path
                    int[] pathIndices;
                    try
                    {
                        pathIndices = Settings.PathString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Select(int.Parse)
                            .ToArray();
                    }
                    catch
                    {
                        lock (probeLog)
                        {
                            probeLog.Clear();
                            probeLog.Add("Error: Path String is not in a valid format (must be comma-separated integers)");
                        }
                        return;
                    }

                    int[] stashTabsContainerPath;
                    if (pathIndices.Length >= 12 && pathIndices[pathIndices.Length - 4] == 0 && pathIndices[pathIndices.Length - 3] == 0 && pathIndices[pathIndices.Length - 2] == 0 && pathIndices[pathIndices.Length - 1] == 1)
                    {
                        // Fragment stash tab layout (e.g. 2,0,0,0,0,1,1,40,0,0,0,1)
                        stashTabsContainerPath = pathIndices.Take(pathIndices.Length - 5).ToArray();
                    }
                    else if (pathIndices.Length >= 9 && pathIndices[pathIndices.Length - 2] == 0 && pathIndices[pathIndices.Length - 1] == 1)
                    {
                        // Waystone stash tab layout (e.g. 2,0,0,0,1,1,45,0,1)
                        stashTabsContainerPath = pathIndices.Take(pathIndices.Length - 3).ToArray();
                    }
                    else
                    {
                        // Fallback / default behavior
                        stashTabsContainerPath = pathIndices.Length >= 6 
                            ? pathIndices.Take(6).ToArray() 
                            : new int[] { 2, 0, 0, 0, 1, 1 };
                    }

                    spDebug.StashTabsPath = string.Join(",", stashTabsContainerPath);
                    var stashTabsContainer = ResolvePath(gameUi.LeftPanel.Address, stashTabsContainerPath);
                    if (stashTabsContainer == IntPtr.Zero)
                    {
                        // Fallback 1: Try default waystone/normal stash tabs container path (2,0,0,0,1,1)
                        var fbPath1 = new int[] { 2, 0, 0, 0, 1, 1 };
                        stashTabsContainer = ResolvePath(gameUi.LeftPanel.Address, fbPath1);
                        if (stashTabsContainer != IntPtr.Zero)
                        {
                            stashTabsContainerPath = fbPath1;
                            spDebug.StashTabsPath = string.Join(",", fbPath1) + " (Fallback Waystone/Normal)";
                        }
                        else
                        {
                            // Fallback 2: Try default fragment stash tabs container path (2,0,0,0,0,1,1)
                            var fbPath2 = new int[] { 2, 0, 0, 0, 0, 1, 1 };
                            stashTabsContainer = ResolvePath(gameUi.LeftPanel.Address, fbPath2);
                            if (stashTabsContainer != IntPtr.Zero)
                            {
                                stashTabsContainerPath = fbPath2;
                                spDebug.StashTabsPath = string.Join(",", fbPath2) + " (Fallback Fragment)";
                            }
                        }
                    }

                    if (stashTabsContainer != IntPtr.Zero)
                    {
                        ProcessStashTabs(stashTabsContainer);
                    }
                    else
                    {
                        bool processedRelicLocker = false;
                        if (gameUi.LeftPanel.Address != IntPtr.Zero && IsElementVisible(gameUi.LeftPanel.Address))
                        {
                            var relicLockerGrid = ResolvePath(gameUi.LeftPanel.Address, new int[] { 2, 0, 2 });
                            if (relicLockerGrid != IntPtr.Zero && IsElementVisible(relicLockerGrid))
                            {
                                var rlOff = ReadMemory<UiElementBaseOffset>(relicLockerGrid);
                                var rlSlots = ReadStdVector<IntPtr>(rlOff.ChildrensPtr);
                                if (rlSlots.Length > 0 && rlSlots.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                                {
                                    ProcessNormalTab(relicLockerGrid);
                                    spDebug.StashTabsContainer = relicLockerGrid;
                                    spDebug.Status = "Processed: Relic Locker (2,0,2)";
                                    processedRelicLocker = true;
                                }
                            }
                        }

                        if (!processedRelicLocker)
                        {
                            spDebug.StashTabsContainer = IntPtr.Zero;
                            spDebug.Status = $"StashTabsContainer path resolution failed for path: {spDebug.StashTabsPath}";
                        }
                    }

                    // 3. Process Character Inventory Panel if open: RightPanel -> 5 -> 39
                    if (gameUi.RightPanel.Address != IntPtr.Zero && IsElementVisible(gameUi.RightPanel.Address))
                    {
                        var inventoryPanelSP = ResolvePath(gameUi.RightPanel.Address, new int[] { 5 });
                        var inventoryGridRoot = (inventoryPanelSP != IntPtr.Zero && IsElementVisible(inventoryPanelSP))
                            ? ResolvePath(inventoryPanelSP, new int[] { 39 })
                            : IntPtr.Zero;
                        if (inventoryGridRoot != IntPtr.Zero)
                        {
                            ProcessNormalTab(inventoryGridRoot);
                        }
                    }
                }
            }

            // 4. Process Merchant Purchase Panel if open
            if (Settings.EnableMerchantPurchasePanel)
            {
                var merchantPanelRoot = ResolvePath(gameUi.Address, new int[] { 86 });
                var merchantPanelParent = (merchantPanelRoot != IntPtr.Zero && IsElementVisible(merchantPanelRoot))
                    ? ResolvePath(merchantPanelRoot, new int[] { 7, 1 })
                    : IntPtr.Zero;
                if (merchantPanelParent != IntPtr.Zero && IsElementVisible(merchantPanelParent))
                {
                    var parentOff = ReadMemory<UiElementBaseOffset>(merchantPanelParent);
                    var tabs = ReadStdVector<IntPtr>(parentOff.ChildrensPtr);

                    IntPtr activeTabAddr = IntPtr.Zero;
                    foreach (var tab in tabs)
                    {
                        if (tab == IntPtr.Zero) continue;
                        if (IsElementVisible(tab))
                        {
                            activeTabAddr = tab;
                            break;
                        }
                    }

                    if (activeTabAddr != IntPtr.Zero)
                    {
                        var itemsContainer = ResolvePath(activeTabAddr, new int[] { 0 });
                        if (itemsContainer != IntPtr.Zero)
                        {
                            ProcessNormalTab(itemsContainer);
                        }
                    }
                }
            }
        }

        private void ProcessWaystoneTab(IntPtr[] tierKids)
        {
            foreach (var tierKid in tierKids)
            {
                if (tierKid == IntPtr.Zero) continue;

                var tierOff = ReadMemory<UiElementBaseOffset>(tierKid);
                if (!UiElementBaseFuncs.IsVisibleChecker(tierOff.Flags)) continue;

                // Go down: tierKid -> 0 -> 1
                var tierKidKids = ReadStdVector<IntPtr>(tierOff.ChildrensPtr);
                if (tierKidKids.Length <= 0 || tierKidKids[0] == IntPtr.Zero) continue;

                var child0Off = ReadMemory<UiElementBaseOffset>(tierKidKids[0]);
                var child0Kids = ReadStdVector<IntPtr>(child0Off.ChildrensPtr);
                if (child0Kids.Length <= 1 || child0Kids[1] == IntPtr.Zero) continue;

                var pagesContainer = child0Kids[1];
                var pagesContainerOff = ReadMemory<UiElementBaseOffset>(pagesContainer);
                var pages = ReadStdVector<IntPtr>(pagesContainerOff.ChildrensPtr);

                foreach (var page in pages)
                {
                    if (page == IntPtr.Zero) continue;

                    var pageOff = ReadMemory<UiElementBaseOffset>(page);
                    if (!UiElementBaseFuncs.IsVisibleChecker(pageOff.Flags)) continue;

                    var pageKids = ReadStdVector<IntPtr>(pageOff.ChildrensPtr);
                    if (pageKids.Length == 0) continue;

                    var slotContainer = pageKids[0];
                    if (slotContainer == IntPtr.Zero) continue;

                    var containerOff = ReadMemory<UiElementBaseOffset>(slotContainer);
                    var slots = ReadStdVector<IntPtr>(containerOff.ChildrensPtr);

                    foreach (var slot in slots)
                    {
                        if (slot == IntPtr.Zero) continue;

                        var slotOff = ReadMemory<UiElementBaseOffset>(slot);
                        if (!UiElementBaseFuncs.IsVisibleChecker(slotOff.Flags)) continue;

                        // Retrieve screen bounds for slot
                        if (!PluginUiElementReflection.TryGetAbsoluteRect(slot, out var pos, out var size) || pos == Vector2.Zero) continue;

                        // Scan slot for item entity
                        var itemAddr = GetItemAddressFromElement(slot);
                        if (itemAddr != IntPtr.Zero)
                        {
                            var item = ReadFreshItem(itemAddr);
                            if (item != null)
                            {
                                EvaluateAndHighlightItem(item, pos, size);
                            }
                        }
                    }
                }
            }
        }

        private void ProcessFragmentTabletsTab(IntPtr[] pages)
        {
            foreach (var page in pages)
            {
                if (page == IntPtr.Zero) continue;

                var pageOff = ReadMemory<UiElementBaseOffset>(page);
                if (!UiElementBaseFuncs.IsVisibleChecker(pageOff.Flags)) continue;

                // From page, go -> 0 -> 0 to get the slots container
                var slotContainer = ResolvePath(page, new int[] { 0, 0 });
                if (slotContainer == IntPtr.Zero) continue;

                var containerOff = ReadMemory<UiElementBaseOffset>(slotContainer);
                var slots = ReadStdVector<IntPtr>(containerOff.ChildrensPtr);

                foreach (var slot in slots)
                {
                    if (slot == IntPtr.Zero) continue;

                    var slotOff = ReadMemory<UiElementBaseOffset>(slot);
                    if (!UiElementBaseFuncs.IsVisibleChecker(slotOff.Flags)) continue;

                    // Retrieve screen bounds for slot
                    if (!PluginUiElementReflection.TryGetAbsoluteRect(slot, out var pos, out var size) || pos == Vector2.Zero) continue;

                    // Scan slot for item entity
                    var itemAddr = GetItemAddressFromElement(slot);
                    if (itemAddr != IntPtr.Zero)
                    {
                        var item = ReadFreshItem(itemAddr);
                        if (item != null)
                        {
                            EvaluateAndHighlightItem(item, pos, size);
                        }
                    }
                }
            }
        }

        private void ProcessNormalTab(IntPtr gridRoot)
        {
            var gridOffsets = ReadMemory<UiElementBaseOffset>(gridRoot);
            var slots = ReadStdVector<IntPtr>(gridOffsets.ChildrensPtr);

            foreach (var slot in slots)
            {
                if (slot == IntPtr.Zero) continue;

                var slotOff = ReadMemory<UiElementBaseOffset>(slot);
                if (!UiElementBaseFuncs.IsVisibleChecker(slotOff.Flags)) continue;

                // Retrieve screen bounds for slot
                if (!PluginUiElementReflection.TryGetAbsoluteRect(slot, out var pos, out var size) || pos == Vector2.Zero) continue;

                // Scan slot for item entity
                var itemAddr = GetItemAddressFromElement(slot);
                if (itemAddr != IntPtr.Zero)
                {
                    var item = ReadFreshItem(itemAddr);
                    if (item != null)
                    {
                        EvaluateAndHighlightItem(item, pos, size);
                    }
                }
            }
        }

        private void ProcessStashTabs(IntPtr stashTabsContainer)
        {
            spDebug.StashTabsContainer = stashTabsContainer;
            spDebug.ActiveTab = IntPtr.Zero;
            spDebug.Status = "No active tab found";

            if (stashTabsContainer == IntPtr.Zero) return;

            var tabsOffsets = ReadMemory<UiElementBaseOffset>(stashTabsContainer);
            var tabs = ReadStdVector<IntPtr>(tabsOffsets.ChildrensPtr);

            IntPtr activeTabAddr = IntPtr.Zero;
            int activeTabIdx = -1;
            string activeTabType = "None";

            // 1. Try to find the tab that is visible and has active/non-zero size children
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i];
                if (tab == IntPtr.Zero) continue;
                if (IsActiveTab(tab, out string detectedType))
                {
                    activeTabAddr = tab;
                    activeTabIdx = i;
                    activeTabType = detectedType;
                    break;
                }
            }

            // 2. Fallback to old behavior if no active tab found by size/structure
            if (activeTabAddr == IntPtr.Zero)
            {
                for (int i = 0; i < tabs.Length; i++)
                {
                    var tab = tabs[i];
                    if (tab == IntPtr.Zero) continue;
                    if (IsElementVisible(tab))
                    {
                        activeTabAddr = tab;
                        activeTabIdx = i;
                        activeTabType = "Fallback (Visible)";
                        break;
                    }
                }
            }

            spDebug.ActiveTab = activeTabAddr;
            if (activeTabAddr != IntPtr.Zero)
            {
                spDebug.Status = $"Active tab index {activeTabIdx} ({activeTabType}) at 0x{activeTabAddr.ToInt64():X}";
            }

            if (activeTabAddr != IntPtr.Zero)
            {
                // 1. Check if it's the Waystone stash tab: activeTabAddr -> 0 -> 1 has 16 children (tiers)
                bool processedAsWaystone = false;
                var waystonesTabRoot = ResolvePath(activeTabAddr, new int[] { 0, 1 });
                if (waystonesTabRoot != IntPtr.Zero)
                {
                    var waystoneOffsets = ReadMemory<UiElementBaseOffset>(waystonesTabRoot);
                    var waystoneKids = ReadStdVector<IntPtr>(waystoneOffsets.ChildrensPtr);
                    if (waystoneKids.Length == 16)
                    {
                        ProcessWaystoneTab(waystoneKids);
                        processedAsWaystone = true;
                        spDebug.Status += " | Processed: Waystone Tab";
                    }
                }

                if (!processedAsWaystone)
                {
                    // 2. Check if it's a Fragment stash tab with tablets: activeTabAddr -> 0 -> 0 -> 0 -> 1 has 6 children (pages)
                    bool processedAsFragmentTablets = false;
                    var fragmentTabletsRoot = ResolvePath(activeTabAddr, new int[] { 0, 0, 0, 1 });
                    if (fragmentTabletsRoot != IntPtr.Zero)
                    {
                        var fragmentOffsets = ReadMemory<UiElementBaseOffset>(fragmentTabletsRoot);
                        var fragmentKids = ReadStdVector<IntPtr>(fragmentOffsets.ChildrensPtr);
                        if (fragmentKids.Length == 6)
                        {
                            ProcessFragmentTabletsTab(fragmentKids);
                            processedAsFragmentTablets = true;
                            spDebug.Status += " | Processed: Fragment Tab";
                        }
                    }

                    if (!processedAsFragmentTablets)
                    {
                        bool processedAsGrid = false;

                        // Check activeTabAddr itself first
                        var selfOffsets = ReadMemory<UiElementBaseOffset>(activeTabAddr);
                        var selfKids = ReadStdVector<IntPtr>(selfOffsets.ChildrensPtr);
                        if (selfKids.Length > 0 && selfKids.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                        {
                            ProcessNormalTab(activeTabAddr);
                            processedAsGrid = true;
                            spDebug.Status += " | Processed: Flat Grid (Self)";
                        }

                        // Next check activeTabAddr -> 0
                        if (!processedAsGrid)
                        {
                            var gridRoot0 = ResolvePath(activeTabAddr, new int[] { 0 });
                            if (gridRoot0 != IntPtr.Zero)
                            {
                                var gridOffsets = ReadMemory<UiElementBaseOffset>(gridRoot0);
                                var slots = ReadStdVector<IntPtr>(gridOffsets.ChildrensPtr);
                                if (slots.Length > 0 && slots.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                                {
                                    ProcessNormalTab(gridRoot0);
                                    processedAsGrid = true;
                                    spDebug.Status += " | Processed: Flat Grid (0)";
                                }
                            }
                        }

                        // Next check activeTabAddr -> 0 -> 0
                        if (!processedAsGrid)
                        {
                            var normalGridRoot = ResolvePath(activeTabAddr, new int[] { 0, 0 });
                            if (normalGridRoot != IntPtr.Zero)
                            {
                                ProcessNormalTab(normalGridRoot);
                                spDebug.Status += " | Processed: Normal/Quad Tab (0->0)";
                            }
                            else
                            {
                                spDebug.Status += " | Failed: Not Waystone/Fragment, and grid resolved to null";
                            }
                        }
                    }
                }
            }
        }


        private void ProcessCoopStashTabs(IntPtr stashTabsContainer, int playerNumber)
        {
            if (playerNumber == 1)
            {
                coopDebug.P1StashTabsContainer = stashTabsContainer;
                coopDebug.P1ActiveTab = IntPtr.Zero;
                coopDebug.P1Status = "No active tab found";
            }
            else
            {
                coopDebug.P2StashTabsContainer = stashTabsContainer;
                coopDebug.P2ActiveTab = IntPtr.Zero;
                coopDebug.P2Status = "No active tab found";
            }

            if (stashTabsContainer == IntPtr.Zero) return;

            var tabsOffsets = ReadMemory<UiElementBaseOffset>(stashTabsContainer);
            var tabs = ReadStdVector<IntPtr>(tabsOffsets.ChildrensPtr);

            var debugTabsList = new List<string>();
            IntPtr activeTabAddr = IntPtr.Zero;
            int activeTabIdx = -1;

            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i];
                if (tab == IntPtr.Zero)
                {
                    debugTabsList.Add($"[{i}] Null");
                    continue;
                }

                var off = ReadMemory<UiElementBaseOffset>(tab);
                bool localVis = UiElementBaseFuncs.IsVisibleChecker(off.Flags);
                bool fullVis = IsElementVisible(tab);

                PluginUiElementReflection.TryGetAbsoluteRect(tab, out var pos, out var size);

                debugTabsList.Add($"[{i}] 0x{tab.ToInt64():X} | LVis:{localVis} | FVis:{fullVis} | Sz:{(int)size.X}x{(int)size.Y} | Pos:{(int)pos.X},{(int)pos.Y}");

                // Try to find the active tab using IsActiveTab helper
            }

            string activeTabType = "None";

            // 1. Try to find the tab that is visible and has active/non-zero size children
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i];
                if (tab == IntPtr.Zero) continue;
                if (IsActiveTab(tab, out string detectedType))
                {
                    activeTabAddr = tab;
                    activeTabIdx = i;
                    activeTabType = detectedType;
                    break;
                }
            }

            // 2. Fallback to old behavior if no active tab found by size/structure
            if (activeTabAddr == IntPtr.Zero)
            {
                for (int i = 0; i < tabs.Length; i++)
                {
                    var tab = tabs[i];
                    if (tab == IntPtr.Zero) continue;
                    var off = ReadMemory<UiElementBaseOffset>(tab);
                    if (UiElementBaseFuncs.IsVisibleChecker(off.Flags))
                    {
                        activeTabAddr = tab;
                        activeTabIdx = i;
                        activeTabType = "Fallback (Visible)";
                        break;
                    }
                }
            }

            if (playerNumber == 1)
            {
                coopDebug.P1TabsInfo = debugTabsList;
                coopDebug.P1ActiveTab = activeTabAddr;
                if (activeTabAddr != IntPtr.Zero)
                {
                    coopDebug.P1Status = $"Active tab index {activeTabIdx} ({activeTabType}) at 0x{activeTabAddr.ToInt64():X}";
                }
            }
            else
            {
                coopDebug.P2TabsInfo = debugTabsList;
                coopDebug.P2ActiveTab = activeTabAddr;
                if (activeTabAddr != IntPtr.Zero)
                {
                    coopDebug.P2Status = $"Active tab index {activeTabIdx} ({activeTabType}) at 0x{activeTabAddr.ToInt64():X}";
                }
            }

            if (activeTabAddr != IntPtr.Zero)
            {
                // 1. Check if the active tab itself, activeTabAddr -> 0, or activeTabAddr -> 0 -> 0 contains item slots directly.
                // In coop/controller mode, POE2 often flattens the UI tree layout, rendering item slots directly under the active tab node.
                bool processedAsGrid = false;

                // Let's check activeTabAddr itself first
                var selfOffsets = ReadMemory<UiElementBaseOffset>(activeTabAddr);
                var selfKids = ReadStdVector<IntPtr>(selfOffsets.ChildrensPtr);
                if (selfKids.Length > 0 && selfKids.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                {
                    ProcessNormalTab(activeTabAddr);
                    processedAsGrid = true;
                    if (playerNumber == 1) coopDebug.P1Status += " | Processed: Flat Grid (Self)";
                    else coopDebug.P2Status += " | Processed: Flat Grid (Self)";
                }

                // Next check activeTabAddr -> 0
                if (!processedAsGrid)
                {
                    var coopGridRoot = ResolvePath(activeTabAddr, new int[] { 0 });
                    if (coopGridRoot != IntPtr.Zero)
                    {
                        var gridOffsets = ReadMemory<UiElementBaseOffset>(coopGridRoot);
                        var slots = ReadStdVector<IntPtr>(gridOffsets.ChildrensPtr);
                        if (slots.Length > 0 && slots.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                        {
                            ProcessNormalTab(coopGridRoot);
                            processedAsGrid = true;
                            if (playerNumber == 1) coopDebug.P1Status += " | Processed: Flat Grid (Self->0)";
                            else coopDebug.P2Status += " | Processed: Flat Grid (Self->0)";
                        }
                    }
                }

                // Next check activeTabAddr -> 0 -> 0
                if (!processedAsGrid)
                {
                    var normalGridRoot = ResolvePath(activeTabAddr, new int[] { 0, 0 });
                    if (normalGridRoot != IntPtr.Zero)
                    {
                        var gridOffsets = ReadMemory<UiElementBaseOffset>(normalGridRoot);
                        var slots = ReadStdVector<IntPtr>(gridOffsets.ChildrensPtr);
                        if (slots.Length > 0 && slots.Any(k => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
                        {
                            ProcessNormalTab(normalGridRoot);
                            processedAsGrid = true;
                            if (playerNumber == 1) coopDebug.P1Status += " | Processed: Flat Grid (Self->0->0)";
                            else coopDebug.P2Status += " | Processed: Flat Grid (Self->0->0)";
                        }
                    }
                }

                if (!processedAsGrid)
                {
                    // 2. If not a flattened grid, check nested/special structures
                    // Check if it's the Waystone stash tab: activeTabAddr -> 0 -> 1 has 16 children (tiers)
                    bool processedAsWaystone = false;
                    var waystonesTabRoot = ResolvePath(activeTabAddr, new int[] { 0, 1 });
                    if (waystonesTabRoot != IntPtr.Zero)
                    {
                        var waystoneOffsets = ReadMemory<UiElementBaseOffset>(waystonesTabRoot);
                        var waystoneKids = ReadStdVector<IntPtr>(waystoneOffsets.ChildrensPtr);
                        if (waystoneKids.Length == 16)
                        {
                            ProcessWaystoneTab(waystoneKids);
                            processedAsWaystone = true;
                            if (playerNumber == 1) coopDebug.P1Status += " | Processed: Waystone Tab (16 tiers)";
                            else coopDebug.P2Status += " | Processed: Waystone Tab (16 tiers)";
                        }
                    }

                    if (!processedAsWaystone)
                    {
                        // Check if it's a Fragment stash tab with tablets in coop mode: activeTabAddr -> 0 -> 0 -> 0 -> 1 has 6 children (pages)
                        var fragmentTabletsRoot = ResolvePath(activeTabAddr, new int[] { 0, 0, 0, 1 });
                        if (fragmentTabletsRoot != IntPtr.Zero)
                        {
                            var fragmentOffsets = ReadMemory<UiElementBaseOffset>(fragmentTabletsRoot);
                            var fragmentKids = ReadStdVector<IntPtr>(fragmentOffsets.ChildrensPtr);
                            if (fragmentKids.Length == 6)
                            {
                                ProcessFragmentTabletsTab(fragmentKids);
                                if (playerNumber == 1) coopDebug.P1Status += " | Processed: Fragment Tab (6 pages)";
                                else coopDebug.P2Status += " | Processed: Fragment Tab (6 pages)";
                            }
                            else
                            {
                                if (playerNumber == 1) coopDebug.P1Status += $" | Failed: Path 0->0->0->1 resolved but has {fragmentKids.Length} children instead of 6";
                                else coopDebug.P2Status += $" | Failed: Path 0->0->0->1 resolved but has {fragmentKids.Length} children instead of 6";
                            }
                        }
                        else
                        {
                            if (playerNumber == 1) coopDebug.P1Status += " | Failed: Not grid, and no nested 0->0->0->1 child found";
                            else coopDebug.P2Status += " | Failed: Not grid, and no nested 0->0->0->1 child found";
                        }
                    }
                }
            }
        }


        private void DrawDebugOverlay()
        {
            if (debugHoveredCurrentElement && debugCurrentAddress != IntPtr.Zero)
            {
                DrawDebugRect(debugCurrentAddress, new Vector4(1f, 1f, 0f, 1f), -1);
            }

            if (debugHoveredAllChildren)
            {
                for (int i = 0; i < debugChildrenAddresses.Count; i++)
                {
                    DrawDebugRect(debugChildrenAddresses[i], new Vector4(1f, 0f, 0f, 1f), i);
                }
            }
            else if (debugHoveredChildIndex >= 0 && debugHoveredChildIndex < debugChildrenAddresses.Count)
            {
                DrawDebugRect(debugChildrenAddresses[debugHoveredChildIndex], new Vector4(0f, 1f, 1f, 1f), debugHoveredChildIndex);
            }
        }

        private void DrawDebugRect(IntPtr address, Vector4 color, int indexLabel)
        {
            if (address == IntPtr.Zero) return;
            try
            {
                if (PluginUiElementReflection.TryGetAbsoluteRect(address, out var pos, out var size) && pos != Vector2.Zero)
                {
                    ImGui.GetForegroundDrawList().AddRect(
                        pos,
                        pos + size,
                        ImGuiHelper.Color(color),
                        0f,
                        ImDrawFlags.RoundCornersNone,
                        3.0f
                    );

                    if (indexLabel >= 0)
                    {
                        ImGui.GetForegroundDrawList().AddText(pos, ImGuiHelper.Color(color), $"{indexLabel}");
                    }
                }
            }
            catch
            {
                // Ignored
            }
        }

        private static bool IsJewelModMatch(string gameModName, Models.JewelMod def)
        {
            if (string.IsNullOrEmpty(gameModName) || def == null) return false;

            string cleanGame = gameModName.ToLowerInvariant();
            string gameModId = (def.GameModId ?? "").ToLowerInvariant();
            string defId = (def.Id ?? "").ToLowerInvariant();
            string defName = (def.Name ?? "").ToLowerInvariant();

            // Category mismatch guards: prevent matching e.g. "Spell Damage" to "Critical Spell Damage"
            bool gameHasCrit = cleanGame.Contains("crit");
            bool defHasCrit = gameModId.Contains("crit") || defName.Contains("crit");
            if (defHasCrit != gameHasCrit) return false;

            bool gameHasSpeed = cleanGame.Contains("speed");
            bool defHasSpeed = gameModId.Contains("speed") || defName.Contains("speed");
            if (defHasSpeed != gameHasSpeed) return false;

            bool gameHasMinion = cleanGame.Contains("minion");
            bool defHasMinion = gameModId.Contains("minion") || defName.Contains("minion") || defId.Contains("minion");
            if (defHasMinion != gameHasMinion) return false;

            bool gameHasCurse = cleanGame.Contains("curse");
            bool defHasCurse = gameModId.Contains("curse") || defName.Contains("curse") || defId.Contains("curse");
            if (defHasCurse != gameHasCurse) return false;

            // Weapon subtype guards: prevent matching weapon-specific mods (e.g. Spear) to generic attack mods
            string[] weaponSubtypes = new[] { "spear", "bow", "crossbow", "mace", "flail", "staff", "quarterstaff", "dagger", "sword", "axe", "wand", "shield", "sceptre" };
            foreach (var wp in weaponSubtypes)
            {
                bool gameHasWp = cleanGame.Contains(wp);
                bool defHasWp = gameModId.Contains(wp) || defId.Contains(wp) || defName.Contains(wp);
                if (gameHasWp != defHasWp) return false;
            }

            // 1. Exact or substring GameModId match
            if (!string.IsNullOrEmpty(gameModId))
            {
                if (cleanGame.Equals(gameModId, StringComparison.OrdinalIgnoreCase) ||
                    cleanGame.Contains(gameModId, StringComparison.OrdinalIgnoreCase) ||
                    gameModId.Contains(cleanGame, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 2. Direct poe2db ID match
            if (!string.IsNullOrEmpty(defId))
            {
                if (cleanGame.Equals(defId, StringComparison.OrdinalIgnoreCase) ||
                    cleanGame.Contains(defId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 3. Mod Title match (e.g. "Sacrificial", "Mystic", "of Annihilating", "of Unmaking", "Combat")
            string modTitle = defName.Split('(')[0].Trim();
            if (modTitle.Length > 2)
            {
                if (cleanGame.Equals(modTitle, StringComparison.OrdinalIgnoreCase) || cleanGame.Contains(modTitle, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string stripPrefix = modTitle.StartsWith("of ", StringComparison.OrdinalIgnoreCase) ? modTitle.Substring(3) : modTitle;
                if (stripPrefix.Length > 2 && (cleanGame.Equals(stripPrefix, StringComparison.OrdinalIgnoreCase) || cleanGame.Contains(stripPrefix, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            // 4. Core mod keyword matching (strip "Jewel" prefix)
            string coreGameMod = cleanGame.StartsWith("jewel") ? cleanGame.Substring(5) : cleanGame;
            string coreGameModId = gameModId.StartsWith("jewel") ? gameModId.Substring(5) : gameModId;

            // Normalize multiplier / damage / bonus synonyms for critical damage matching
            string normCoreGameMod = coreGameMod.Replace("multiplier", "damage").Replace("multi", "damage");
            string normCoreGameModId = coreGameModId.Replace("multiplier", "damage").Replace("multi", "damage");

            if (!string.IsNullOrEmpty(normCoreGameModId) && normCoreGameModId.Length > 2)
            {
                if (normCoreGameMod.Contains(normCoreGameModId, StringComparison.OrdinalIgnoreCase) ||
                    normCoreGameModId.Contains(normCoreGameMod, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 5. Match core game mod phrase against def.Name description
            string cleanDefNameAlpha = System.Text.RegularExpressions.Regex.Replace(defName, @"[^a-z0-9]", "").Replace("multiplier", "damage").Replace("multi", "damage");
            if (normCoreGameMod.Length > 3 && cleanDefNameAlpha.Contains(normCoreGameMod, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private void EvaluateAndHighlightItem(Item item, Vector2 pos, Vector2 size)
        {
            if (item == null) return;

            if (!item.TryGetComponent<Base>(out var baseComponent)) return;

            var name = baseComponent.BaseItemName;
            var path = item.Path;
            var internalNameStr = baseComponent.InternalName;

            bool isWaystone = (!string.IsNullOrEmpty(name) && name.Contains("Waystone")) || path.Contains("MapKey", StringComparison.OrdinalIgnoreCase) || path.Contains("Waystone", StringComparison.OrdinalIgnoreCase);
            bool isTablet = (!string.IsNullOrEmpty(name) && name.Contains("Tablet")) || path.Contains("TowerAugment", StringComparison.OrdinalIgnoreCase) || path.Contains("Tablet", StringComparison.OrdinalIgnoreCase);
            bool isJewel = (!string.IsNullOrEmpty(name) && (name.Contains("Jewel") || name == "Sapphire" || name == "Ruby" || name == "Emerald" || name == "Diamond" || name.Contains("Time-Lost"))) || path.Contains("Metadata/Items/Jewels", StringComparison.OrdinalIgnoreCase) || path.Contains("Jewel", StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(internalNameStr) && internalNameStr.Contains("Jewel", StringComparison.OrdinalIgnoreCase));
            string itemFilterCategory = string.Empty;
            bool isRelicFilter = false;
            bool isItemFilter = !isWaystone && !isTablet && !isJewel && TryGetItemFilterCategory(name, path, out itemFilterCategory, out isRelicFilter);

            if (!isWaystone && !isTablet && !isJewel && !isItemFilter) return;

            if (isWaystone && !Settings.EnableWaystoneManager) return;
            if (isTablet && !Settings.EnableTabletManager) return;
            if (isJewel && !Settings.EnableJewelManager) return;
            Models.ItemCategoryFilterSettings itemFilterCfg = null;
            if (isItemFilter && (Settings.ItemFilterCategories == null || !Settings.ItemFilterCategories.TryGetValue(itemFilterCategory, out itemFilterCfg) || itemFilterCfg == null || !itemFilterCfg.Enabled)) return;

            if (Settings.EnableDebugProbe && !freezeHoveredWaystone)
            {
                var mousePos = ImGui.GetMousePos();
                if (mousePos.X >= pos.X && mousePos.X <= pos.X + size.X &&
                    mousePos.Y >= pos.Y && mousePos.Y <= pos.Y + size.Y)
                {
                    lastHoveredWaystone = item;
                }
            }

            var rarity = GameHelper.RemoteEnums.Rarity.Normal;
            if (item.TryGetComponent<Mods>(out var modsComponent))
            {
                rarity = modsComponent.Rarity;
            }

            if (isWaystone && Settings.HideNormalWaystones && rarity == GameHelper.RemoteEnums.Rarity.Normal) return;

            int tier = 0;
            if (isWaystone)
            {
                var tierMatch = System.Text.RegularExpressions.Regex.Match(name, @"Tier\s*(\d+)");
                if (tierMatch.Success && int.TryParse(tierMatch.Groups[1].Value, out var parsedTier))
                {
                    tier = parsedTier;
                }
                else
                {
                    var pathMatch = System.Text.RegularExpressions.Regex.Match(path, @"Waystone(\d+)");
                    if (pathMatch.Success) int.TryParse(pathMatch.Groups[1].Value, out tier);
                }

                if (tier < Settings.MinTier) return;
            }

            bool isBad = false;
            bool isGood = false;
            bool isGreat = false;
            bool isGod = false;

            int sumRarity = 0;
            int sumPackSize = 0;
            int sumMonstRarity = 0;
            int sumEffect = 0;
            int sumDropChance = 0;
            int revives = 5;
            int explicitModsCount = 0;

            int tabletGoodCount = 0;
            int jewelGoodCount = 0;
            int itemMatchCount = 0;

            if (modsComponent != null)
            {
                explicitModsCount = modsComponent.ExplicitMods.Count;
                revives = Math.Max(0, Math.Min(5, 6 - explicitModsCount));
                var statsFromMods = GetStatsFromMods(modsComponent);
                bool hasDropChance = statsFromMods.TryGetValue(GameStats.map_map_item_drop_chance_positive_percentage_final_from_map, out var rawDropChance);
                bool hasRarity = statsFromMods.TryGetValue(GameStats.map_item_drop_rarity_positive_percentage_final_from_map, out var rawRarity);
                bool hasPackSize = statsFromMods.TryGetValue(GameStats.map_pack_size_positive_percentage_final_from_map, out var rawPackSize);
                bool hasMonsterRarity = statsFromMods.TryGetValue(GameStats.map_number_of_magic_and_rare_packs_positive_percentage_final_and_rare_monster_modifiers_chance_positive_percentage_final_from_map, out var rawMonsterRarity);
                bool hasMonsterEffectiveness = statsFromMods.TryGetValue(GameStats.map_monster_potency_positive_percentage_final_from_map, out var rawMonsterEffectiveness);
                bool hasMemoryStats = hasDropChance || hasRarity || hasPackSize || hasMonsterRarity || hasMonsterEffectiveness;
                if (hasDropChance) sumDropChance = rawDropChance;
                if (hasRarity) sumRarity = rawRarity;
                if (hasPackSize) sumPackSize = rawPackSize;
                if (hasMonsterRarity) sumMonstRarity = rawMonsterRarity;
                if (hasMonsterEffectiveness) sumEffect = rawMonsterEffectiveness;

                int quality = 0;
                var field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    var dict = field.GetValue(item) as System.Collections.Concurrent.ConcurrentDictionary<string, IntPtr>;
                    if (dict != null && dict.TryGetValue("Quality", out var qualityAddr) && qualityAddr != IntPtr.Zero)
                    {
                        TryReadMemory<int>(qualityAddr + 0x18, out quality);
                    }
                }
                sumDropChance += quality;

                var allRawMods = new List<(string name, (float v0, float v1) vals)>();
                allRawMods.AddRange(modsComponent.ImplicitMods);
                allRawMods.AddRange(modsComponent.ExplicitMods);
                allRawMods.AddRange(modsComponent.EnchantMods);

                var matchedJewelPatternIds = new HashSet<string>();

                foreach (var mod in allRawMods)
                {
                    if (string.IsNullOrEmpty(mod.name)) continue;

                    string lowerName = mod.name.ToLowerInvariant();
                    float rawVal = float.IsNaN(mod.vals.v0) ? 0f : mod.vals.v0;
                    if (rawVal == 0f) rawVal = float.IsNaN(mod.vals.v1) ? 0f : mod.vals.v1;
                    int intVal = (int)rawVal;

                    if (lowerName.Contains("revive"))
                    {
                        revives = intVal;
                    }
                    else if (sumPackSize == 0 && (lowerName.Contains("packsize") || lowerName.Contains("pack_size") || lowerName.Contains("pack")))
                    {
                        sumPackSize = intVal;
                    }

                    if (isWaystone)
                    {
                        var def = Data.ModDatabase.AllWaystoneMods
                            .OrderByDescending(d => d.Id.Length)
                            .FirstOrDefault(d => mod.name.Contains(d.Id, StringComparison.OrdinalIgnoreCase));

                        if (def != null)
                        {
                            if (!hasMemoryStats)
                            {
                                sumRarity += def.ItemRarity;
                                sumPackSize += def.PackSize;
                                sumMonstRarity += def.MonsterRarity;
                                sumEffect += def.MonsterEffectiveness;
                                sumDropChance += def.WaystoneDropChance;
                            }

                            if (Settings.BadModPatterns.Contains(def.Id))
                            {
                                isBad = true;
                            }
                            if (Settings.GoodModPatterns.Contains(def.Id))
                            {
                                isGood = true;
                            }
                        }
                    }
                    else if (isTablet)
                    {
                        string tabletType = "Breach Tablet";
                        if (!string.IsNullOrEmpty(name))
                        {
                            if (name.Contains("Breach")) tabletType = "Breach Tablet";
                            else if (name.Contains("Expedition")) tabletType = "Expedition Tablet";
                            else if (name.Contains("Delirium")) tabletType = "Delirium Tablet";
                            else if (name.Contains("Ritual")) tabletType = "Ritual Tablet";
                            else if (name.Contains("Irradiated")) tabletType = "Irradiated Tablet";
                            else if (name.Contains("Overseer")) tabletType = "Overseer Tablet";
                            else if (name.Contains("Abyss")) tabletType = "Abyss Tablet";
                            else if (name.Contains("Temple") || name.Contains("Incursion")) tabletType = "Temple Tablet";
                            else
                            {
                                if (path.Contains("BreachAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Breach Tablet";
                                else if (path.Contains("ExpeditionAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Expedition Tablet";
                                else if (path.Contains("DeliriumAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Delirium Tablet";
                                else if (path.Contains("RitualAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Ritual Tablet";
                                else if (path.Contains("GenericAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Irradiated Tablet";
                                else if (path.Contains("MapBossAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Overseer Tablet";
                                else if (path.Contains("AbyssAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Abyss Tablet";
                                else if (path.Contains("IncursionAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Temple Tablet";
                            }
                        }
                        else
                        {
                            if (path.Contains("BreachAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Breach Tablet";
                            else if (path.Contains("ExpeditionAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Expedition Tablet";
                            else if (path.Contains("DeliriumAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Delirium Tablet";
                            else if (path.Contains("RitualAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Ritual Tablet";
                            else if (path.Contains("GenericAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Irradiated Tablet";
                            else if (path.Contains("MapBossAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Overseer Tablet";
                            else if (path.Contains("AbyssAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Abyss Tablet";
                            else if (path.Contains("IncursionAugment", StringComparison.OrdinalIgnoreCase)) tabletType = "Temple Tablet";
                        }

                        if (Settings.TabletProfiles != null && Settings.TabletProfiles.TryGetValue(tabletType, out var profile))
                        {
                            var def = Data.ModDatabase.AllTabletMods
                                .OrderByDescending(d => d.Id.Length)
                                .FirstOrDefault(d => mod.name.Contains(d.Id, StringComparison.OrdinalIgnoreCase)
                                    || (d.Id.StartsWith("Tower", StringComparison.OrdinalIgnoreCase) && mod.name.Contains(d.Id.Substring(5), StringComparison.OrdinalIgnoreCase)));

                            if (def != null)
                            {
                                bool passesRollCheck = true;
                                if (def.MinRoll != def.MaxRoll && profile.ModRequiredMinRolls.TryGetValue(def.Id, out float reqMin))
                                {
                                    float val0 = float.IsNaN(mod.vals.v0) ? 0f : mod.vals.v0;
                                    float val1 = float.IsNaN(mod.vals.v1) ? 0f : mod.vals.v1;
                                    float val = Math.Abs(val0 != 0f ? val0 : val1);
                                    if (val > 0 && val < reqMin)
                                    {
                                        passesRollCheck = false;
                                    }
                                }

                                if (profile.GodModPatterns.Contains(def.Id) && passesRollCheck)
                                {
                                    isGod = true;
                                }
                                if (profile.BadModPatterns.Contains(def.Id))
                                {
                                    isBad = true;
                                }
                                if (profile.GoodModPatterns.Contains(def.Id) && passesRollCheck)
                                {
                                    isGood = true;
                                    tabletGoodCount++;
                                }
                            }
                        }
                    }
                    else if (isJewel)
                    {
                        // Profile Groups evaluation is handled after raw mods scan
                    }
                }

                if (isWaystone)
                {
                    bool candidate = true;
                    int activeFilters = 0;

                    if (Settings.FilterGreatRarity) { activeFilters++; if (sumRarity < Settings.MinGreatRarity) candidate = false; }
                    if (Settings.FilterGreatPackSize) { activeFilters++; if (sumPackSize < Settings.MinGreatPackSize) candidate = false; }
                    if (Settings.FilterGreatMonstRarity) { activeFilters++; if (sumMonstRarity < Settings.MinGreatMonstRarity) candidate = false; }
                    if (Settings.FilterGreatEffect) { activeFilters++; if (sumEffect < Settings.MinGreatEffect) candidate = false; }
                    if (Settings.FilterGreatDropChance) { activeFilters++; if (sumDropChance < Settings.MinGreatDropChance) candidate = false; }
                    if (Settings.FilterGreatExplicitMods) { activeFilters++; if (explicitModsCount < Settings.MinGreatExplicitMods) candidate = false; }
                    if (Settings.FilterGreatMaxExplicitMods) { activeFilters++; if (explicitModsCount > Settings.MaxGreatExplicitMods) candidate = false; }

                    isGreat = activeFilters > 0 && candidate;
                }
                else if (isTablet)
                {
                    if (isGod || tabletGoodCount >= Settings.MinGoodModsToIgnoreBad)
                    {
                        isBad = false;
                        isGood = true;
                    }

                    if (!isGod && tabletGoodCount < Settings.MinTabletGoodModsToHighlight)
                    {
                        isGood = false;
                    }

                    if (Settings.FilterTabletGreat)
                    {
                        isGreat = isGod || tabletGoodCount >= Settings.MinTabletGoodMods;
                    }
                    itemMatchCount = tabletGoodCount;
                }
                else if (isJewel)
                {
                    string itemPath = path ?? "";
                    string itemName = name ?? "";
                    string combinedInfo = $"{itemName} {internalNameStr} {itemPath}";

                    bool isTimeLost = combinedInfo.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("TimeLost", StringComparison.OrdinalIgnoreCase);

                    string categoryKey = "Sapphire";
                    if (combinedInfo.Contains("Emerald", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("JewelDex", StringComparison.OrdinalIgnoreCase))
                    {
                        categoryKey = isTimeLost ? "Time-Lost Emerald" : "Emerald";
                    }
                    else if (combinedInfo.Contains("Ruby", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("JewelStr", StringComparison.OrdinalIgnoreCase))
                    {
                        categoryKey = isTimeLost ? "Time-Lost Ruby" : "Ruby";
                    }
                    else if (combinedInfo.Contains("Sapphire", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("JewelInt", StringComparison.OrdinalIgnoreCase))
                    {
                        categoryKey = isTimeLost ? "Time-Lost Sapphire" : "Sapphire";
                    }
                    else if (combinedInfo.Contains("Diamond", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("JewelStat", StringComparison.OrdinalIgnoreCase) || combinedInfo.Contains("JewelAll", StringComparison.OrdinalIgnoreCase))
                    {
                        categoryKey = isTimeLost ? "Time-Lost Diamond" : "Diamond";
                    }

                    bool satisfiesAnyGroup = false;

                    if (Settings.JewelCategoryGroups.TryGetValue(categoryKey, out var groupList) && groupList != null && groupList.Count > 0)
                    {
                        foreach (var group in groupList)
                        {
                            if (group.ModPatternIds == null || group.ModPatternIds.Count == 0) continue;

                            int groupMatchCount = 0;
                            var matchedGroupPatternIds = new HashSet<string>();

                            foreach (var mod in allRawMods)
                            {
                                if (string.IsNullOrEmpty(mod.name)) continue;

                                foreach (var patternId in group.ModPatternIds)
                                {
                                    if (matchedGroupPatternIds.Contains(patternId)) continue;

                                    var def = Data.ModDatabase.AllJewelMods.FirstOrDefault(d => d.Id == patternId);
                                    if (def == null) continue;

                                    if (IsJewelModMatch(mod.name, def))
                                    {
                                        bool passesRollCheck = true;
                                        if (def.MinRoll != def.MaxRoll && group.ModRequiredMinRolls != null && group.ModRequiredMinRolls.TryGetValue(def.Id, out float reqMin))
                                        {
                                            float val0 = float.IsNaN(mod.vals.v0) ? 0f : mod.vals.v0;
                                            float val1 = float.IsNaN(mod.vals.v1) ? 0f : mod.vals.v1;
                                            float val = Math.Abs(val0 != 0f ? val0 : val1);
                                            if (val > 0 && val < reqMin) passesRollCheck = false;
                                        }

                                        if (passesRollCheck)
                                        {
                                            matchedGroupPatternIds.Add(patternId);
                                            groupMatchCount++;
                                            break;
                                        }
                                    }
                                }
                            }

                            if (groupMatchCount >= group.MinMatchCount)
                            {
                                satisfiesAnyGroup = true;
                                jewelGoodCount = Math.Max(jewelGoodCount, groupMatchCount);
                                break;
                            }
                        }
                    }
                    else
                    {
                        if (jewelGoodCount >= Settings.MinJewelGoodModsToHighlight)
                        {
                            satisfiesAnyGroup = true;
                        }
                    }

                    isGood = satisfiesAnyGroup;

                    if (Settings.FilterJewelGreat)
                    {
                        isGreat = jewelGoodCount >= Settings.MinJewelGoodMods;
                    }
                    itemMatchCount = jewelGoodCount;
                }
                else if (isItemFilter)
                {
                    if (rarity == GameHelper.RemoteEnums.Rarity.Normal || rarity == GameHelper.RemoteEnums.Rarity.Unique) return;

                    bool rarityAllowed = (rarity == GameHelper.RemoteEnums.Rarity.Magic && itemFilterCfg.AllowMagic)
                                      || (rarity == GameHelper.RemoteEnums.Rarity.Rare && itemFilterCfg.AllowRare);
                    if (!rarityAllowed) return;

                    if (itemFilterCfg.Profiles != null && itemFilterCfg.Profiles.Count > 0 &&
                        Data.ItemModDatabase.ModIdLookupByCategory.TryGetValue(itemFilterCategory, out var modLookup))
                    {
                        foreach (var profile in itemFilterCfg.Profiles)
                        {
                            if (profile == null || !profile.Enabled || profile.ModRules == null || profile.ModRules.Count == 0)
                                continue;

                            var matchedGroupIds = new HashSet<string>(StringComparer.Ordinal);
                            foreach (var mod in modsComponent.ExplicitMods)
                            {
                                if (string.IsNullOrEmpty(mod.name)) continue;
                                if (!modLookup.TryGetValue(mod.name, out var matches)) continue;

                                foreach (var (groupId, modTier) in matches)
                                {
                                    if (profile.ModRules.TryGetValue(groupId, out int minTier) && modTier <= minTier)
                                    {
                                        matchedGroupIds.Add(groupId);
                                    }
                                }
                            }

                            if (matchedGroupIds.Count >= profile.MinMatchingMods)
                            {
                                isGood = true;
                                itemMatchCount = Math.Max(itemMatchCount, matchedGroupIds.Count);
                                if (profile.FilterGreat && matchedGroupIds.Count >= profile.MinGreatMatchingMods)
                                {
                                    isGreat = true;
                                }
                            }
                        }
                    }
                }
            }

            bool passesNumericalFilters = true;
            if (isWaystone)
            {
                if (Settings.FilterMaxRevives && revives > Settings.MaxRevivesAvailable) passesNumericalFilters = false;
                if (Settings.FilterMinItemRarity && sumRarity < Settings.MinItemRarity) passesNumericalFilters = false;
                if (Settings.FilterMaxItemRarity && sumRarity > Settings.MaxItemRarity) passesNumericalFilters = false;
                if (Settings.FilterMinPackSize && sumPackSize < Settings.MinPackSize) passesNumericalFilters = false;
                if (Settings.FilterMaxPackSize && sumPackSize > Settings.MaxPackSize) passesNumericalFilters = false;
                if (Settings.FilterMinMonsterRarity && sumMonstRarity < Settings.MinMonsterRarity) passesNumericalFilters = false;
                if (Settings.FilterMaxMonsterRarity && sumMonstRarity > Settings.MaxMonsterRarity) passesNumericalFilters = false;
                if (Settings.FilterMinMonsterEffectiveness && sumEffect < Settings.MinMonsterEffectiveness) passesNumericalFilters = false;
                if (Settings.FilterMaxMonsterEffectiveness && sumEffect > Settings.MaxMonsterEffectiveness) passesNumericalFilters = false;
                if (Settings.FilterMinWaystoneDropChance && sumDropChance < Settings.MinWaystoneDropChance) passesNumericalFilters = false;
                if (Settings.FilterMaxWaystoneDropChance && sumDropChance > Settings.MaxWaystoneDropChance) passesNumericalFilters = false;
                if (Settings.FilterMinExplicitMods && explicitModsCount < Settings.MinExplicitMods) passesNumericalFilters = false;
                if (Settings.FilterMaxExplicitMods && explicitModsCount > Settings.MaxExplicitMods) passesNumericalFilters = false;
            }

            if ((isTablet || isJewel || isItemFilter) && !isBad && !isGood) return;

            if (isWaystone && Settings.FilterBadModsOnlyOnHighlighted && !passesNumericalFilters) return;

            if (!isBad && !passesNumericalFilters) return;

            float scale = size.X / 52.0f;
            float margin = Settings.BorderMargin * scale; // Adaptive margin for 4K scaling where bounding boxes overlap
            float activeBorderThickness = 0f;

            bool showModBorder = (isWaystone && Settings.ShowModBorder)
                              || (isTablet && Settings.ShowTabletModBorder)
                              || (isJewel && Settings.EnableJewelManager)
                              || (isItemFilter && (isRelicFilter ? Settings.ShowRelicModBorder : Settings.ShowJewelryModBorder));

            if (isTablet && isBad && Settings.DisableBadTabletHighlight)
            {
                return;
            }

            if (showModBorder && (isBad || isGood || passesNumericalFilters))
            {
                Vector4 borderCol = isItemFilter
                    ? (isRelicFilter ? Settings.RelicGoodColor : Settings.JewelryGoodColor)
                    : (isJewel
                        ? (isBad ? Settings.JewelBadColor : Settings.JewelGoodColor)
                        : (isTablet
                            ? (isBad ? Settings.TabletBadColor : Settings.TabletGoodColor)
                            : (isBad ? Settings.BadColor : Settings.GoodColor)));
                float thickness = isBad ? Settings.BorderThickness : Math.Max(1.5f, Settings.BorderThickness - 0.5f);
                int style = isBad ? Settings.FrameStyleBad : Settings.FrameStyleGood;

                activeBorderThickness = thickness;
                float halfThickness = thickness / 2.0f;
                float inset = margin + halfThickness;

                AddStyledRect(ImGui.GetBackgroundDrawList(), pos + new Vector2(inset, inset), pos + size - new Vector2(inset, inset), ImGuiHelper.Color(borderCol), thickness, style);
            }

            if ((isWaystone || isTablet || isJewel || isItemFilter) && Settings.ShowRarityBorder)
            {
                Vector4 rarityCol = rarity switch
                {
                    GameHelper.RemoteEnums.Rarity.Normal => Settings.NormalRarityColor,
                    GameHelper.RemoteEnums.Rarity.Magic => Settings.MagicRarityColor,
                    GameHelper.RemoteEnums.Rarity.Rare => Settings.RareRarityColor,
                    GameHelper.RemoteEnums.Rarity.Unique => new Vector4(1f, 0.5f, 0f, 1f),
                    _ => Settings.NormalRarityColor
                };

                float offset = margin + activeBorderThickness;
                float sizeVal = Settings.RarityIndicatorSize;
                var p0 = pos + new Vector2(size.X - offset - sizeVal, offset);
                var p1 = pos + new Vector2(size.X - offset, offset);
                var p2 = pos + new Vector2(size.X - offset, offset + sizeVal);
                ImGui.GetBackgroundDrawList().AddTriangleFilled(p0, p1, p2, ImGuiHelper.Color(rarityCol));
            }

            if (isGreat)
            {
                float arrowSize = Settings.GreatIndicatorSize * scale;
                float padding = 4.0f * scale;
                float borderPad = activeBorderThickness > 0 ? activeBorderThickness : 0f;
                float totalPadX = margin + borderPad + padding;
                float totalPadY = margin + borderPad + padding;

                Vector2 topTip = Settings.GreatIndicatorPosition switch
                {
                    0 => pos + new Vector2(totalPadX + (arrowSize / 2), totalPadY), // Top-Left
                    1 => pos + new Vector2(size.X - totalPadX - (arrowSize / 2), totalPadY + (Settings.ShowRarityBorder ? Settings.RarityIndicatorSize : 0f)), // Top-Right
                    2 => pos + new Vector2(totalPadX + (arrowSize / 2), size.Y - totalPadY - arrowSize), // Bottom-Left
                    3 => pos + new Vector2(size.X - totalPadX - (arrowSize / 2), size.Y - totalPadY - arrowSize), // Bottom-Right
                    _ => pos + new Vector2(totalPadX + (arrowSize / 2), totalPadY)
                };

                var dl = ImGui.GetBackgroundDrawList();
                Vector4 arrowCol = isItemFilter
                    ? (isRelicFilter ? Settings.RelicColorGreat : Settings.JewelryColorGreat)
                    : (isJewel ? Settings.JewelColorGreat : (isTablet ? Settings.TabletColorGreat : Settings.ColorGreat));
                dl.AddTriangleFilled(topTip, topTip + new Vector2(-arrowSize / 2, arrowSize), topTip + new Vector2(arrowSize / 2, arrowSize), ImGuiHelper.Color(arrowCol));
                dl.AddTriangle(topTip, topTip + new Vector2(-arrowSize / 2, arrowSize), topTip + new Vector2(arrowSize / 2, arrowSize), 0xFF000000, Math.Max(1.0f, 1.5f * scale));
            }

            if (Settings.ShowMatchCountBadge && itemMatchCount > 0 && isGood && (isTablet || isJewel || isItemFilter))
            {
                string badgeText = itemMatchCount.ToString();
                var textSize = ImGui.CalcTextSize(badgeText);
                float padX = 4.0f * scale;
                float padY = 1.5f * scale;
                float edgePad = margin + Math.Max(activeBorderThickness, 1.0f) + 2.0f * scale;

                float boxW = textSize.X + padX * 2f;
                float boxH = textSize.Y + padY * 2f;

                // Place in bottom-left unless GREAT arrow is also in bottom-left
                bool useBottomRight = isGreat && Settings.GreatIndicatorPosition == 2;
                float bx = useBottomRight ? (pos.X + size.X - edgePad - boxW) : (pos.X + edgePad);
                float by = pos.Y + size.Y - edgePad - boxH;

                var dl = ImGui.GetBackgroundDrawList();
                dl.AddRectFilled(new Vector2(bx, by), new Vector2(bx + boxW, by + boxH), 0xC8141414, 3.0f);
                dl.AddText(new Vector2(bx + padX, by + padY), 0xFFFFFFFF, badgeText);
            }
        }

        private void AddStyledRect(ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float thickness, int style)
        {
            if (style == 0)
            {
                dl.AddRect(min, max, color, 3.0f, ImDrawFlags.RoundCornersAll, thickness);
                return;
            }

            float step = (style == 1) ? 10.0f : 4.0f;
            float space = (style == 1) ? 5.0f : 4.0f;

            DrawDashedLine(dl, new Vector2(min.X, min.Y), new Vector2(max.X, min.Y), color, thickness, step, space);
            DrawDashedLine(dl, new Vector2(max.X, min.Y), new Vector2(max.X, max.Y), color, thickness, step, space);
            DrawDashedLine(dl, new Vector2(max.X, max.Y), new Vector2(min.X, max.Y), color, thickness, step, space);
            DrawDashedLine(dl, new Vector2(min.X, max.Y), new Vector2(min.X, min.Y), color, thickness, step, space);
        }

        private void DrawDashedLine(ImDrawListPtr dl, Vector2 start, Vector2 end, uint color, float thickness, float step, float space)
        {
            Vector2 diff = end - start;
            float fullLen = diff.Length();
            if (fullLen <= 0) return;
            Vector2 dir = diff / fullLen;

            float currentLen = 0;
            while (currentLen < fullLen)
            {
                float lineLen = Math.Min(step, fullLen - currentLen);
                dl.AddLine(start + dir * currentLen, start + dir * (currentLen + lineLen), color, thickness);
                currentLen += lineLen + space;
            }
        }

        private void DrawModListUI(string title, List<string> currentList, List<string> targetList, Vector4 color, bool isCurrentlyBad)
        {
            if (!string.IsNullOrEmpty(title))
            {
                ImGui.TextColored(color, title);
            }
            if (currentList.Count == 0) ImGui.TextDisabled(PluginText.T("stashutility.list_empty", "   (List empty)"));

            for (int i = 0; i < currentList.Count; i++)
            {
                string id = currentList[i];
                var defW = Data.ModDatabase.AllWaystoneMods.FirstOrDefault(m => m.Id == id);
                var defT = Data.ModDatabase.AllTabletMods.FirstOrDefault(m => m.Id == id);
                string name = defW?.Name ?? defT?.Name ?? id;

                ImGui.PushID(title + id);
                if (ImGui.SmallButton("X"))
                {
                    currentList.RemoveAt(i);
                    SaveSettings();
                    ImGui.PopID();
                    break;
                }
                ImGui.SameLine();

                string moveLabel = isCurrentlyBad ? "-> Good" : "-> Bad";
                if (ImGui.SmallButton(moveLabel))
                {
                    targetList.Add(id);
                    currentList.RemoveAt(i);
                    SaveSettings();
                    ImGui.PopID();
                    break;
                }
                ImGui.SameLine();
                ImGui.TextWrapped(name.Replace("%", "%%"));
                ImGui.PopID();
            }
        }

        private List<string> GetWaystoneModLines(Item item)
        {
            var lines = new List<string>();
            if (item == null) return lines;

            if (item.TryGetComponent<Mods>(out var modsComponent))
            {
                AddModGroup(lines, modsComponent.ImplicitMods);
                AddModGroup(lines, modsComponent.ExplicitMods);
                AddModGroup(lines, modsComponent.EnchantMods);
            }

            if (item.TryGetComponent<ObjectMagicProperties>(out var magicProps))
            {
                AddModGroup(lines, magicProps.Mods);
            }

            return lines;
        }

        private void AddModGroup(List<string> lines, List<(string name, (float value0, float value1) values)> mods)
        {
            foreach (var (name, values) in mods)
            {
                var formatted = FormatModLine(name, values);
                if (!string.IsNullOrWhiteSpace(formatted))
                {
                    lines.Add(formatted);
                }
            }
        }

        private string FormatModLine(string template, (float value0, float value1) values)
        {
            if (string.IsNullOrWhiteSpace(template)) return string.Empty;

            var translatedTemplate = TranslateModName(template);
            var line = translatedTemplate;

            if (!float.IsNaN(values.value0))
            {
                float val0 = values.value0;
                if (val0 < 0 && translatedTemplate != template && (translatedTemplate.Contains("less", StringComparison.OrdinalIgnoreCase) || translatedTemplate.Contains("reduced", StringComparison.OrdinalIgnoreCase)))
                {
                    val0 = Math.Abs(val0);
                }

                line = line.Replace("{0}", FormatNumber(val0), StringComparison.Ordinal);
                if (!float.IsNaN(values.value1))
                {
                    float val1 = values.value1;
                    if (val1 < 0 && translatedTemplate != template && (translatedTemplate.Contains("less", StringComparison.OrdinalIgnoreCase) || translatedTemplate.Contains("reduced", StringComparison.OrdinalIgnoreCase)))
                    {
                        val1 = Math.Abs(val1);
                    }
                    line = line.Replace("{1}", FormatNumber(val1), StringComparison.Ordinal);
                }
            }

            return line.Trim();
        }

        private string FormatNumber(float value)
        {
            if (Math.Abs(value - MathF.Round(value)) < 0.001f)
            {
                return ((int)MathF.Round(value)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        private Dictionary<GameStats, int> GetStatsFromMods(Mods modsComponent)
        {
            var stats = new Dictionary<GameStats, int>();
            if (modsComponent == null || modsComponent.Address == IntPtr.Zero)
            {
                return stats;
            }

            try
            {
                var data = ReadMemory<GameOffsets.Objects.Components.ModsOffsets>(modsComponent.Address);
                var mystats = ReadStdVector<GameOffsets.Objects.Components.StatArrayStruct>(data.Details0.StatsFromMods);
                foreach (var newStat in mystats)
                {
                    stats[(GameStats)newStat.key] = newStat.value;
                }
            }
            catch
            {
                // Ignored
            }

            return stats;
        }

        private static int ExtractFirstNumber(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var match = System.Text.RegularExpressions.Regex.Match(text, @"\d+");
            if (match.Success && int.TryParse(match.Value, out var val))
            {
                return val;
            }
            return 0;
        }

        private const int UiElementItemAddressOffset = 0x4E0;

        private IntPtr GetItemAddressFromElement(IntPtr elementAddr)
        {
            if (elementAddr == IntPtr.Zero) return IntPtr.Zero;

            if (TryReadMemory<IntPtr>(elementAddr + UiElementItemAddressOffset, out var cand) &&
                IsValidItemEntity(cand))
            {
                return cand;
            }

            return IntPtr.Zero;
        }

        private bool IsValidItemEntity(IntPtr address)
        {
            return PluginUiElementReflection.TryValidateItemAddress(address, out _, out _);
        }

        private Item ReadFreshItem(IntPtr itemAddress)
        {
            if (itemAddress == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return Activator.CreateInstance(
                    typeof(Item),
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new object[] { itemAddress },
                    null) as Item;
            }
            catch
            {
                return null;
            }
        }

        private IntPtr ResolvePath(IntPtr root, int[] path)
        {
            if (root == IntPtr.Zero)
            {
                if (Settings.EnableDebugProbe)
                {
                    lock (probeLog)
                    {
                        probeLog.Clear();
                        probeLog.Add("Root address is Zero");
                    }
                }
                return IntPtr.Zero;
            }

            var current = root;

            if (Settings.EnableDebugProbe)
            {
                lock (probeLog)
                {
                    probeLog.Clear();
                    probeLog.Add($"Root: 0x{current.ToInt64():X}");
                }
            }

            for (int i = 0; i < path.Length; i++)
            {
                var idx = path[i];
                var off = ReadMemory<UiElementBaseOffset>(current);
                var kids = ReadStdVector<IntPtr>(off.ChildrensPtr);

                if (Settings.EnableDebugProbe)
                {
                    lock (probeLog)
                    {
                        probeLog.Add($"Step {i} [Index {idx}]: parent 0x{current.ToInt64():X} has {kids.Length} children");
                    }
                }

                if (idx < 0 || idx >= kids.Length)
                {
                    if (Settings.EnableDebugProbe)
                    {
                        lock (probeLog)
                        {
                            probeLog.Add($"Error: Index {idx} out of range (0..{kids.Length - 1})");
                        }
                    }
                    return IntPtr.Zero;
                }

                current = kids[idx];
                if (current == IntPtr.Zero)
                {
                    if (Settings.EnableDebugProbe)
                    {
                        lock (probeLog)
                        {
                            probeLog.Add($"Error: Child at index {idx} is null");
                        }
                    }
                    return IntPtr.Zero;
                }
            }

            if (Settings.EnableDebugProbe)
            {
                lock (probeLog)
                {
                    probeLog.Add($"Success: Resolved to 0x{current.ToInt64():X}");
                }
            }

            return current;
        }

        private bool InitReflection()
        {
            try
            {
                var handleProp = Core.Process.GetType().GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                this.handleObj = handleProp?.GetValue(Core.Process);
                if (this.handleObj == null) return false;

                var methods = this.handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                this.readStdWStringMethod = methods.First(m => m.Name == "ReadStdWString" && m.GetParameters().Length == 1);
                this.uiParentsObj          = PluginUiElementReflection.CreateParents("p1");
                this.uiParentsObjP2        = PluginUiElementReflection.CreateParents("p2");
                this.currentUiParentsObj   = this.uiParentsObj;
                
                var uiParentsType = PluginUiElementReflection.UiElementParentsType;
                if (uiParentsType != null)
                {
                    this.updateCacheMethod = uiParentsType.GetMethod("UpdateAllParentsParallel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                
                return true;
            }
            catch
            {
                return false;
            }
        }

        private T ReadMemory<T>(IntPtr address) where T : unmanaged
        {
            if (!readMemoryMethods.TryGetValue(typeof(T), out var method))
            {
                var genericMethod = this.handleObj.GetType()
                    .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .First(m => m.Name == "ReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 1);
                method = genericMethod.MakeGenericMethod(typeof(T));
                readMemoryMethods[typeof(T)] = method;
            }
            return (T)method.Invoke(this.handleObj, new object[] { address });
        }

        private bool TryReadMemory<T>(IntPtr address, out T result) where T : unmanaged
        {
            try
            {
                if (!tryReadMemoryMethods.TryGetValue(typeof(T), out var method))
                {
                    var genericMethod = this.handleObj.GetType()
                        .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                        .First(m => m.Name == "TryReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 2);
                    genericMethod = genericMethod.MakeGenericMethod(typeof(T));
                    tryReadMemoryMethods[typeof(T)] = genericMethod;
                }

                var args = new object[] { address, default(T) };
                var success = (bool)method.Invoke(this.handleObj, args);
                result = (T)args[1];
                return success;
            }
            catch
            {
                result = default;
                return false;
            }
        }

        private T[] ReadStdVector<T>(StdVector nativeContainer) where T : unmanaged
        {
            if (!readStdVectorMethods.TryGetValue(typeof(T), out var method))
            {
                var genericMethod = this.handleObj.GetType()
                    .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .First(m => m.Name == "ReadStdVector" && m.IsGenericMethod);
                method = genericMethod.MakeGenericMethod(typeof(T));
                readStdVectorMethods[typeof(T)] = method;
            }
            return (T[])method.Invoke(this.handleObj, new object[] { nativeContainer });
        }

        private string ReadStdWString(StdWString nativeContainer)
        {
            try
            {
                return this.readStdWStringMethod!.Invoke(this.handleObj, new object[] { nativeContainer }) as string ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }


        private void DrawStringList(List<string> list)
        {
            int toRemove = -1;
            for (int i = 0; i < list.Count; i++)
            {
                var val = list[i];
                ImGui.PushID(i);
                if (ImGui.InputText("##val", ref val, 128))
                {
                    list[i] = val;
                }
                ImGui.SameLine();
                if (ImGui.Button("Remove"))
                {
                    toRemove = i;
                }
                ImGui.PopID();
            }

            if (toRemove >= 0)
            {
                list.RemoveAt(toRemove);
            }

        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private void DumpUiTreeToFile(IntPtr address)
        {
            if (address == IntPtr.Zero) return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"UI Tree Dump from root: 0x{address.ToInt64():X}");
            DumpUiTreeRecursive(address, "", 0, sb);
            
            try
            {
                var dir = Path.Combine(DllDirectory, "config");
                Directory.CreateDirectory(dir);
                var filepath = Path.Combine(dir, "ui_tree_dump.txt");
                File.WriteAllText(filepath, sb.ToString());
                Console.WriteLine($"[StashUtility] Dumped UI tree to {filepath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[StashUtility] Failed to dump UI tree: {ex}");
            }
        }

        private void DumpUiTreeRecursive(IntPtr address, string prefix, int depth, System.Text.StringBuilder sb)
        {
            if (address == IntPtr.Zero || depth > 8) return;

            var off = ReadMemory<UiElementBaseOffset>(address);
            var kids = ReadStdVector<IntPtr>(off.ChildrensPtr);
            
            sb.AppendLine($"{prefix}Addr: 0x{address.ToInt64():X}, Vis: {UiElementBaseFuncs.IsVisibleChecker(off.Flags)}, Kids: {kids.Length}, Size: <{off.UnscaledSize.X},{off.UnscaledSize.Y}>");

            // Look for any string starting with "Metadata/" by dereferencing pointers
            for (int offset = 0; offset + 8 <= 0x800; offset += 8)
            {
                if (TryReadMemory<IntPtr>(address + offset, out var cand))
                {
                    if (cand != IntPtr.Zero && (ulong)cand.ToInt64() >= 0x10000 && (ulong)cand.ToInt64() <= 0x7FFFFFFFFFFF)
                    {
                        if (TryReadMemory<IntPtr>(cand + 0x08, out var detailsPtr))
                        {
                            if (detailsPtr != IntPtr.Zero && (ulong)detailsPtr.ToInt64() >= 0x10000 && (ulong)detailsPtr.ToInt64() <= 0x7FFFFFFFFFFF)
                            {
                                if (TryReadMemory<StdWString>(detailsPtr + 0x08, out var nativeContainer))
                                {
                                    var path = ReadStdWString(nativeContainer);
                                    if (path != null && path.StartsWith("Metadata/", StringComparison.Ordinal))
                                    {
                                        sb.AppendLine($"{prefix}  ==> Found Metadata Pointer at offset 0x{offset:X}: Entity=0x{cand.ToInt64():X}, Details=0x{detailsPtr.ToInt64():X}, Path={path}");
                                    }
                                }
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < kids.Length; i++)
            {
                DumpUiTreeRecursive(kids[i], prefix + $"  [{i}] ", depth + 1, sb);
            }
        }

        private static bool hasClearedDumpFile = false;
        private void DumpAllWaystonesMemory(Item item)
        {
            if (item == null) return;
            try
            {
                var dir = Path.Combine(DllDirectory, "config");
                Directory.CreateDirectory(dir);
                var dumpPath = Path.Combine(dir, "waystone_memory_dump.txt");
                if (!hasClearedDumpFile)
                {
                    if (File.Exists(dumpPath)) File.Delete(dumpPath);
                    hasClearedDumpFile = true;
                }

                var lines = new List<string>();
                lines.Add($"=== WAYSTONE MEMORY DUMP: {DateTime.Now} ===");

                if (item.TryGetComponent<Base>(out var baseComponent))
                {
                    lines.Add($"Item Name: {baseComponent.BaseItemName}");
                }
                lines.Add($"Item Path: {item.Path}");

                // Reflect componentAddresses to see what components are actually there
                var field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    var dict = field.GetValue(item) as System.Collections.Concurrent.ConcurrentDictionary<string, IntPtr>;
                    if (dict != null)
                    {
                        lines.Add("Available Components:");
                        foreach (var kv in dict)
                        {
                            lines.Add($"  - {kv.Key} at 0x{kv.Value.ToInt64():X}");
                        }

                        if (dict.TryGetValue("Map", out var mapAddr) && mapAddr != IntPtr.Zero)
                        {
                            lines.Add("Map Component Hex Dump (0x80 bytes):");
                            for (int offset = 0; offset < 0x80; offset += 8)
                            {
                                TryReadMemory<long>(mapAddr + offset, out var val64);
                                TryReadMemory<int>(mapAddr + offset, out var val32_1);
                                TryReadMemory<int>(mapAddr + offset + 4, out var val32_2);
                                lines.Add($"  +0x{offset:X2}: {val64:X16} | int32: {val32_1}, {val32_2}");
                            }

                            TryReadMemory<IntPtr>(mapAddr + 0x10, out var detailsAddr);
                            lines.Add($"Map Component Details Pointer: 0x{detailsAddr.ToInt64():X}");
                            if (detailsAddr != IntPtr.Zero)
                            {
                                lines.Add("Map Component Details Hex Dump (0x80 bytes):");
                                for (int offset = 0; offset < 0x80; offset += 8)
                                {
                                    TryReadMemory<long>(detailsAddr + offset, out var val64);
                                    TryReadMemory<int>(detailsAddr + offset, out var val32_1);
                                    TryReadMemory<int>(detailsAddr + offset + 4, out var val32_2);
                                    lines.Add($"  Details +0x{offset:X2}: {val64:X16} | int32: {val32_1}, {val32_2}");
                                }
                            }
                        }

                        if (dict.TryGetValue("LocalStats", out var localStatsAddr) && localStatsAddr != IntPtr.Zero)
                        {
                            lines.Add("LocalStats Component Hex Dump (0x80 bytes):");
                            for (int offset = 0; offset < 0x80; offset += 8)
                            {
                                TryReadMemory<long>(localStatsAddr + offset, out var val64);
                                TryReadMemory<int>(localStatsAddr + offset, out var val32_1);
                                TryReadMemory<int>(localStatsAddr + offset + 4, out var val32_2);
                                lines.Add($"  +0x{offset:X2}: {val64:X16} | int32: {val32_1}, {val32_2}");
                            }
                        }

                        if (dict.TryGetValue("Quality", out var qualityAddr) && qualityAddr != IntPtr.Zero)
                        {
                            lines.Add("Quality Component Hex Dump (0x40 bytes):");
                            for (int offset = 0; offset < 0x40; offset += 8)
                            {
                                TryReadMemory<long>(qualityAddr + offset, out var val64);
                                TryReadMemory<int>(qualityAddr + offset, out var val32_1);
                                TryReadMemory<int>(qualityAddr + offset + 4, out var val32_2);
                                lines.Add($"  +0x{offset:X2}: {val64:X16} | int32: {val32_1}, {val32_2}");
                            }
                        }
                    }
                }

                if (item.TryGetComponent<Mods>(out var modsComp))
                {
                    lines.Add($"Rarity: {modsComp.Rarity}");
                    lines.Add("Implicit Mods:");
                    foreach (var m in modsComp.ImplicitMods)
                    {
                        lines.Add($"  - {m.name}: values = ({m.values.value0}, {m.values.value1})");
                    }
                    lines.Add("Explicit Mods:");
                    foreach (var m in modsComp.ExplicitMods)
                    {
                        lines.Add($"  - {m.name}: values = ({m.values.value0}, {m.values.value1})");
                    }
                    lines.Add("Mods StatsFromMods:");
                    var statsFromMods = GetStatsFromMods(modsComp);
                    foreach (var stat in statsFromMods)
                    {
                        lines.Add($"  - {stat.Key} ({(int)stat.Key}) = {stat.Value}");
                    }
                }

                if (item.TryGetComponent<ObjectMagicProperties>(out var omp))
                {
                    lines.Add("ObjectMagicProperties ModStats:");
                    foreach (var stat in omp.ModStats)
                    {
                        lines.Add($"  - {stat.Key} ({(int)stat.Key}) = {stat.Value}");
                    }
                }

                lines.Add("=========================================\n");

                File.AppendAllLines(dumpPath, lines);
            }
            catch
            {
            }
        }

        private static Dictionary<string, string> MapModTranslations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private class ModsData
        {
            [JsonProperty("DatabaseMods")]
            public List<string> DatabaseMods { get; set; } = new();

            [JsonProperty("Translations")]
            public Dictionary<string, string> Translations { get; set; } = new();
        }

        private static string TranslateModName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return string.Empty;

            // Strip trailing numbers/digits (e.g. MapPlayerRecoveryRate3 -> MapPlayerRecoveryRate)
            string cleanKey = rawName;
            while (cleanKey.Length > 0 && char.IsDigit(cleanKey[cleanKey.Length - 1]))
            {
                cleanKey = cleanKey.Substring(0, cleanKey.Length - 1);
            }

            if (MapModTranslations.TryGetValue(cleanKey, out var translated))
            {
                return translated;
            }

            // Fallback: just return the rawName
            return rawName;
        }

        private static readonly System.Text.RegularExpressions.Regex RangeRegex = 
            new System.Text.RegularExpressions.Regex(@"\([^)]*\)", System.Text.RegularExpressions.RegexOptions.Compiled);
        
        private static readonly System.Text.RegularExpressions.Regex DigitsRegex = 
            new System.Text.RegularExpressions.Regex(@"\d+", System.Text.RegularExpressions.RegexOptions.Compiled);
        
        private static readonly System.Text.RegularExpressions.Regex CleanRegex = 
            new System.Text.RegularExpressions.Regex(@"[^a-zA-Z%\s]", System.Text.RegularExpressions.RegexOptions.Compiled);
        
        private static readonly System.Text.RegularExpressions.Regex SpacesRegex = 
            new System.Text.RegularExpressions.Regex(@"\s+", System.Text.RegularExpressions.RegexOptions.Compiled);

        private string NormalizeForMatching(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            
            // Remove ranges in parentheses like (36-40) or (-8--6)
            var result = RangeRegex.Replace(input, "");
            
            // Remove digits
            result = DigitsRegex.Replace(result, "");
            
            // Remove everything except letters, % and whitespace
            result = CleanRegex.Replace(result, "");
            
            // Normalize spaces to single spaces and lowercase
            result = SpacesRegex.Replace(result, " ").Trim().ToLowerInvariant();
            
            return result;
        }

        private static bool IsGeneralMod(Models.TabletMod m)
        {
            return !m.Id.Contains("Breach", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Expedition", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Delirium", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Abyss", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Incursion", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Ritual", StringComparison.OrdinalIgnoreCase)
                && !m.Id.Contains("Irradiated", StringComparison.OrdinalIgnoreCase);
        }

        private void DrawModConfigRow(TabletProfile profile, string tabId, Models.TabletMod mod)
        {
            bool isGood = profile.GoodModPatterns.Contains(mod.Id);
            bool isBad = profile.BadModPatterns.Contains(mod.Id);
            bool isGod = profile.GodModPatterns.Contains(mod.Id);

            ImGui.PushID($"tabmod_{tabId}_{mod.Id}");

            bool DrawTagToggle(string label, bool active, Vector4 activeBg, Vector4 activeCol, string tooltip)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, active ? activeBg : new Vector4(0.18f, 0.19f, 0.25f, 0.9f));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, active ? activeBg : new Vector4(0.25f, 0.27f, 0.35f, 1.0f));
                ImGui.PushStyleColor(ImGuiCol.Text, active ? activeCol : ColMuted);
                bool clicked = ImGui.SmallButton(label);
                ImGui.PopStyleColor(3);
                ImGuiHelper.ToolTip(tooltip);
                return clicked;
            }

            if (DrawTagToggle("G", isGood, new Vector4(0.15f, 0.36f, 0.22f, 1f), ColSuccess, "Mark as Good mod"))
            {
                if (!isGood) { profile.GoodModPatterns.Add(mod.Id); profile.BadModPatterns.Remove(mod.Id); profile.GodModPatterns.Remove(mod.Id); }
                else { profile.GoodModPatterns.Remove(mod.Id); }
                SaveSettings();
                isGood = !isGood;
            }
            ImGui.SameLine(0f, 3f);

            if (DrawTagToggle("B", isBad, new Vector4(0.42f, 0.16f, 0.16f, 1f), ColDanger, "Mark as Bad mod"))
            {
                if (!isBad) { profile.BadModPatterns.Add(mod.Id); profile.GoodModPatterns.Remove(mod.Id); profile.GodModPatterns.Remove(mod.Id); }
                else { profile.BadModPatterns.Remove(mod.Id); }
                SaveSettings();
                isBad = !isBad;
            }
            ImGui.SameLine(0f, 3f);

            if (DrawTagToggle("God", isGod, new Vector4(0.40f, 0.32f, 0.12f, 1f), ColGold, PluginText.T("stashutility.tablet.god_tooltip", "A God mod immediately flags the tablet as Good/Great, ignoring any Bad mods.")))
            {
                if (!isGod) { profile.GodModPatterns.Add(mod.Id); profile.GoodModPatterns.Remove(mod.Id); profile.BadModPatterns.Remove(mod.Id); }
                else { profile.GodModPatterns.Remove(mod.Id); }
                SaveSettings();
                isGod = !isGod;
            }

            ImGui.SameLine(0f, 8f);
            if (isGod) ImGui.PushStyleColor(ImGuiCol.Text, ColGold);
            else if (isGood) ImGui.PushStyleColor(ImGuiCol.Text, ColSuccess);
            else if (isBad) ImGui.PushStyleColor(ImGuiCol.Text, ColDanger);

            ImGui.TextWrapped(mod.Name.Replace("%", "%%"));

            if (isGod || isGood || isBad)
            {
                ImGui.PopStyleColor();
            }

            if ((isGood || isGod) && mod.MinRoll != mod.MaxRoll)
            {
                if (!profile.ModRequiredMinRolls.ContainsKey(mod.Id))
                    profile.ModRequiredMinRolls[mod.Id] = mod.MinRoll;
                float requiredRoll = profile.ModRequiredMinRolls[mod.Id];
                ImGui.Indent(24f);
                int intRoll = (int)requiredRoll;
                ImGui.SetNextItemWidth(Math.Max(110f, ImGui.GetContentRegionAvail().X - 95f));
                string formatStr = mod.Name.Contains("%") ? "%d%%" : "%d";
                if (ImGui.SliderInt("Req. Min Roll##min", ref intRoll, (int)mod.MinRoll, (int)mod.MaxRoll, formatStr))
                {
                    profile.ModRequiredMinRolls[mod.Id] = (float)intRoll;
                    SaveSettings();
                }
                ImGui.Unindent(24f);
            }

            ImGui.Dummy(new Vector2(0f, 2f));
            ImGui.PopID();
        }
    }
}
