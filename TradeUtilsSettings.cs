using System;
using System.Collections.Generic;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;
using ImGuiNET;
using Newtonsoft.Json;
using System.Numerics;
using System.Windows.Forms;
using TradeUtils.Utility;

namespace TradeUtils;

[Submenu(CollapsedByDefault = false)]
public class TradeUtilsSettings : ISettings
{
    public TradeUtilsSettings()
    {
        LiveSearch = new LiveSearchSubSettings();
        LowerPrice = new LowerPriceSubSettings();
    }

    public ToggleNode Enable { get; set; } = new ToggleNode(true);

    [Submenu(CollapsedByDefault = true)]
    [Menu("LiveSearch Settings")]
    public LiveSearchSubSettings LiveSearch { get; set; }

    [Submenu(CollapsedByDefault = true)]
    [Menu("LowerPrice Settings")]
    public LowerPriceSubSettings LowerPrice { get; set; }
}

// ==================== LIVESEARCH SUB-PLUGIN SETTINGS ====================
[Submenu(CollapsedByDefault = false)]
public class LiveSearchSubSettings
{
    public LiveSearchSubSettings()
    {
        GroupsConfig = new GroupsRenderer(this);
        SessionIdConfig = new SessionIdRenderer(this);
    }

    // ===== MAIN SETTINGS =====
    [Menu("Enable LiveSearch", "Enable or disable the LiveSearch sub-plugin")]
    public ToggleNode Enable { get; set; } = new ToggleNode(true);

    [Menu("Debug Mode", "Enable detailed logging for debugging")]
    public ToggleNode DebugMode { get; set; } = new ToggleNode(false);

    [Menu("Show GUI", "Display the graphical user interface")]
    public ToggleNode ShowGui { get; set; } = new ToggleNode(true);

    [Menu("Play Sound", "Enable sound alerts for new items")]
    public ToggleNode PlaySound { get; set; } = new ToggleNode(true);

    [Menu("Travel Hotkey", "Key to initiate travel action")]
    public HotkeyNode TravelHotkey { get; set; } = new HotkeyNode(Keys.None);

    [Menu("Stop All Hotkey", "Key to force stop all searches")]
    public HotkeyNode StopAllHotkey { get; set; } = new HotkeyNode(Keys.None);

    [IgnoreMenu]
    public TextNode SessionId { get; set; } = new TextNode("");

    // Secure session ID storage - not serialized to JSON
    [JsonIgnore]
    public string SecureSessionId
    {
        get => EncryptedSettings.GetSecureSessionId();
        set => EncryptedSettings.StoreSecureSessionId(value);
    }

    [Menu("Session ID", "Session ID for authentication (hidden)")]
    public SessionIdRenderer SessionIdConfig { get; set; }

    [Submenu(RenderMethod = nameof(Render))]
    public class SessionIdRenderer
    {
        private readonly LiveSearchSubSettings _parent;
        private string _sessionIdBuffer = "";
        private bool _sessionIdUpdated = false;

        public SessionIdRenderer(LiveSearchSubSettings parent)
        {
            _parent = parent;
        }

        public void Render()
        {
            // Initialize buffer from stored value if empty
            if (string.IsNullOrEmpty(_sessionIdBuffer))
            {
                // Try secure storage first, then fallback to regular TextNode
                _sessionIdBuffer = _parent.SecureSessionId ?? "";
                if (string.IsNullOrEmpty(_sessionIdBuffer))
                {
                    _sessionIdBuffer = _parent.SessionId.Value ?? "";
                    // If found in regular storage, migrate to secure
                    if (!string.IsNullOrEmpty(_sessionIdBuffer))
                    {
                        _parent.SecureSessionId = _sessionIdBuffer;
                    }
                }
            }

        ImGui.Text("Session ID:");
        ImGui.SameLine();
        if (ImGui.InputText("##SessionId", ref _sessionIdBuffer, 100, ImGuiInputTextFlags.Password))
        {
            if (!_sessionIdUpdated)
            {
                _parent.SessionId.Value = _sessionIdBuffer;
                _parent.SecureSessionId = _sessionIdBuffer;
                _sessionIdUpdated = true;
            }
        }

        if (!ImGui.IsItemActive())
        {
            _sessionIdUpdated = false;
        }
        }
    }

    // ===== SUBSECTIONS =====
    [Menu("Search Settings")]
    public SearchSettingsSubMenu SearchSettings { get; set; } = new SearchSettingsSubMenu();

    [Menu("Auto Features")]
    public AutoFeaturesSubMenu AutoFeatures { get; set; } = new AutoFeaturesSubMenu();

    [Menu("Fast Mode")]
    public FastModeSubMenu FastMode { get; set; } = new FastModeSubMenu();

    [Menu("Rate Limiting")]
    public RateLimitingSubMenu RateLimiting { get; set; } = new RateLimitingSubMenu();

    // ===== INTERNAL SETTINGS =====
    [JsonIgnore]
    public Vector2 WindowPosition { get; set; } = new Vector2(10, 800);

    public List<SearchGroup> Groups { get; set; } = new List<SearchGroup>();

    [JsonIgnore]
    public GroupsRenderer GroupsConfig { get; set; }

    // Cancel with right click is now always enabled (removed setting)

    [Submenu(RenderMethod = nameof(Render))]
    public class GroupsRenderer
    {
        private readonly LiveSearchSubSettings _parent;
        private readonly Dictionary<string, string> _groupNameBuffers = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _searchNameBuffers = new Dictionary<string, string>();

        // Reference to the plugin instance for calling methods
        public TradeUtils PluginInstance { get; set; }

        public GroupsRenderer(LiveSearchSubSettings parent)
        {
            _parent = parent;
        }

        private static void HelpMarker(string desc)
        {
            if (!string.IsNullOrEmpty(desc))
            {
                ImGui.SameLine();
                ImGui.TextDisabled("(?)");
                if (ImGui.BeginItemTooltip())
                {
                    ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35.0f);
                    ImGui.TextUnformatted(desc);
                    ImGui.PopTextWrapPos();
                    ImGui.EndTooltip();
                }
            }
        }

        public void Render()
        {
            ImGui.Text("Groups:");
            HelpMarker("💡 Tip: Shift+Click group or search names to quickly toggle enable/disable");
            ImGui.Separator();
            var tempGroups = new List<SearchGroup>(_parent.Groups);
            for (int i = 0; i < tempGroups.Count; i++)
            {
                var group = tempGroups[i];
                var groupIdKey = $"group{i}";
                if (!_groupNameBuffers.ContainsKey(groupIdKey))
                {
                    _groupNameBuffers[groupIdKey] = group.Name.Value;
                }
                var groupNameBuffer = _groupNameBuffers[groupIdKey];
                groupNameBuffer = group.Name.Value; // Sync buffer with current value

                bool groupEnabled = group.Enable.Value;
                bool isOpen = ImGui.CollapsingHeader($"Group##group{i}"); // Static ID for header

                // Handle shift-click on the header
                if (ImGui.IsItemClicked(ImGuiMouseButton.Left) && ImGui.GetIO().KeyShift)
                {
                    group.Enable.Value = !group.Enable.Value;
                    groupEnabled = group.Enable.Value; // Update local state immediately
                }

                ImGui.SameLine();

                // Simple ON/OFF text with color
                if (groupEnabled)
                {
                    ImGui.TextColored(new Vector4(0.0f, 1.0f, 0.0f, 1.0f), "[ON]"); // Green ON for enabled
                }
                else
                {
                    ImGui.TextColored(new Vector4(1.0f, 0.0f, 0.0f, 1.0f), "[OFF]"); // Red OFF for disabled
                }

                ImGui.SameLine();
                ImGui.Text(group.Name.Value); // Display dynamic name

                if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                {
                    ImGui.OpenPopup($"RemoveGroupContext{i}");
                }
                if (ImGui.BeginPopup($"RemoveGroupContext{i}"))
                {
                    if (ImGui.Selectable("Remove Group"))
                    {
                        tempGroups.RemoveAt(i);
                        _groupNameBuffers.Remove(groupIdKey);
                        i--;
                    }
                    ImGui.EndPopup();
                }
                if (isOpen)
                {
                    ImGui.Indent();
                    if (ImGui.InputText($"Name##group{i}", ref groupNameBuffer, 100))
                    {
                        group.Name.Value = groupNameBuffer; // Update dynamically as they type
                    }
                    var enableGroup = group.Enable.Value;
                    ImGui.Checkbox($"Enable##group{i}", ref enableGroup);
                    group.Enable.Value = enableGroup;
                    HelpMarker("Enable or disable this group; right-click header to delete group");
                    var url = group.TradeUrl.Value.Trim();
                    string urlBuffer = url;
                    if (ImGui.InputText($"Add from URL##group{i}", ref urlBuffer, 100))
                    {
                        group.TradeUrl.Value = urlBuffer;
                    }
                    HelpMarker("Enter a trade search URL to add searches");
                    if (ImGui.Button($"Add Search from URL##group{i}"))
                    {
                        if (string.IsNullOrWhiteSpace(urlBuffer))
                        {
                            ImGui.TextColored(new Vector4(1.0f, 0.0f, 0.0f, 1.0f), "Error: URL cannot be empty.");
                        }
                        else
                        {
                            Uri uri;
                            try
                            {
                                uri = new Uri(urlBuffer.StartsWith("http") ? urlBuffer : $"https://www.pathofexile.com/trade2/search/poe2/Rise%20of%20the%20Abyssal/{urlBuffer}/live");
                            }
                            catch (UriFormatException)
                            {
                                ImGui.TextColored(new Vector4(1.0f, 0.0f, 0.0f, 1.0f), "Error: Invalid URL format.");
                                return;
                            }
                            var segments = uri.AbsolutePath.TrimStart('/').Split('/');
                            if (segments.Length >= 5 && segments[0] == "trade2" && segments[1] == "search" && segments[2] == "poe2" && (segments.Length == 5 || segments[5] == "live"))
                            {
                                var league = Uri.UnescapeDataString(segments[3]);
                                var searchId = segments[4];
                                group.Searches.Add(new LiveSearchInstanceSettings
                                {
                                    League = new TextNode(league),
                                    SearchId = new TextNode(searchId),
                                    Name = new TextNode($"Search {group.Searches.Count + 1}"),
                                    Enable = new ToggleNode(false)
                                });
                                ImGui.TextColored(new Vector4(0.0f, 1.0f, 0.0f, 1.0f), $"Added search: {searchId} in {league}");
                            }
                            else
                            {
                                ImGui.TextColored(new Vector4(1.0f, 0.0f, 0.0f, 1.0f), "Error: URL must match trade search format.");
                            }
                            group.TradeUrl.Value = "";
                        }
                    }
                    var tempSearches = new List<LiveSearchInstanceSettings>(group.Searches);
                    for (int j = 0; j < tempSearches.Count; j++)
                    {
                        var search = tempSearches[j];
                        var searchIdKey = $"search{i}{j}";
                        if (!_searchNameBuffers.ContainsKey(searchIdKey))
                        {
                            _searchNameBuffers[searchIdKey] = search.Name.Value;
                        }
                        var searchNameBuffer = _searchNameBuffers[searchIdKey];
                        searchNameBuffer = search.Name.Value; // Sync buffer with current value

                        bool searchEnabled = search.Enable.Value;
                        bool sOpen = ImGui.CollapsingHeader($"Search##search{i}{j}"); // Static ID for header

                        // Handle shift-click on the header
                        if (ImGui.IsItemClicked(ImGuiMouseButton.Left) && ImGui.GetIO().KeyShift)
                        {
                            search.Enable.Value = !search.Enable.Value;
                            searchEnabled = search.Enable.Value; // Update local state immediately
                        }

                        ImGui.SameLine();

                        // Simple ON/OFF text with color
                        if (searchEnabled)
                        {
                            ImGui.TextColored(new Vector4(0.0f, 1.0f, 0.0f, 1.0f), "[ON]"); // Green ON for enabled
                        }
                        else
                        {
                            ImGui.TextColored(new Vector4(1.0f, 0.0f, 0.0f, 1.0f), "[OFF]"); // Red OFF for disabled
                        }

                        ImGui.SameLine();
                        ImGui.Text(search.Name.Value); // Display dynamic name

                        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                        {
                            tempSearches.RemoveAt(j);
                            _searchNameBuffers.Remove(searchIdKey);
                            j--;
                        }
                        if (sOpen)
                        {
                            ImGui.Indent();
                            var senable = search.Enable.Value;
                            ImGui.Checkbox($"Enable##search{i}{j}", ref senable);
                            search.Enable.Value = senable;
                            HelpMarker("Enable or disable this search; right-click header to delete search");
                            if (ImGui.InputText($"Name##search{i}{j}", ref searchNameBuffer, 100))
                            {
                                search.Name.Value = searchNameBuffer; // Update dynamically as they type
                            }
                            var league = search.League.Value;
                            ImGui.InputText($"League##search{i}{j}", ref league, 100);
                            search.League.Value = league;
                            HelpMarker("League for this search");
                            var searchId = search.SearchId.Value;
                            ImGui.InputText($"Search ID##search{i}{j}", ref searchId, 100);
                            search.SearchId.Value = searchId;
                            HelpMarker("Unique ID for the trade search");

                            // Add "Open in Browser" button for individual search
                            if (!string.IsNullOrWhiteSpace(searchId))
                            {
                                ImGui.SameLine();
                                if (ImGui.Button($"🌐##search{i}{j}"))
                                {
                                    // Open this specific search in browser
                                    var searchLeague = search.League.Value;
                                    if (string.IsNullOrWhiteSpace(searchLeague))
                                    {
                                        searchLeague = "Rise of the Abyssal";
                                    }
                                    string searchUrl = $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(searchLeague)}/{searchId}";
                                    System.Diagnostics.Process.Start("cmd", $"/c start {searchUrl}");
                                }
                                if (ImGui.IsItemHovered())
                                {
                                    ImGui.SetTooltip($"Open {search.Name.Value} in browser");
                                }
                            }
                            else
                            {
                                ImGui.SameLine();
                                ImGui.TextDisabled("🌐");
                                if (ImGui.IsItemHovered())
                                {
                                    ImGui.SetTooltip("Enter a Search ID to enable browser opening");
                                }
                            }

                            ImGui.Unindent();
                        }
                    }
                    group.Searches = tempSearches;
                    ImGui.Unindent();
                }
                ImGui.Separator();
            }
            _parent.Groups = tempGroups;
            if (ImGui.Button("Add Group"))
            {
                _parent.Groups.Add(new SearchGroup
                {
                    Name = new TextNode($"Group {_parent.Groups.Count + 1}"),
                    Enable = new ToggleNode(false),
                    Searches = new List<LiveSearchInstanceSettings>(),
                    TradeUrl = new TextNode("")
                });
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            // Add "Open All Enabled Searches" button
            if (ImGui.Button("🌐 Open All Enabled Searches in Browser"))
            {
                if (PluginInstance != null)
                {
                    PluginInstance.OpenAllEnabledSearchesInBrowser();
                }
                else
                {
                    // Fallback: manually open searches
                    var enabledSearches = new List<(string searchId, string league, string name)>();

                    foreach (var group in _parent.Groups)
                    {
                        if (!group.Enable.Value) continue;

                        foreach (var search in group.Searches)
                        {
                            if (search.Enable.Value && !string.IsNullOrWhiteSpace(search.SearchId.Value))
                            {
                                enabledSearches.Add((search.SearchId.Value, search.League.Value, search.Name.Value));
                            }
                        }
                    }

                    if (enabledSearches.Count > 0)
                    {
                        foreach (var (searchId, searchLeague, name) in enabledSearches)
                        {
                            var finalLeague = string.IsNullOrWhiteSpace(searchLeague) ? "Rise of the Abyssal" : searchLeague;
                            string searchUrl = $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(finalLeague)}/{searchId}";
                            System.Diagnostics.Process.Start("cmd", $"/c start {searchUrl}");

                            // Add configurable delay between opening tabs
                            int delayMs = _parent.SearchSettings.BrowserTabDelay.Value * 1000; // Convert seconds to milliseconds
                            System.Threading.Thread.Sleep(delayMs);
                        }
                    }
                }
            }
            HelpMarker("Opens all enabled searches in your default browser as separate tabs with configurable delay");
        }
    }

}

public class SearchGroup
{
    public TextNode Name { get; set; } = new TextNode("New Group");
    public ToggleNode Enable { get; set; } = new ToggleNode(false);
    public List<LiveSearchInstanceSettings> Searches { get; set; } = new List<LiveSearchInstanceSettings>();
    public TextNode TradeUrl { get; set; } = new TextNode("");
}

public class LiveSearchInstanceSettings
{
    public ToggleNode Enable { get; set; } = new ToggleNode(false);
    public TextNode Name { get; set; } = new TextNode("New Search");
    public TextNode League { get; set; } = new TextNode("Rise of the Abyssal");
    public TextNode SearchId { get; set; } = new TextNode("");
}

// ==================== LIVESEARCH SUBSECTIONS ====================
[Submenu(CollapsedByDefault = false)]
public class SearchSettingsSubMenu
{
    [Menu("Search Queue Delay (ms)", "Delay between starting live searches (250-10000ms)")]
    public RangeNode<int> SearchQueueDelay { get; set; } = new RangeNode<int>(1000, 250, 10000);

    [Menu("Max Recent Items", "Maximum number of recent items to keep in the list")]
    public RangeNode<int> MaxRecentItems { get; set; } = new RangeNode<int>(5, 1, 20);

    [Menu("Log Search Results", "Enable logging of search results to a text file")]
    public ToggleNode LogSearchResults { get; set; } = new ToggleNode(true);

    [Menu("Browser Tab Delay", "Delay between opening browser tabs (seconds)")]
    public RangeNode<int> BrowserTabDelay { get; set; } = new RangeNode<int>(5, 1, 20);
}

[Submenu(CollapsedByDefault = false)]
public class AutoFeaturesSubMenu
{
    [Menu("Auto Teleport", "Automatically teleport to items")]
    public ToggleNode AutoTp { get; set; } = new ToggleNode(false);

    [Menu("Move Mouse to Item", "Move mouse cursor to highlighted items")]
    public ToggleNode MoveMouseToItem { get; set; } = new ToggleNode(true);

    [Menu("Auto Buy", "Automatically Ctrl+Left Click after moving mouse to item")]
    public ToggleNode AutoBuy { get; set; } = new ToggleNode(false);

    [Menu("Auto Stash", "Automatically stash items when inventory is full")]
    public ToggleNode AutoStash { get; set; } = new ToggleNode(false);
}

[Submenu(CollapsedByDefault = false)]
public class FastModeSubMenu
{
    [Menu("Fast Mode", "Bypass window checks and directly click after teleport")]
    public ToggleNode FastMode { get; set; } = new ToggleNode(false);

    [Menu("Fast Mode Click Delay (ms)", "Delay between clicks. Keep low for speed; raise if your client stutters.")]
    public RangeNode<int> FastModeClickDelayMs { get; set; } = new RangeNode<int>(100, 10, 1000);

    [Menu("Fast Mode Click Duration (s)", "How long to keep clicking after teleport. In seconds, because stash data can take between ~0.1s and 2–3s to fully load in hideouts.")]
    public RangeNode<float> FastModeClickDurationSec { get; set; } = new RangeNode<float>(2.5f, 0.1f, 5.0f);
}

[Submenu(CollapsedByDefault = false)]
public class RateLimitingSubMenu
{
    [Menu("Rate Limit Safety Threshold (%)", "Block requests when remaining quota drops below this percentage")]
    public RangeNode<int> RateLimitSafetyThreshold { get; set; } = new RangeNode<int>(10, 5, 25);

    [Menu("Burst Protection", "Enable protection against processing too many items at once")]
    public ToggleNode BurstProtection { get; set; } = new ToggleNode(true);

    [Menu("Max Items Per Second", "Maximum number of items to process per second")]
    public RangeNode<int> MaxItemsPerSecond { get; set; } = new RangeNode<int>(3, 1, 10);

    [Menu("Burst Queue Size", "Maximum number of items to queue for processing")]
    public RangeNode<int> BurstQueueSize { get; set; } = new RangeNode<int>(20, 0, 100);
}

// ==================== LOWERPRICE SUB-PLUGIN SETTINGS ====================
[Submenu(CollapsedByDefault = false)]
public class LowerPriceSubSettings
{
    [Menu("Enable LowerPrice", "Enable or disable the LowerPrice sub-plugin")]
    public ToggleNode Enable { get; set; } = new ToggleNode(true);

    [Menu("Action Delay (ms)", "Delay between actions to simulate human behavior")]
    public RangeNode<int> ActionDelay { get; set; } = new RangeNode<int>(75, 50, 1000);

    [Menu("Random Delay (ms)", "Random delay added to action delay (0-100ms)")]
    public RangeNode<int> RandomDelay { get; set; } = new RangeNode<int>(25, 0, 100);


    // ===== CURRENCY SELECTION =====
    [Menu("Reprice Chaos Orb", "Enable repricing for Chaos Orbs")]
    public ToggleNode RepriceChaos { get; set; } = new ToggleNode(true);

    [Menu("Reprice Divine Orb", "Enable repricing for Divine Orbs")]
    public ToggleNode RepriceDivine { get; set; } = new ToggleNode(true);

    [Menu("Reprice Exalted Orb", "Enable repricing for Exalted Orbs")]
    public ToggleNode RepriceExalted { get; set; } = new ToggleNode(true);

    [Menu("Reprice Annul Orb", "Enable repricing for Annul Orbs")]
    public ToggleNode RepriceAnnul { get; set; } = new ToggleNode(true);

    // ===== PRICING STRATEGY =====
    [Menu("Use Flat Reduction", "Use flat number reduction instead of percentage")]
    public ToggleNode UseFlatReduction { get; set; } = new ToggleNode(false);

    [Menu("Price Ratio", "Multiplier for item prices (0.0–1.0)")]
    public RangeNode<float> PriceRatio { get; set; } = new RangeNode<float>(0.9f, 0.0f, 1.0f);

    [Menu("Flat Reduction Amount", "Amount to subtract from item prices")]
    public RangeNode<int> FlatReductionAmount { get; set; } = new RangeNode<int>(1, 1, 100);

    // Currency-specific overrides
    [Menu("Divine Override", "Force flat reduction for Divine Orbs (overrides global setting)")]
    public ToggleNode DivineUseFlat { get; set; } = new ToggleNode(true);

    [Menu("Chaos Override", "Force flat reduction for Chaos Orbs (overrides global setting)")]
    public ToggleNode ChaosUseRatio { get; set; } = new ToggleNode(true);

    [Menu("Exalted Override", "Force flat reduction for Exalted Orbs (overrides global setting)")]
    public ToggleNode ExaltedUseRatio { get; set; } = new ToggleNode(true);

    [Menu("Annul Override", "Force flat reduction for Annul Orbs (overrides global setting)")]
    public ToggleNode AnnulUseFlat { get; set; } = new ToggleNode(true);

    // ===== SPECIAL ACTIONS =====
    [Menu("Pickup Items at 1 Currency", "Control-left-click items priced at 1 instead of repricing")]
    public ToggleNode PickupItemsAtOne { get; set; } = new ToggleNode(false);

    [Menu("Reprice Hotkey", "Hotkey to trigger repricing manually")]
    public HotkeyNode ManualRepriceHotkey { get; set; } = new HotkeyNode(Keys.None);

    // ===== TIMER & NOTIFICATIONS =====
    [Menu("Enable Timer", "Enable timer functionality")]
    public ToggleNode EnableTimer { get; set; } = new ToggleNode(false);

    [Menu("Timer Duration (minutes)", "How long to wait before playing sound notification")]
    public RangeNode<int> TimerDurationMinutes { get; set; } = new RangeNode<int>(60, 1, 300);

    [Menu("Show Timer Countdown", "Display countdown timer on screen")]
    public ToggleNode ShowTimerCountdown { get; set; } = new ToggleNode(true);

    [Menu("Enable Sound Notification", "Play sound when timer expires")]
    public ToggleNode EnableSoundNotification { get; set; } = new ToggleNode(true);

    // ===== VALUE DISPLAY =====
    [Menu("Show Value Display", "Display total value of items in merchant panel")]
    public ToggleNode ShowValueDisplay { get; set; } = new ToggleNode(true);

    [Menu("Value Display Position X", "X position of value display")]
    public RangeNode<int> ValueDisplayX { get; set; } = new RangeNode<int>(10, 0, 2000);

    [Menu("Value Display Position Y", "Y position of value display")]
    public RangeNode<int> ValueDisplayY { get; set; } = new RangeNode<int>(100, 0, 2000);

    [Menu("Auto-Update Currency Rates", "Automatically fetch currency rates from poe.ninja")]
    public ToggleNode AutoUpdateRates { get; set; } = new ToggleNode(true);

    [Menu("Currency Update Interval (minutes)", "How often to update currency rates")]
    public RangeNode<int> CurrencyUpdateInterval { get; set; } = new RangeNode<int>(30, 5, 120);
}

