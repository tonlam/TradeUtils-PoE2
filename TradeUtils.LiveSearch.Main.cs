using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ExileCore2;
using ExileCore2.PoEMemory.MemoryObjects;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Drawing;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Nodes;
using ImGuiNET;
using Newtonsoft.Json;
using System.Net.Http;
using System.IO;
using System.Net;
using System.IO.Compression;
using NAudio.Wave;
using System.Runtime.InteropServices;
using System.Media;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using TradeUtils.Models;
using TradeUtils.Utility;

namespace TradeUtils;

public partial class TradeUtils
{
    // Windows API declarations for mouse clicks
    [DllImport("user32.dll", CharSet = CharSet.Auto, CallingConvention = CallingConvention.StdCall)]
    public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint cButtons, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll")]
    static extern void SetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    // Browser opening functionality
    [DllImport("shell32.dll")]
    static extern int ShellExecute(IntPtr hwnd, string lpOperation, string lpFile, string lpParameters, string lpDirectory, int nShowCmd);

    // RECT structure for window coordinates
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    // Mouse event constants
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

    // System metrics constants
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    // Mouse event flags
    private const uint MOUSEEVENTF_LEFTDOWN = 0x02;
    private const uint MOUSEEVENTF_LEFTUP = 0x04;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x08;
    private const uint MOUSEEVENTF_RIGHTUP = 0x10;

    // Key event flags
    private const uint KEYEVENTF_KEYDOWN = 0x0000;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_SHIFT = 0x10;

    private List<SearchListener> _listeners = new List<SearchListener>();
    private string _sessionIdBuffer = "";
    private List<string> _recentResponses = new List<string>();
    private const int MaxResponses = 5;
    private static readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli });
    private Queue<RecentItem> _recentItems = new Queue<RecentItem>();
    private bool _playSound = true;
    private bool _lastHotkeyState = false;
    private DateTime _lastTpTime = DateTime.MinValue;
    private bool _settingsUpdated = false;
    private SearchListener _activeListener;
    private Dictionary<LiveSearchInstanceSettings, DateTime> _lastRestartTimes = new Dictionary<LiveSearchInstanceSettings, DateTime>();
    private const int RestartCooldownSeconds = 80; // Increased to 5 minutes for safety
    private bool _lastEnableState = true;
    
    // Audio resource management to prevent crashes
    private CancellationTokenSource _audioDisposalToken;
    private readonly SemaphoreSlim _audioSemaphore = new SemaphoreSlim(1, 1); // Only one sound at a time
    private bool _isDisposed = false;
    private string _lastActiveConfigsHash = "";
    private QuotaGuard _rateLimiter;
    private bool _lastPurchaseWindowVisible = false;
    private static int _globalConnectionAttempts = 0;
    private static DateTime _pluginStartTime = DateTime.Now;
    
    // Burst protection
    private readonly Queue<Action> _burstQueue = new Queue<Action>();
    private DateTime _lastBurstProcessTime = DateTime.MinValue;
    private int _itemsProcessedThisSecond = 0;
    private DateTime _currentSecond = DateTime.Now;
    private readonly object _burstLock = new object();
    private static DateTime _lastGlobalReset = DateTime.Now;
    private static bool _emergencyShutdown = false;
    private static readonly Random _random = new Random();
    private DateTime _lastTickProcessTime = DateTime.MinValue;
    private DateTime _lastAreaChangeTime = DateTime.MinValue;
    private DateTime _lastSettingsChangeTime = DateTime.MinValue;
    private bool _areaChangeCooldownLogged = false;
    private (int x, int y)? _teleportedItemLocation = null;
    private bool _isManualTeleport = false;
    private RecentItem _currentTeleportingItem = null;
    private RecentItem _teleportedItemInfo = null; // Store item info for teleported items
    private readonly object _recentItemsLock = new object();

    // Dynamic TP cooldown state
    private bool _tpLocked = false;
    private DateTime _tpLockedTime = DateTime.MinValue;

    // Purchase window state tracking to prevent accidental purchases
    private bool _allowMouseMovement = true;
    private bool _windowWasClosedSinceLastMovement = true;
    
    // Fast mode simplified execution
    private bool _fastModePending = false;
    private (int x, int y) _fastModeCoords;
    private DateTime _fastModeStartTime;
    private int _fastModeClickCount = 0;
    private bool _fastModeCtrlPressed = false;
    private bool _fastModeInInitialPhase = true;
    private DateTime _fastModeLastClickTime = DateTime.MinValue;
    private int _fastModeRetryCount = 0; // Track failed positioning attempts
    
    // Cached purchase window position for Fast Mode
    private (float x, float y) _cachedPurchaseWindowTopLeft = (0, 0);
    private bool _hasCachedPosition = false;

    // Connection queue system
    private readonly Queue<LiveSearchInstanceSettings> _connectionQueue = new Queue<LiveSearchInstanceSettings>();
    private DateTime _lastConnectionTime = DateTime.MinValue;

    // Auto stash functionality
    private bool _autoStashInProgress = false;
    private bool _autoTpPaused = false;
    private DateTime _autoStashStartTime = DateTime.MinValue;

    partial void InitializeLiveSearch()
    {
        _rateLimiter = new QuotaGuard(LogMessage, LogError, () => Settings.LiveSearch);
        
        // Initialize audio cancellation token for safe cleanup
        _audioDisposalToken = new CancellationTokenSource();
        _isDisposed = false;
        
        // Set plugin instance reference in settings for GUI access
        Settings.LiveSearch.GroupsConfig.PluginInstance = this;
        
        // Use secure session ID storage with fallback to regular session ID
        _sessionIdBuffer = Settings.LiveSearch.SecureSessionId ?? "";
        
        // Fallback to regular session ID if secure storage is empty
        if (string.IsNullOrEmpty(_sessionIdBuffer))
        {
            _sessionIdBuffer = Settings.LiveSearch.SessionId.Value ?? "";
            
            if (!string.IsNullOrEmpty(_sessionIdBuffer))
            {
                LogMessage("?? Using regular session ID (secure storage empty) - consider updating to secure storage");
                // Automatically migrate to secure storage
                Settings.LiveSearch.SecureSessionId = _sessionIdBuffer;
                LogMessage("? Session ID migrated to secure storage");
            }
        }
        
        if (string.IsNullOrEmpty(_sessionIdBuffer))
        {
            LogMessage("? ERROR: Session ID is empty. Please set it in the settings.");
            LogMessage("?? TIP: Go to plugin settings and enter your POESESSID from pathofexile.com cookies");
            LogMessage("?? HOW TO GET POESESSID:");
            LogMessage("   1. Go to pathofexile.com and log in");
            LogMessage("   2. Press F12 to open Developer Tools");
            LogMessage("   3. Go to Application/Storage ? Cookies ? pathofexile.com");
            LogMessage("   4. Copy the POESESSID value (32 characters)");
            LogMessage("   5. Paste it in the plugin settings");
        }
        else
        {
            LogMessage("? Session ID loaded successfully");
            
            // Validate session ID format (should be 32 characters, alphanumeric)
            if (_sessionIdBuffer.Length != 32)
            {
                LogMessage($"?? WARNING: Session ID length is {_sessionIdBuffer.Length}, expected 32 characters");
            }
            
            if (!_sessionIdBuffer.All(c => char.IsLetterOrDigit(c)))
            {
                LogMessage("?? WARNING: Session ID contains non-alphanumeric characters");
            }
            
            // Test session ID validity with a simple API call
            _ = TestSessionIdValidity(_sessionIdBuffer);
        }

        LogMessage("                                                                                                    ");
        LogMessage("::::::::::::::::::::::::::::::::::::::::::::::::::-*@@@@@@%+:::::*=::=-:::::::::::::::::::::::::: ");
        LogMessage("::::::::::::::::::::::::::::::::::::::::::::::=@@@+*@@#=@*+*@#@@@%@+=@+%+::::::::::::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::::::::::+@@@=+::*@@@#*+**%+@%@@*@%@@@#:=+:::::::::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::::::::#@%-::-*@@*:::::::::::=#*@#%@@@*@@+:::::::::::::::::::::: ");
        LogMessage("::::::::::::::::::::::::::::::::::::::-@@%:@:*@*:::::::::::::::::::::-@@+@#@::::::::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::::+@+@@=@%:::::::::::::::::::::::::::==::@*::::::::::::::::::: ");
        LogMessage("::::::::::::::::::::::::::::::::::::=@*@-@*@:::::::::::::::::::::::::::::::::=@-::::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::=@-@@@%#@*::::::::::::::::::::::::::::::::::@::::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::%@=@@@#%@#+%+-%@::::::::::::::::::::::::::::+@:::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::::@+%=@%#@*@@@#@@-:::::::::::::::::::::::::::::+*::::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::::::-@@@@@@@+@@%@*+=-=@*:::::::::::::::::::::::::::*%:::::::::::::: ");
        LogMessage("::::::::::::::::::::::::::::::=@%-@@@%@@*@@@=@@@@@@*::::*@%:#@--+::::+@@@@@#::::::+#::::::::::::: ");
        LogMessage(":::::::::::::::::::::::::::::*#*@+@%+@#@@#@%@@*%-=-::::%@#:*=@+*%@%=-::*@@@%-+@@:::@-:::::::::::: ");
        LogMessage(":::::::::::::::::::::-*%@@@#-#%=@@@@*@@@@@@@@%#@@*@+::::-##@@@*@@@@@@@-:=:::+-:::::**-=:::::::::: ");
        LogMessage("::::::::::::::::::*%*-:=:::::=%@@#@@*@@%@@##@#@@*=::::::@@@:::::::-+%@@@%*#@#*@#@@@+%@+:::::::::: ");
        LogMessage("::::::::::::::::%*-:::::=%+::+@%@@@@@#+@@@@%%+*#::::-:::@:=:::@@@@@@@#:=@@@-+@@*%@@*:@::::::::::: ");
        LogMessage(":::::::::::::::@::::::::::+*:::::@@-:---:=@@@@%-::==::#@%*-=*@@-=@++:@*:::+::-@@=-:%@%::::::::::: ");
        LogMessage(":::::::::::::-@:::%-:::::::@-::::@--@=-+@@-:@@@-::::::***@@@@-#@@@@@@@@::@+::::@@@@-*+::::::::::: ");
        LogMessage(":::::::::::::%:::=@:::::::::%:::=@:-@=:*@:%+@@::-:-+:::::::::-::-++@+=::::::::::::-@#:::::::::::: ");
        LogMessage("::::::::::::@-:::@::::::::::@+::-@:-@*:@@:-=@@=:+++-::::::::::::::::::::::::::::::::*#::::::::::: ");
        LogMessage(":::::::::::@::::=+::::::::::-@::+@=:%*:@@:-@@#=:=*=::::::::::::::::::::::::::::::::::-@:::::::::: ");
        LogMessage("::::::::::@-::::@:::::::::::::@::@%*:::-:::@@@*=@==-::-:::::::::::::::::::::::::::::::=@::::::::: ");
        LogMessage(":::::::::=@*:::-@:::::::::::::=@:@-+@:@@::-@@@%@@-@@%:@%*@@=:=+:::::::@@%-:-%%:::::::::##:::::::: ");
        LogMessage(":::::::::*+%:::-@::::::::::::::#=@=:@+::::=@%+*@@=*@@%@:-:::-@*@==:+@@=::::::-@-:--:::::%:::::::: ");
        LogMessage("::::::::=#:-#-*=@::::::::::::::-*%@:+%:::@@@#@#@@%@@*@@-#@+@=::-#@%+:%:=#*-::::=-=-:::::%:::::::: ");
        LogMessage(":::::::-@:::::*-@:::::::::::::::@+@::#@@@@@@@@@@@@#%@#%%=%#*@%@%##@@*#%-@@@@@+::::::::::%:::::::: ");
        LogMessage(":::::::+*:::::=+@=::::::::::::::*%@::-%=@@+@@@@%@@+*@@@@@@@@@@@%@@@#@+#@+@@#--%#:::::-::#+::::::: ");
        LogMessage("::::::::%-:::::-+@%:::::::::::::::@@:::+@@#@@@%@@@*%*@@@@@*+@@@@@@@@@%@@@@@:@@@*#%@@=::::=%::::::: ");
        LogMessage("::::::::*-:::::-++#:::::::::::::::*=::::%*@*@+@@*@=#@@@@@%=@@+-::::--:::::=::-@@@-::@@+::#=::::::: ");
        LogMessage("::::::::##::::::#-#:::::::::::::::-%::::@-==@@@@@@@@%@@@=@=:@%:#@@@-::::::-::+@@=#=::::--::::::::: ");
        LogMessage("::::::::#:::::::@:%::::::::::::::::@-::-:@*@*@#@@*+@=#@@@%:=:@@@-:#++@@@@@%#@*@=:::::::::::::::::: ");
        LogMessage("::::::::@@::::::#-@::::::::::::::::*#::::=@#@@@@@%@%@@@@@*:*#:=@@#+@@#::=@#*@-:::::::::::::::::::: ");
        LogMessage("::::::::-*:#=::::*#@:::::::::::::::::%-::@@-@@@@*@*@+@#@*@@-*#::=@@@#@%@@@*@=::::::::::::::::::::: ");
        LogMessage("::::::::@-:::::::=#%=::::::::::::::::-@::@@@@*%@@-@@@@@@@@*@@+%@+:::::+@@@#:#@@:::::::::::::::::::: ");
        LogMessage("::::::::-@-::::::::@=#:::::::::::::::::-@=*:=@#+##@@=@@@@@@@@@@@%@@*:::::::-#@#@@-:::::::::::::::::: ");
        LogMessage("::::::::@%:::::::::#-%::::::::::::::::::=@:%-@@%#@#@@@@@+#@@=@@@@@@@@@@@@@@*@@@@++%#*%:::::::::::::: ");
        LogMessage("::::::::%+%+::::::::=+#:::::::::::::::::::=%-*=%%%*#=@@=@#@@*@@@#@@@@@@@*@*@@@@@@#:=--@:::::::::::::: ");
        LogMessage("::::::::@::+:::::::::@==:::::::::::::::::::*-*+*%@@@@#@@@@@%@@@%@@@@#@#%@@@@@+::::::+#::::::::::::::: ");
        LogMessage("::::::=+:::::::::::::+*#::::::::::::::::::::#+@:*@+@@**@@@@@@@@@@@%@@@@@@%@@:::::*@==+%+*+-:::::::::: ");
        LogMessage("::::::+=:::::::::::::%@-::::::::::::::::::::#*+:-@@*-@@=#@+@@@@@@#@@@%*@@@:::::-@+:::@:::=+::::::::: ");
        LogMessage("::::::*-:::::::::::::+*-:::::::::::::::::::::@%::-#:@@@+@@@@#@@%@@+@=@@@-::::::-:@%-%=::-@@#:::::::: ");
        LogMessage("::::::+-::::::::::::::@+=:::::::::::::::::::::*+*%=%:=@+@@@@+=@@@@@@@@%-=::::::::@@+::+=:::#@::::::: ");
        LogMessage("::::::=+::::::::::::::+##+:::::::::::::::::::::%+*:=*@@:*@#@*@@@@#@@%:+::::::::::::::-+:::#@%::::::: ");
        LogMessage("::::::::::::::::::::::#--::::::::::::::::::-@@%%#::#@%:=#@@@*:::::=%-::::::::::::*%-::+*#-::#:::::: ");
        LogMessage("::::::::::::::::::::::@:::::::::::::::::=@%-::+@#*==-::::::::::::::@::::::%@=-=#@@@:::::::+*:::::: ");
        LogMessage(":::::::::::::::::::::::%::::::::::::::::@=:::-*:::::::::::::::::::*=@:::::::::::::-::+@+-*%::::::: ");
        LogMessage("::::::::::::::::::::::+#::::::::::::::::::::@-:::::::::::::::::::-**=:::+@@*@#%@*=@*@#@-#:::::::: ");
        LogMessage(":::::::::::::::::::::::+*::::::::::::::::::*@:::::::::::::::::::::*+=::-@+-@:%+*-=*#=:-@-:::::::: ");
        LogMessage("::::::::::::::::::::::::+%:::::::::::::::::*::::::::+-:::::::::::==#:*:+*::*:::*::+@-:*=::::::::: ");
        LogMessage("::::::::::::::::::::::::::#::::::::::::::::=::::::::#-::::::::::=@%===*-@@@@:-*@@#@-=*-:::::::::: ");
        LogMessage("::::::::::::::::::::::::::::##:::::::::::::::::::::#=::::::#*:::::::::::::::::::::::::::::::::::: ");
        LogMessage("                                                                                                    ");

        LogMessage("LiveSearch sub-plugin initialized");
        LogMessage($"Hotkey set to: {Settings.LiveSearch.TravelHotkey.Value}");
        LogMessage($"Sound enabled: {Settings.LiveSearch.PlaySound.Value}");
        LogMessage($"Auto TP enabled: {Settings.LiveSearch.AutoFeatures.AutoTp.Value}");
        LogMessage($"GUI enabled: {Settings.LiveSearch.ShowGui.Value}");
        LogMessage("TP Cooldown: Using dynamic locking (locked until window loads or 10s timeout)");
        LogMessage($"Move Mouse to Item enabled: {Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value}");
    }

    // Helper methods moved to LiveSearch.Teleport.cs

    // RemoveSpecificItem method moved to LiveSearch.Teleport.cs

    partial void AreaChangeLiveSearch(AreaInstance area)
    {
        LogMessage($"?? AREA CHANGE: {area?.Area?.Name ?? "Unknown"} - NOT stopping listeners (live searches continue)");
        _lastAreaChangeTime = DateTime.Now;

        // DON'T stop all listeners - let them continue running
        // Live searches should persist across zone changes
        // Only clear recent items as they're location-specific
        _recentItems.Clear();
        // DON'T clear _teleportedItemLocation - we need it to persist until purchase window opens
        // Also clear teleported item info since it might be stale after area change
        _teleportedItemInfo = null;
        LogMessage("?? Cleared recent items and teleported item info due to area change (preserved teleported location for mouse movement)");

        // FAST MODE: Direct cursor movement and click on area load
        if (Settings.LiveSearch.FastMode.FastMode.Value && _teleportedItemLocation.HasValue)
        {
            LogMessage($"? FAST MODE: Area loaded, directly moving cursor and clicking at ({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})");
            
            // Store coordinates for simplified execution
            var coords = _teleportedItemLocation.Value;
            _teleportedItemLocation = null; // Clear immediately to prevent double execution
            
            // Initialize simplified fast mode
            _fastModePending = true;
            _fastModeCoords = coords;
            _fastModeStartTime = DateTime.Now;
            _fastModeClickCount = 0;
            _fastModeCtrlPressed = false;
            _fastModeInInitialPhase = true;
            _fastModeLastClickTime = DateTime.MinValue;
            _fastModeRetryCount = 0; // Reset retry counter
            
            LogMessage($"? FAST MODE INIT: duration={Settings.LiveSearch.FastMode.FastModeClickDurationSec.Value}s, delay={Settings.LiveSearch.FastMode.FastModeClickDelayMs.Value}ms");
        }
    }

    // CachePurchaseWindowPosition method
    private void CachePurchaseWindowPosition()
    {
        try
        {
            var purchaseWindow = GameController?.IngameState?.IngameUi?.PurchaseWindowHideout;
            if (purchaseWindow != null)
            {
                var stashContainer = purchaseWindow.TabContainer?.VisibleStash;
                if (stashContainer != null)
                {
                    var stashRect = stashContainer.GetClientRectCache;
                    var topLeft = stashRect.TopLeft;
                    _cachedPurchaseWindowTopLeft = (topLeft.X, topLeft.Y);
                    _hasCachedPosition = true;
                    LogMessage($"?? CACHED POSITION: Stash container TopLeft=({topLeft.X}, {topLeft.Y})");
                }
                else
                {
                    LogMessage("?? CACHE FAILED: Stash container is null");
                }
            }
            else
            {
                LogMessage("?? CACHE FAILED: Purchase window is null");
            }
        }
        catch (Exception ex)
        {
            LogMessage($"?? CACHE FAILED: Could not cache purchase window position: {ex.Message}");
        }
    }

    // TryExecuteFastMode method
    private async Task<bool> TryExecuteFastMode()
    {
        try
        {
            var purchaseWindow = GameController?.IngameState?.IngameUi?.PurchaseWindowHideout;
            LogMessage($"? FAST MODE: PurchaseWindow={purchaseWindow != null}");
            
            if (purchaseWindow != null)
            {
                // Get the stash container position - this is already screen coordinates!
                var stashContainer = purchaseWindow.TabContainer?.VisibleStash;
                if (stashContainer != null)
                {
                    var stashRect = stashContainer.GetClientRectCache;
                    var topLeft = stashRect.TopLeft;
                    LogMessage($"? FAST MODE: Stash container rect=({stashRect.X}, {stashRect.Y}, {stashRect.Width}, {stashRect.Height})");
                    LogMessage($"? FAST MODE: Stash container TopLeft=({topLeft.X}, {topLeft.Y})");
                    
                    // Cache this position for future use
                    _cachedPurchaseWindowTopLeft = (topLeft.X, topLeft.Y);
                    _hasCachedPosition = true;
                    
                    // Calculate cell size based on stash container dimensions (assuming 12x12 grid)
                    float cellWidth = stashRect.Width / 12.0f;
                    float cellHeight = stashRect.Height / 12.0f;
                    
                    // Calculate item position within the stash container using TopLeft as base
                    int itemX = (int)(topLeft.X + (_fastModeCoords.x * cellWidth) + (cellWidth * 7 / 8));
                    int itemY = (int)(topLeft.Y + (_fastModeCoords.y * cellHeight) + (cellHeight * 7 / 8));
                    
                    // TopLeft is already in screen coordinates, so no need to add game window offset
                    int finalX = itemX;
                    int finalY = itemY;
                    
                    LogMessage($"? FAST MODE: Calculated position - Item=({itemX}, {itemY}), TopLeft=({topLeft.X}, {topLeft.Y}), Final=({finalX}, {finalY})");
                    
                    // Move mouse cursor
                    System.Windows.Forms.Cursor.Position = new System.Drawing.Point(finalX, finalY);
                    LogMessage($"? FAST MODE: Moved cursor to ({finalX}, {finalY})");
                    
                    // First click will be handled by the main fast mode logic
                    LogMessage("? FAST MODE: Cursor positioned, ready for clicking");
                    return true;
                }
                else
                {
                    LogMessage("? FAST MODE: Stash container is null - waiting for next frame");
                    return false;
                }
            }
            else if (_hasCachedPosition)
            {
                // Use cached position if purchase window is not available
                LogMessage($"? FAST MODE: Using cached position ({_cachedPurchaseWindowTopLeft.x}, {_cachedPurchaseWindowTopLeft.y})");
                
                // Use default cell size (32x32) when we don't have the window
                const float cellWidth = 32.0f;
                const float cellHeight = 32.0f;
                
                int itemX = (int)(_cachedPurchaseWindowTopLeft.x + (_fastModeCoords.x * cellWidth) + (cellWidth * 7 / 8));
                int itemY = (int)(_cachedPurchaseWindowTopLeft.y + (_fastModeCoords.y * cellHeight) + (cellHeight * 7 / 8));
                
                LogMessage($"? FAST MODE: Cached calculation - Item=({itemX}, {itemY}), Cached=({_cachedPurchaseWindowTopLeft.x}, {_cachedPurchaseWindowTopLeft.y}), Final=({itemX}, {itemY})");
                
                // Move mouse cursor
                System.Windows.Forms.Cursor.Position = new System.Drawing.Point(itemX, itemY);
                LogMessage($"? FAST MODE: Moved cursor to ({itemX}, {itemY})");
                
                // First click will be handled by the main fast mode logic
                LogMessage("? FAST MODE: Cursor positioned, ready for clicking");
                return true;
            }
            else
            {
                LogMessage("? FAST MODE: PurchaseWindow is null and no cached position - waiting for next frame");
                return false;
            }
        }
        catch (Exception ex)
        {
            LogError($"? FAST MODE ERROR: {ex.Message}");
            return false;
        }
    }

    // Legacy LearnPurchaseWindowCoordinates removed; runtime caching is used instead

    // MoveMouseToLearnedPosition method moved to LiveSearch.Teleport.cs

    // MoveMouseToCalculatedPosition method moved to LiveSearch.Teleport.cs

    // PlaySoundWithNAudio method moved to LiveSearch.Teleport.cs

    // Helper method for partial classes to access Input
    private bool IsKeyPressed(Keys key)
    {
        return Input.GetKeyState(key);
    }

    /// <summary>
    /// Calculates exponential backoff delay based on attempt count
    /// </summary>
    /// <param name="attemptCount">Number of connection attempts</param>
    /// <returns>Delay in milliseconds</returns>
    private int CalculateExponentialBackoffDelay(int attemptCount)
    {
        if (attemptCount <= 0) return 0;
        
        // Exponential backoff with reasonable limits:
        // Attempt 1: 1s, 2: 2s, 3: 4s, 4: 8s, 5: 16s, 6: 32s, 7: 60s, 8: 120s, 9: 300s, 10: 600s, 11+: 1800s (30min)
        int[] delays = { 1000, 2000, 4000, 8000, 16000, 32000, 60000, 120000, 300000, 600000, 1800000 };
        
        int index = Math.Min(attemptCount - 1, delays.Length - 1);
        return delays[index];
    }

    // Logging helper methods
    private void LogDebug(string message)
    {
        if (Settings.LiveSearch.DebugMode.Value)
        {
            LogMessage($"[DEBUG] {message}");
        }
    }

    private void LogInfo(string message)
    {
        LogMessage($"[INFO] {message}");
    }

    private void LogWarning(string message)
    {
        LogMessage($"[WARNING] {message}");
    }

    // Test session ID validity
    private async Task TestSessionIdValidity(string sessionId)
    {
        try
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, "https://www.pathofexile.com/api/profile"))
            {
                request.Headers.Add("Cookie", $"POESESSID={sessionId}");
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
                
                using (var response = await _httpClient.SendAsync(request))
                {
                    if (response.IsSuccessStatusCode)
                    {
                        LogMessage("? Session ID validated successfully");
                    }
                    else if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    {
                        LogMessage("? Session ID invalid - please get a fresh POESESSID from pathofexile.com cookies");
                        LogMessage("?? HOW TO GET FRESH POESESSID:");
                        LogMessage("   1. Go to pathofexile.com and log in");
                        LogMessage("   2. Press F12 to open Developer Tools");
                        LogMessage("   3. Go to Application/Storage ? Cookies ? pathofexile.com");
                        LogMessage("   4. Copy the POESESSID value (32 characters)");
                        LogMessage("   5. Update it in the plugin settings");
                    }
                    else
                    {
                        LogMessage($"?? Session ID test failed with status {response.StatusCode}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogMessage($"?? Session ID validation failed: {ex.Message}");
        }
    }

    // Process connection queue method
    private void ProcessConnectionQueue()
    {
        if (_connectionQueue.Count == 0) return;

        // Check if enough time has passed since last connection
        var timeSinceLastConnection = (DateTime.Now - _lastConnectionTime).TotalMilliseconds;
        if (timeSinceLastConnection < Settings.LiveSearch.SearchSettings.SearchQueueDelay.Value)
        {
            if (Settings.LiveSearch.DebugMode.Value)
            {
                LogMessage($"?? DEBUG: Search queue delay active - {Settings.LiveSearch.SearchSettings.SearchQueueDelay.Value - timeSinceLastConnection:F0}ms remaining (last connection: {timeSinceLastConnection:F0}ms ago)");
            }
            return;
        }

        var config = _connectionQueue.Dequeue();
        _lastConnectionTime = DateTime.Now;

        // Final duplicate check
        if (_listeners.Any(l => l.Config.League.Value == config.League.Value &&
                               l.Config.SearchId.Value == config.SearchId.Value))
        {
            LogMessage($"??? QUEUE SKIP: Listener already exists for {config.SearchId.Value}");
            return;
        }

        var newListener = new SearchListener(this, config, LogMessage, LogError);
        _listeners.Add(newListener);
        LogMessage($"?? STARTING FROM QUEUE: Search {config.SearchId.Value}");
        
        if (Settings.LiveSearch.DebugMode.Value)
        {
            LogMessage($"?? DEBUG: Search queue delay was {Settings.LiveSearch.SearchSettings.SearchQueueDelay.Value}ms, time since last connection: {timeSinceLastConnection:F0}ms");
        }
        
        newListener.Start(LogMessage, LogError, Settings.LiveSearch.SecureSessionId);
    }

    partial void TickLiveSearch()
    {
        // Cache purchase window position when available
        if (!_hasCachedPosition)
        {
            CachePurchaseWindowPosition();
        }
        
        // FAST MODE: Simplified clicking execution
        if (_fastModePending)
        {
            var now = DateTime.Now;
            var totalClicks = Math.Max(1, (int)Math.Floor((Settings.LiveSearch.FastMode.FastModeClickDurationSec.Value * 1000f) / Math.Max(1, Settings.LiveSearch.FastMode.FastModeClickDelayMs.Value)));
            
            LogMessage($"? FAST MODE: Click {_fastModeClickCount + 1}/{totalClicks}, CtrlPressed={_fastModeCtrlPressed}");
            
            // Check if we've completed all clicks
            if (_fastModeClickCount >= totalClicks)
            {
                LogMessage("? FAST MODE: All clicks completed, stopping");
                
                // Release Ctrl key if it's still pressed
                if (_fastModeCtrlPressed)
                {
                    keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                    LogMessage("? FAST MODE: Released Ctrl key");
                    _fastModeCtrlPressed = false;
                }
                
                _fastModePending = false;
                _fastModeClickCount = 0;
                _fastModeInInitialPhase = true; // retained flag but no longer used for delay switching
                _fastModeRetryCount = 0; // Reset retry counter
                return;
            }
            
            // Single-phase: use configured click delay
            int currentDelay = Settings.LiveSearch.FastMode.FastModeClickDelayMs.Value;
            
            // Check if it's time for the next click
            if (_fastModeLastClickTime == DateTime.MinValue || (now - _fastModeLastClickTime).TotalMilliseconds >= currentDelay)
            {
                try
                {
                    // First click: Move cursor and press Ctrl
                    if (_fastModeClickCount == 0)
                    {
                        LogMessage("? FAST MODE: Starting execution - move cursor, press Ctrl, and first click");
                        
                        // Press Ctrl key down and keep it pressed
                        if (!_fastModeCtrlPressed)
                        {
                            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, UIntPtr.Zero);
                            _fastModeCtrlPressed = true;
                            LogMessage("? FAST MODE: Pressed Ctrl key down");
                            Thread.Sleep(10); // Small delay to ensure Ctrl is registered
                        }
                        
                        // Move cursor to position
                        bool executed = TryExecuteFastMode().GetAwaiter().GetResult();
                        if (!executed)
                        {
                            _fastModeRetryCount++;
                            
                            // Give up after 60 failed attempts (~2 seconds at 30fps)
                            if (_fastModeRetryCount >= 60)
                            {
                                LogError($"? FAST MODE TIMEOUT: Failed to position cursor after {_fastModeRetryCount} attempts (item likely sold/gone)");
                                
                                // Release Ctrl key and reset fast mode
                                if (_fastModeCtrlPressed)
                                {
                                    keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                                    LogMessage("? FAST MODE TIMEOUT: Released Ctrl key");
                                }
                                
                                _fastModeCtrlPressed = false;
                                _fastModePending = false;
                                _fastModeClickCount = 0;
                                _fastModeRetryCount = 0;
                                _fastModeInInitialPhase = true;
                                
                                LogMessage("? FAST MODE TIMEOUT: Reset complete, continuing normal operation");
                                // Don't return - let the tick continue to process burst queue
                            }
                            else
                            {
                                LogMessage($"? FAST MODE: Failed to position cursor, retrying next frame (attempt {_fastModeRetryCount}/60)");
                                return;
                            }
                        }
                        else
                        {
                            // Reset retry count on success
                            _fastModeRetryCount = 0;
                        }
                    }
                    else
                    {
                        // Ensure Ctrl is still pressed for subsequent clicks
                        if (!_fastModeCtrlPressed)
                        {
                            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, UIntPtr.Zero);
                            _fastModeCtrlPressed = true;
                            LogMessage("? FAST MODE: Re-pressed Ctrl key");
                        }
                    }
                    
                    // Perform click
                    LogMessage($"? FAST MODE: Click {_fastModeClickCount + 1} (Delay: {currentDelay}ms)");
                    
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(10);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(10);
                    
                    _fastModeClickCount++;
                    _fastModeLastClickTime = now;
                    
                    // Single-phase: no phase switching
                    
                    return; // Skip the rest of the tick processing
                }
                catch (Exception ex)
                {
                    LogError($"? FAST MODE ERROR: {ex.Message}");
                }
            }
        }
        
        // CRITICAL: IMMEDIATE PLUGIN DISABLE CHECK - HIGHEST PRIORITY
        if (!Settings.Enable.Value)
        {
            // Release Ctrl key if it's pressed during fast mode
            if (_fastModeCtrlPressed)
            {
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                LogMessage("?? PLUGIN DISABLED: Released Ctrl key from fast mode");
                _fastModeCtrlPressed = false;
                _fastModePending = false;
                _fastModeClickCount = 0;
                _fastModeInInitialPhase = true; // retain but not used for phase logic
                _fastModeRetryCount = 0;
            }
            
            if (_listeners.Count > 0)
            {
                LogMessage($"?? PLUGIN DISABLED: Stopping {_listeners.Count} active listeners immediately");
                ForceStopAll();
            }
            return;
        }

        // EMERGENCY SHUTDOWN CHECK - use throttling instead of shutdown
        if (_emergencyShutdown)
        {
            // Instead of disabling plugin, just log and wait for cooldown
            LogError("?? CONNECTION THROTTLING: Global connection limit reached, waiting for cooldown...");

            // Reset emergency shutdown after time
            if ((DateTime.Now - _pluginStartTime).TotalMinutes >= 5)
            {
                LogMessage("?? Resetting emergency shutdown state after 5 minutes");
                _emergencyShutdown = false;
                _globalConnectionAttempts = 0;
            }
            return;
        }

        // CRITICAL: Check TP lock timeout to prevent infinite locks
        if (_tpLocked && (DateTime.Now - _tpLockedTime).TotalSeconds >= 10)
        {
            LogMessage("?? TP UNLOCKED: 10-second timeout reached in Tick(), unlocking TP");
            _tpLocked = false;
            _tpLockedTime = DateTime.MinValue;
        }

        // Ensure rate limiter is initialized
        if (_rateLimiter == null)
        {
            _rateLimiter = new QuotaGuard(LogMessage, LogError, () => Settings.LiveSearch);
        }

        // Check if enable state changed
        if (_lastEnableState != Settings.Enable.Value)
        {
            _lastEnableState = Settings.Enable.Value;
            if (!Settings.Enable.Value)
            {
                LogMessage($"?? PLUGIN JUST DISABLED: Force stopping {_listeners.Count} active listeners");
                ForceStopAll();
                return;
            }
            else
            {
                LogMessage("? PLUGIN JUST ENABLED: Plugin is now active");
            }
        }

        // CRITICAL: Throttle listener management EXCEPT for immediate settings changes
        bool recentSettingsChange = (DateTime.Now - _lastSettingsChangeTime).TotalSeconds < 1;
        if ((DateTime.Now - _lastTickProcessTime).TotalSeconds < 2 && !recentSettingsChange)
        {
            // ONLY process basic functionality IF plugin is enabled
            if (Settings.Enable.Value)
            {
                bool hotkeyState = Input.GetKeyState(Settings.LiveSearch.TravelHotkey.Value);
                if (hotkeyState && !_lastHotkeyState)
                {
                    LogMessage($"Hotkey {Settings.LiveSearch.TravelHotkey.Value} pressed");
                    TravelToHideout(isManual: true);
                }
                _lastHotkeyState = hotkeyState;

                // Check if purchase window just became visible and move mouse to teleported item
                bool purchaseWindowVisible = GameController.IngameState.IngameUi.PurchaseWindowHideout.IsVisible;

                // Track window close events (throttled)
                if (!purchaseWindowVisible && _lastPurchaseWindowVisible)
                {
                    LogMessage("?? PURCHASE WINDOW CLOSED (Throttled): Mouse movement will be allowed on next window open");
                    _windowWasClosedSinceLastMovement = true;
                    _allowMouseMovement = true;
                }

                if (purchaseWindowVisible && !_lastPurchaseWindowVisible)
                {
                    LogMessage($"??? PURCHASE WINDOW OPENED (Throttled): MoveMouseToItem = {Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value}, TeleportedLocation = {(_teleportedItemLocation.HasValue ? $"({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})" : "null")}, AllowMovement = {_allowMouseMovement}");

                    // Unlock TP when purchase window opens
                    if (_tpLocked)
                    {
                        LogMessage("?? TP UNLOCKED (Throttled): Purchase window opened successfully");
                        _tpLocked = false;
                        _tpLockedTime = DateTime.MinValue;
                    }

                    // Legacy learned window removed; rely on runtime rect caching
                }
                if (purchaseWindowVisible && !_lastPurchaseWindowVisible && Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value)
                {
                    if (_allowMouseMovement && _windowWasClosedSinceLastMovement)
                    {
                        if (_teleportedItemLocation.HasValue)
                        {
                            LogMessage($"??? SAFE MOUSE MOVE (Throttled): Window was closed, moving to teleported item at ({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})");
                            MoveMouseToItemLocation(_teleportedItemLocation.Value.x, _teleportedItemLocation.Value.y);
                            _teleportedItemLocation = null; // Clear after use
                            _allowMouseMovement = false; // Block further movement until window closes
                            _windowWasClosedSinceLastMovement = false;
                        }
                        else if (_recentItems.Count > 0)
                        {
                            LogMessage("??? SAFE FALLBACK MOVE (Throttled): Window was closed, using most recent item");
                            var item = _recentItems.Peek();
                            MoveMouseToItemLocation(item.X, item.Y);
                            _allowMouseMovement = false; // Block further movement until window closes
                            _windowWasClosedSinceLastMovement = false;
                        }
                    }
                    else
                    {
                        LogMessage("?? MOUSE MOVE BLOCKED (Throttled): Purchase window opened but previous window was not closed (preventing accidental purchases)");
                    }
                }
                _lastPurchaseWindowVisible = purchaseWindowVisible;
            }
            return; // Skip listener management
        }

        // AREA CHANGE PROTECTION: Reduced delay, can be overridden by settings changes
        bool recentAreaChange = (DateTime.Now - _lastAreaChangeTime).TotalSeconds < 5; // Reduced from 10 to 5 seconds
        if (recentAreaChange && !recentSettingsChange)
        {
            // Only log once to avoid spam
            if (!_areaChangeCooldownLogged)
            {
                LogMessage($"?? AREA CHANGE COOLDOWN: Skipping listener management for 5s after area change (can be overridden by settings changes)");
                _areaChangeCooldownLogged = true;
            }

            // ONLY process basic functionality IF plugin is enabled
            if (Settings.Enable.Value)
            {
                bool areaChangeHotkeyState = Input.GetKeyState(Settings.LiveSearch.TravelHotkey.Value);
                if (areaChangeHotkeyState && !_lastHotkeyState)
                {
                    LogMessage($"Hotkey {Settings.LiveSearch.TravelHotkey.Value} pressed");
                    TravelToHideout(isManual: true);
                }
                _lastHotkeyState = areaChangeHotkeyState;

                bool areaChangePurchaseWindowVisible = GameController.IngameState.IngameUi.PurchaseWindowHideout.IsVisible;

                // Track window close events (area change)
                if (!areaChangePurchaseWindowVisible && _lastPurchaseWindowVisible)
                {
                    LogMessage("?? PURCHASE WINDOW CLOSED (Area): Mouse movement will be allowed on next window open");
                    _windowWasClosedSinceLastMovement = true;
                    _allowMouseMovement = true;
                }

                if (areaChangePurchaseWindowVisible && !_lastPurchaseWindowVisible)
                {
                    LogMessage($"??? PURCHASE WINDOW OPENED (Area): MoveMouseToItem = {Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value}, TeleportedLocation = {(_teleportedItemLocation.HasValue ? $"({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})" : "null")}, AllowMovement = {_allowMouseMovement}");

                    // Unlock TP when purchase window opens
                    if (_tpLocked)
                    {
                        LogMessage("?? TP UNLOCKED (Area): Purchase window opened successfully");
                        _tpLocked = false;
                        _tpLockedTime = DateTime.MinValue;
                    }

                    // Legacy learned window removed; rely on runtime rect caching
                }
                if (areaChangePurchaseWindowVisible && !_lastPurchaseWindowVisible && Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value)
                {
                    if (_allowMouseMovement && _windowWasClosedSinceLastMovement)
                    {
                        if (_teleportedItemLocation.HasValue)
                        {
                            LogMessage($"??? SAFE MOUSE MOVE (Area): Window was closed, moving to teleported item at ({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})");
                            MoveMouseToItemLocation(_teleportedItemLocation.Value.x, _teleportedItemLocation.Value.y);
                            _teleportedItemLocation = null; // Clear after use
                            _allowMouseMovement = false; // Block further movement until window closes
                            _windowWasClosedSinceLastMovement = false;
                        }
                        else if (_recentItems.Count > 0)
                        {
                            LogMessage("??? SAFE FALLBACK MOVE (Area): Window was closed, using most recent item");
                            var item = _recentItems.Peek();
                            MoveMouseToItemLocation(item.X, item.Y);
                            _allowMouseMovement = false; // Block further movement until window closes
                            _windowWasClosedSinceLastMovement = false;
                        }
                    }
                    else
                    {
                        LogMessage("?? MOUSE MOVE BLOCKED (Area): Purchase window opened but previous window was not closed (preventing accidental purchases)");
                    }
                }
                _lastPurchaseWindowVisible = areaChangePurchaseWindowVisible;
            }
            return;
        }
        else if (!recentAreaChange)
        {
            // Reset the logging flag when cooldown is over
            _areaChangeCooldownLogged = false;
        }

        _lastTickProcessTime = DateTime.Now;

        // SAFETY CHECK: If plugin is disabled, ensure all listeners are stopped
        if (!Settings.Enable.Value && _listeners.Count > 0)
        {
            LogMessage($"?? SAFETY CHECK: Plugin disabled but {_listeners.Count} listeners still active - forcing stop");
            ForceStopAll();
            return;
        }

        // Process connection queue first
        ProcessConnectionQueue();
        
        // Process burst queue for rate-limited item processing
        ProcessBurstQueue();

        // Periodic reset of global connection attempts (every 2 minutes)
        if ((DateTime.Now - _lastGlobalReset).TotalMinutes >= 2)
        {
            if (_globalConnectionAttempts > 0)
            {
                LogMessage($"?? PERIODIC RESET: Clearing global connection attempts ({_globalConnectionAttempts} -> 0) after 2 minutes");
                _globalConnectionAttempts = 0;
                _lastGlobalReset = DateTime.Now;

                // Unblock all blocked listeners
                foreach (var listener in _listeners.Where(l => !l.IsRunning && !l.IsConnecting))
                {
                    LogMessage($"?? UNBLOCKING: Search {listener.Config.SearchId.Value} after global reset");
                }
            }
        }

        if (recentSettingsChange)
        {
        }
        else
        {
        }

        bool currentHotkeyState = Input.GetKeyState(Settings.LiveSearch.TravelHotkey.Value);
        if (currentHotkeyState && !_lastHotkeyState)
        {
            LogMessage($"?? MANUAL HOTKEY PRESSED: {Settings.LiveSearch.TravelHotkey.Value} - initiating manual teleport");
            TravelToHideout(isManual: true);
        }
        _lastHotkeyState = currentHotkeyState;

        // Check for auto stash if enabled and not already in progress
        if (Settings.LiveSearch.AutoFeatures.AutoStash.Value && !_autoStashInProgress && !_autoTpPaused)
        {
            // Don't run auto stash during loading, not in game, or during rate limiting
            if (!GameController.IsLoading && GameController.InGame && (_rateLimiter == null || !_rateLimiter.IsRateLimited()))
            {
                if (IsInventoryFullFor2x4Item())
                {
                    LogMessage("?? AUTO STASH: Inventory is full, starting auto stash routine...");
                    _ = ExecuteAutoStashRoutine();
                }
            }
        }

        // Check if purchase window just became visible and learn coordinates + move mouse to teleported item
        bool currentPurchaseWindowVisible = GameController.IngameState.IngameUi.PurchaseWindowHideout.IsVisible;

        // Track window close events to allow mouse movement on next open
        if (!currentPurchaseWindowVisible && _lastPurchaseWindowVisible)
        {
            LogMessage("?? PURCHASE WINDOW CLOSED: Mouse movement will be allowed on next window open");
            _windowWasClosedSinceLastMovement = true;
            _allowMouseMovement = true;
        }

        if (currentPurchaseWindowVisible && !_lastPurchaseWindowVisible)
        {
            LogMessage($"??? PURCHASE WINDOW OPENED: MoveMouseToItem = {Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value}, TeleportedLocation = {(_teleportedItemLocation.HasValue ? $"({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})" : "null")}, AllowMovement = {_allowMouseMovement}");

            // Unlock TP when purchase window opens
            if (_tpLocked)
            {
                LogMessage("?? TP UNLOCKED: Purchase window opened successfully");
                _tpLocked = false;
                _tpLockedTime = DateTime.MinValue;
            }

            // Legacy learned window removed; rely on runtime rect caching
        }
        if (currentPurchaseWindowVisible && !_lastPurchaseWindowVisible)
        {
            LogMessage($"?? PURCHASE WINDOW EVENT: MoveMouseToItem={Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value}, AllowMovement={_allowMouseMovement}, WindowWasClosed={_windowWasClosedSinceLastMovement}, HasTeleportedItem={_teleportedItemLocation.HasValue}, RecentItemsCount={_recentItems.Count}, AutoBuy={Settings.LiveSearch.AutoFeatures.AutoBuy.Value}");

            if (!Settings.LiveSearch.AutoFeatures.MoveMouseToItem.Value)
            {
                LogMessage("?? MOUSE MOVE DISABLED: MoveMouseToItem setting is disabled");
                return;
            }

            if (!_allowMouseMovement)
            {
                LogMessage("?? MOUSE MOVE BLOCKED: _allowMouseMovement is false (previous movement not completed)");
                return;
            }

            if (!_windowWasClosedSinceLastMovement)
            {
                LogMessage("?? MOUSE MOVE BLOCKED: Window was not closed since last movement (preventing accidental purchases)");
                return;
            }

            if (_teleportedItemLocation.HasValue)
            {
                LogMessage($"??? SAFE MOUSE MOVE (Main): Window was closed, moving to teleported item at ({_teleportedItemLocation.Value.x}, {_teleportedItemLocation.Value.y})");
                MoveMouseToItemLocation(_teleportedItemLocation.Value.x, _teleportedItemLocation.Value.y);
                _teleportedItemLocation = null; // Clear after use
                _allowMouseMovement = false; // Block further movement until window closes
                _windowWasClosedSinceLastMovement = false;
            }
            else if (_recentItems.Count > 0)
            {
                LogMessage("??? SAFE FALLBACK MOVE (Main): Window was closed, using most recent item");
                var item = _recentItems.Peek();
                MoveMouseToItemLocation(item.X, item.Y);
                _allowMouseMovement = false; // Block further movement until window closes
                _windowWasClosedSinceLastMovement = false;
            }
            else
            {
                LogMessage("?? NO ITEMS TO PROCESS: No teleported item or recent items available");
            }
        }
        _lastPurchaseWindowVisible = currentPurchaseWindowVisible;

        var allConfigs = Settings.LiveSearch.Groups
            .Where(g => g.Enable.Value)
            .SelectMany(g => g.Searches.Where(s => s.Enable.Value))
            .ToList();

        if (allConfigs.Count > 30)
        {
            LogError("Exceeded max 30 searches; disabling extras.");
            allConfigs = allConfigs.Take(30).ToList();
        }

        // Create a set of active config identifiers for comparison
        var activeConfigIds = allConfigs
            .Select(c => $"{c.League.Value}|{c.SearchId.Value}")
            .ToHashSet();

        // Check if the active configs have changed (for immediate response to settings changes)
        var currentConfigsHash = string.Join("|", activeConfigIds.OrderBy(x => x));
        bool settingsChanged = _lastActiveConfigsHash != currentConfigsHash;
        if (settingsChanged)
        {
            _lastActiveConfigsHash = currentConfigsHash;
            _lastSettingsChangeTime = DateTime.Now;
            LogMessage($"?? SETTINGS CHANGED: Config changed from {_listeners.Count} to {allConfigs.Count} searches - processing immediately");

            // Reset global attempts for user actions to allow fresh start
            if (_globalConnectionAttempts > 0)
            {
                LogMessage($"?? SETTINGS RESET: Clearing global connection attempts ({_globalConnectionAttempts} -> 0) for fresh start");
                _globalConnectionAttempts = 0;
            }

            // Reset emergency shutdown on settings change (user is actively configuring)
            if (_emergencyShutdown)
            {
                LogMessage($"?? EMERGENCY RESET: Settings changed - clearing emergency shutdown state");
                _emergencyShutdown = false;
            }

            // IMMEDIATE CLEANUP: Remove duplicates and disabled listeners first
            var currentListenerIds = _listeners.Select(l => $"{l.Config.League.Value}|{l.Config.SearchId.Value}").ToList();
            LogMessage($"?? CURRENT LISTENERS: {string.Join(", ", currentListenerIds)}");
            LogMessage($"?? TARGET CONFIGS: {string.Join(", ", activeConfigIds)}");
        }

        // CRITICAL: Check for disabled listeners efficiently (avoid redundant processing)
        if (!settingsChanged)
        {
            // Only do full disable check if settings haven't changed (to avoid redundancy)
            StopDisabledListeners();
        }
        else
        {
            // When settings changed, do immediate cleanup of duplicates and disabled listeners
            LogMessage($"?? IMMEDIATE CLEANUP: Processing settings change for {allConfigs.Count} target configs");
            StopDisabledListeners();

            // Clean up any existing duplicates immediately
            var duplicateGroups = _listeners.GroupBy(l => $"{l.Config.League.Value}|{l.Config.SearchId.Value}")
                .Where(g => g.Count() > 1).ToList();

            foreach (var group in duplicateGroups)
            {
                var duplicates = group.Skip(1).ToList();
                LogMessage($"?? SETTINGS CLEANUP: Removing {duplicates.Count} duplicates for {group.Key}");
                foreach (var duplicate in duplicates)
                {
                    duplicate.Stop();
                    _listeners.Remove(duplicate);
                }
            }
        }

        // CRITICAL: Stop listeners for disabled searches (includes disabled groups and searches)
        foreach (var listener in _listeners.ToList())
        {
            var listenerId = $"{listener.Config.League.Value}|{listener.Config.SearchId.Value}";

            // Check if the search itself is disabled OR its parent group is disabled
            bool searchStillActive = false;
            bool foundMatchingConfig = false;
            string disableReason = "";

            foreach (var group in Settings.LiveSearch.Groups)
            {
                if (!group.Enable.Value) continue; // Group disabled - skip all its searches

                foreach (var search in group.Searches)
                {
                    if (search.League.Value == listener.Config.League.Value &&
                        search.SearchId.Value == listener.Config.SearchId.Value)
                    {
                        foundMatchingConfig = true;

                        // CRITICAL: Group disable overrides everything
                        if (!group.Enable.Value)
                        {
                            disableReason = $"group '{group.Name.Value}' disabled";
                            searchStillActive = false;
                        }
                        else if (!search.Enable.Value)
                        {
                            disableReason = "search disabled";
                            searchStillActive = false;
                        }
                        else
                        {
                            searchStillActive = true;
                        }
                        break;
                    }
                }
                if (foundMatchingConfig) break;
            }

            // If we didn't find the config at all, or it's disabled, stop the listener
            if (!foundMatchingConfig || !searchStillActive)
            {
                if (!foundMatchingConfig)
                {
                    disableReason = "config not found";
                }
                LogMessage($"?? DISABLING: {listener.Config.SearchId.Value} - {disableReason}");
                listener.Stop();
                _listeners.Remove(listener);
            }
            else if (!listener.IsRunning && !listener.IsConnecting)
            {
                // Check global throttling with exponential backoff
                if (_globalConnectionAttempts >= 3)
                {
                    int globalDelay = CalculateExponentialBackoffDelay(_globalConnectionAttempts);
                    LogMessage($"?? GLOBAL THROTTLE: Skipping restart due to global attempts ({_globalConnectionAttempts}), using exponential backoff ({globalDelay/1000}s)");
                    continue;
                }

                // Multiple safety checks before attempting restart
                if ((DateTime.Now - listener.LastErrorTime).TotalSeconds < RestartCooldownSeconds)
                {
                    LogMessage($"??? RESTART BLOCKED: Search {listener.Config.SearchId.Value} in error cooldown ({RestartCooldownSeconds - (DateTime.Now - listener.LastErrorTime).TotalSeconds:F1}s remaining)");
                    continue;
                }

                // Exponential backoff: Calculate delay based on attempt count
                if (listener.ConnectionAttempts > 0)
                {
                    // Exponential backoff: 1s, 2s, 4s, 8s, 16s, 32s, 60s, 120s, 300s, 600s, 1800s (30min)
                    int delayMs = CalculateExponentialBackoffDelay(listener.ConnectionAttempts);
                    
                    if ((DateTime.Now - listener.LastConnectionAttempt).TotalMilliseconds < delayMs)
                    {
                        int remainingMs = delayMs - (int)(DateTime.Now - listener.LastConnectionAttempt).TotalMilliseconds;
                        LogMessage($"? EXPONENTIAL BACKOFF: Search {listener.Config.SearchId.Value} waiting {remainingMs/1000}s (attempt #{listener.ConnectionAttempts})");
                        continue;
                    }
                }

                LogMessage($"?? ATTEMPTING RESTART: Search {listener.Config.SearchId.Value}");
                listener.Start(LogMessage, LogError, Settings.LiveSearch.SecureSessionId);
            }
        }

        // Start new listeners for enabled searches - add to queue instead of immediate start
        foreach (var config in allConfigs)
        {
            var configId = $"{config.League.Value}|{config.SearchId.Value}";

            // CRITICAL: Comprehensive duplicate detection
            var existingListeners = _listeners.Where(l =>
                l.Config.League.Value == config.League.Value &&
                l.Config.SearchId.Value == config.SearchId.Value).ToList();

            if (existingListeners.Count > 1)
            {
                // REMOVE EXTRA DUPLICATES
                LogMessage($"?? DUPLICATE CLEANUP: Found {existingListeners.Count} listeners for {config.SearchId.Value}, removing {existingListeners.Count - 1} extras");
                for (int i = 1; i < existingListeners.Count; i++)
                {
                    existingListeners[i].Stop();
                    _listeners.Remove(existingListeners[i]);
                }
                LogMessage($"? CLEANED UP: Removed {existingListeners.Count - 1} duplicate listeners for {config.SearchId.Value}");
            }

            var existingListener = existingListeners.FirstOrDefault();

            if (existingListener == null)
            {
                // FINAL CHECK: Ensure absolutely no duplicates
                var finalDuplicateCheck = _listeners.Any(l =>
                    l.Config.League.Value == config.League.Value &&
                    l.Config.SearchId.Value == config.SearchId.Value);

                if (finalDuplicateCheck)
                {
                    LogMessage($"??? FINAL DUPLICATE PREVENTION: Listener already exists for {config.SearchId.Value}");
                    continue;
                }

                // EMERGENCY: Use exponential backoff for new listener creation
                if (_globalConnectionAttempts >= 5 && !recentSettingsChange)
                {
                    int emergencyDelay = CalculateExponentialBackoffDelay(_globalConnectionAttempts);
                    LogMessage($"?? EMERGENCY BACKOFF: Preventing new listener creation - global attempts ({_globalConnectionAttempts}), using {emergencyDelay/1000}s delay");
                    continue;
                }
                else if (recentSettingsChange && _globalConnectionAttempts >= 1)
                {
                    // Reset global attempts for user-initiated changes (more forgiving)
                    LogMessage($"?? USER ACTION: Resetting global connection attempts ({_globalConnectionAttempts} -> 0) for settings change");
                    _globalConnectionAttempts = 0;
                }

                // Add to connection queue instead of immediate start
                if (!_connectionQueue.Any(q => q.League.Value == config.League.Value &&
                                              q.SearchId.Value == config.SearchId.Value))
                {
                    _connectionQueue.Enqueue(config);
                    LogMessage($"?? QUEUED: Search {config.SearchId.Value} added to connection queue (Position: {_connectionQueue.Count})");
                }
            }
            else
            {
                // ?? LOG ONLY IF STATE CHANGED
                if (existingListener.IsRunning != existingListener.LastIsRunning ||
                    existingListener.IsConnecting != existingListener.LastIsConnecting)
                {
                    LogMessage($"?? EXISTING LISTENER: {config.SearchId.Value} (Running: {existingListener.IsRunning}, Connecting: {existingListener.IsConnecting})");

                    // Update last known state
                    existingListener.LastIsRunning = existingListener.IsRunning;
                    existingListener.LastIsConnecting = existingListener.IsConnecting;
                }
            }
        }
    }
    // Render method moved to LiveSearch.Gui.cs

    private void StopAll()
    {
        foreach (var listener in _listeners)
        {
            listener.Stop();
        }
        _listeners.Clear();
    }

    private void ForceStopAll()
    {
        int listenerCount = _listeners.Count;
        LogMessage($"?? FORCE STOPPING: {listenerCount} active listeners due to plugin disable...");
        
        if (listenerCount > 0)
        {
            foreach (var listener in _listeners.ToList())
            {
                try
                {
                    LogMessage($"?? STOPPING LISTENER: {listener.Config.SearchId.Value} (Running: {listener.IsRunning}, Connecting: {listener.IsConnecting})");
                    listener.Stop();
                }
                catch (Exception ex)
                {
                    LogError($"? ERROR STOPPING LISTENER {listener.Config.SearchId.Value}: {ex.Message}");
                }
                finally
                {
                    _listeners.Remove(listener);
                }
            }
        }
        
        _recentItems.Clear();
        _teleportedItemInfo = null;
        _connectionQueue.Clear();
        
        LogMessage($"? FORCE STOP COMPLETE: {listenerCount} listeners stopped, {_listeners.Count} remaining");
    }

    private void StopDisabledListeners()
    {
        var listenersToRemove = new List<SearchListener>();

        foreach (var listener in _listeners.ToList())
        {
            // Check if the search itself is disabled OR its parent group is disabled
            bool searchStillActive = false;
            bool foundMatchingConfig = false;
            string disableReason = "";

            foreach (var group in Settings.LiveSearch.Groups)
            {
                foreach (var search in group.Searches)
                {
                    if (search.League.Value == listener.Config.League.Value &&
                        search.SearchId.Value == listener.Config.SearchId.Value)
                    {
                        foundMatchingConfig = true;

                        // CRITICAL: Group disable overrides everything
                        if (!group.Enable.Value)
                        {
                            disableReason = $"group '{group.Name.Value}' disabled";
                            searchStillActive = false;
                        }
                        else if (!search.Enable.Value)
                        {
                            disableReason = "search disabled";
                            searchStillActive = false;
                        }
                        else
                        {
                            searchStillActive = true;
                        }
                        break;
                    }
                }
                if (foundMatchingConfig) break;
            }

            // If we didn't find the config at all, or it's disabled, stop the listener
            if (!foundMatchingConfig || !searchStillActive)
            {
                if (!foundMatchingConfig)
                {
                    disableReason = "config not found";
                }
                LogMessage($"?? DISABLING: {listener.Config.SearchId.Value} - {disableReason}");
                listener.Stop();
                listenersToRemove.Add(listener);
            }
        }

        // Remove stopped listeners
        if (listenersToRemove.Count > 0)
        {
            LogMessage($"?? STOPPING: {listenersToRemove.Count} disabled listeners");
            foreach (var listener in listenersToRemove)
            {
                _listeners.Remove(listener);
            }
            LogMessage($"? STOPPED: {listenersToRemove.Count} listeners removed, {_listeners.Count} remaining");
        }
    }

    public void OnDisable()
    {
        LogMessage("?? ON DISABLE CALLED: Plugin is being disabled by framework");
        
        // Release Ctrl key if it's pressed during fast mode
        if (_fastModeCtrlPressed)
        {
            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            LogMessage("?? ON DISABLE: Released Ctrl key from fast mode");
            _fastModeCtrlPressed = false;
            _fastModePending = false;
            _fastModeClickCount = 0;
            _fastModeInInitialPhase = true;
        }
        
        ForceStopAll();
        
        // Additional safety check - ensure all listeners are stopped
        if (_listeners.Count > 0)
        {
            LogError($"?? WARNING: {_listeners.Count} listeners still active after OnDisable - forcing cleanup");
            _listeners.Clear();
        }
        
        LogMessage("? ON DISABLE COMPLETE: Plugin fully disabled");
    }

    public void OnPluginDestroy()
    {
        LogMessage("?? ON PLUGIN DESTROY: Plugin is being destroyed");
        ForceStopAll();
        LogMessage("? ON PLUGIN DESTROY COMPLETE: Plugin fully destroyed");
    }

    // DrawSettings method moved to LiveSearch.Gui.cs

    /// <summary>
    /// Gets the plugin's temp directory path dynamically
    /// </summary>
    /// <returns>The full path to the plugin's temp directory</returns>
    private string GetPluginTempDirectory()
    {
        // Try multiple approaches to find the correct temp directory
        string[] possiblePaths = GetPossibleTempDirectories();
        
        foreach (string tempDir in possiblePaths)
        {
            try
            {
                if (!Directory.Exists(tempDir))
                {
                    Directory.CreateDirectory(tempDir);
                    LogMessage($"?? CREATED TEMP DIRECTORY: {tempDir}");
                }
                
                LogMessage($"? USING TEMP DIRECTORY: {tempDir}");
                return tempDir;
            }
            catch (Exception ex)
            {
                LogDebug($"? FAILED TO USE TEMP DIRECTORY '{tempDir}': {ex.Message}");
            }
        }
        
        // Last resort fallback
        LogError($"? ALL TEMP DIRECTORY ATTEMPTS FAILED, USING CURRENT DIRECTORY: {Directory.GetCurrentDirectory()}");
        return Directory.GetCurrentDirectory();
    }

    /// <summary>
    /// Gets possible temp directory paths in order of preference
    /// </summary>
    /// <returns>Array of possible temp directory paths</returns>
    private string[] GetPossibleTempDirectories()
    {
        var paths = new List<string>();
        
        try
        {
            // Method 1: Based on assembly location (Plugins/Source/LiveSearch/ -> Plugins/Temp/LiveSearch/)
            string assemblyPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string pluginDir = Path.GetDirectoryName(assemblyPath);
            DirectoryInfo pluginsDir = Directory.GetParent(pluginDir)?.Parent;
            
            if (pluginsDir != null && pluginsDir.Name == "Plugins")
            {
                string pluginName = Path.GetFileName(pluginDir);
                string tempDir = Path.Combine(pluginsDir.FullName, "Temp", pluginName);
                paths.Add(tempDir);
                LogDebug($"?? METHOD 1 - Assembly-based: {tempDir}");
            }
        }
        catch (Exception ex)
        {
            LogDebug($"? METHOD 1 FAILED: {ex.Message}");
        }
        
        try
        {
            // Method 2: Look for Plugins directory in current working directory
            string currentDir = Directory.GetCurrentDirectory();
            string pluginsDir = Path.Combine(currentDir, "Plugins");
            
            if (Directory.Exists(pluginsDir))
            {
                string tempDir = Path.Combine(pluginsDir, "Temp", "LiveSearch");
                paths.Add(tempDir);
                LogDebug($"?? METHOD 2 - Current dir based: {tempDir}");
            }
        }
        catch (Exception ex)
        {
            LogDebug($"? METHOD 2 FAILED: {ex.Message}");
        }
        
        try
        {
            // Method 3: Look for Plugins directory in parent of current directory
            string currentDir = Directory.GetCurrentDirectory();
            string parentDir = Directory.GetParent(currentDir)?.FullName;
            if (parentDir != null)
            {
                string pluginsDir = Path.Combine(parentDir, "Plugins");
                if (Directory.Exists(pluginsDir))
                {
                    string tempDir = Path.Combine(pluginsDir, "Temp", "LiveSearch");
                    paths.Add(tempDir);
                    LogDebug($"?? METHOD 3 - Parent dir based: {tempDir}");
                }
            }
        }
        catch (Exception ex)
        {
            LogDebug($"? METHOD 3 FAILED: {ex.Message}");
        }
        
        // Method 4: Application data fallback
        string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ExileCore2", "Plugins", "Temp", "LiveSearch");
        paths.Add(appDataDir);
        LogDebug($"?? METHOD 4 - AppData fallback: {appDataDir}");
        
        return paths.ToArray();
    }

    /// <summary>
    /// Tests the temp directory functionality and logs the results
    /// </summary>
    public void TestTempDirectory()
    {
        LogMessage("?? TESTING TEMP DIRECTORY FUNCTIONALITY...");
        
        string tempDir = GetPluginTempDirectory();
        LogMessage($"?? TEMP DIRECTORY: {tempDir}");
        
        // Test file creation
        string testFile = Path.Combine(tempDir, "test.txt");
        try
        {
            File.WriteAllText(testFile, "Test file created by LiveSearch plugin");
            LogMessage($"? TEST FILE CREATED: {testFile}");
            
            // Clean up test file
            File.Delete(testFile);
            LogMessage($"??? TEST FILE CLEANED UP");
        }
        catch (Exception ex)
        {
            LogError($"? TEST FILE CREATION FAILED: {ex.Message}");
        }
        
        LogMessage("?? TEMP DIRECTORY TEST COMPLETE");
    }

    /// <summary>
    /// Updates an existing log entry to mark auto-buy as attempted
    /// </summary>
    /// <param name="itemName">Name of the item to update</param>
    /// <param name="searchId">Search ID to identify the entry</param>
    public void UpdateAutoBuyAttempt(string itemName, string searchId)
    {
        LogMessage($"?? UPDATE AUTO-BUY ATTEMPT CALLED: Item='{itemName}', SearchId='{searchId}'");

        try
        {
            if (!Settings.LiveSearch.SearchSettings.LogSearchResults.Value)
            {
                LogMessage("?? LOGGING DISABLED: Search results logging is disabled in settings");
                return;
            }

            // Get the plugin's temp directory path dynamically
            string pluginTempDir = GetPluginTempDirectory();
            string logFileName = "search_results.csv";

            // Ensure CSV extension
            if (!logFileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                logFileName = Path.ChangeExtension(logFileName, ".csv");
            }

            string logFilePath = Path.Combine(pluginTempDir, logFileName);
            LogMessage($"?? PLUGIN TEMP DIR: {pluginTempDir}");
            LogMessage($"?? FULL LOG FILE PATH: {logFilePath}");

            if (!File.Exists(logFilePath))
            {
                LogMessage($"? CSV FILE DOES NOT EXIST: {logFilePath}");
                return;
            }

            LogMessage($"? CSV FILE EXISTS: {logFilePath}");

            // Read all lines
            string[] lines = File.ReadAllLines(logFilePath);
            LogMessage($"?? READ {lines.Length} LINES FROM CSV FILE");

            if (lines.Length <= 1) // No data rows
            {
                LogMessage("?? CSV FILE HAS NO DATA ROWS (only header)");
                return;
            }

            // Update the matching entry
            bool foundMatch = false;
            LogMessage($"?? SEARCHING FOR LOG ENTRY: Item='{itemName}', SearchId='{searchId}'");
            LogMessage($"?? CSV FILE HAS {lines.Length} TOTAL LINES");

            for (int i = 1; i < lines.Length; i++) // Skip header
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue; // Skip empty lines

                string[] fields = ParseCsvLine(lines[i]);
                string csvItemName = fields.Length > 1 ? fields[1] : "";
                string csvSearchId = fields.Length > 4 ? fields[4] : "";
                string csvStatus = fields.Length > 6 ? fields[6] : "";

                LogMessage($"?? LINE {i}: Raw='{lines[i]}'");
                LogMessage($"?? LINE {i}: Parsed - Item='{csvItemName}', SearchId='{csvSearchId}', Status='{csvStatus}'");

                if (fields.Length >= 7)
                {
                    // Clean the strings for comparison (remove quotes and trim)
                    string cleanCsvItemName = csvItemName.Replace("\"", "").Trim();
                    string cleanCsvSearchId = csvSearchId.Replace("\"", "").Trim();
                    string cleanItemName = itemName.Replace("\"", "").Trim();
                    string cleanSearchId = searchId.Replace("\"", "").Trim();

                    LogMessage($"?? CLEANED: CSV Item='{cleanCsvItemName}', Search Item='{cleanItemName}'");
                    LogMessage($"?? CLEANED: CSV SearchId='{cleanCsvSearchId}', Search SearchId='{cleanSearchId}'");

                    // Try exact match first
                    if (cleanCsvItemName == cleanItemName && cleanCsvSearchId == cleanSearchId)
                    {
                        LogMessage($"? FOUND EXACT MATCH on line {i}: '{cleanCsvItemName}' with '{cleanCsvSearchId}'");
                        fields[6] = "AUTO-BUY ATTEMPTED"; // Update Purchase Status column
                        lines[i] = string.Join(",", fields.Select(f => EscapeCsvField(f)));
                        foundMatch = true;
                        LogMessage($"?? UPDATED LINE {i} TO: {lines[i]}");
                        break;
                    }
                    // Try partial match if exact fails (case-insensitive, substring matching)
                    else if (cleanCsvItemName.Contains(cleanItemName) || cleanItemName.Contains(cleanCsvItemName))
                    {
                        if (cleanCsvSearchId == cleanSearchId)
                        {
                            LogMessage($"? FOUND PARTIAL ITEM MATCH on line {i}: '{cleanCsvItemName}' contains/substring of '{cleanItemName}'");
                            fields[6] = "AUTO-BUY ATTEMPTED"; // Update Purchase Status column
                            lines[i] = string.Join(",", fields.Select(f => EscapeCsvField(f)));
                            foundMatch = true;
                            LogMessage($"?? UPDATED LINE {i} TO: {lines[i]}");
                            break;
                        }
                    }
                }
                else
                {
                    LogMessage($"?? LINE {i} HAS INSUFFICIENT FIELDS: {fields.Length}");
                }
            }

            if (!foundMatch)
            {
                LogMessage($"? NO MATCH FOUND for Item='{itemName}', SearchId='{searchId}'");
            }

            // Write back the updated lines
            File.WriteAllLines(logFilePath, lines);
            LogMessage($"? UPDATED AUTO-BUY STATUS: {itemName} marked as attempted");

        }
        catch (Exception ex)
        {
            LogError($"? FAILED TO UPDATE AUTO-BUY STATUS: {ex.Message}");
        }
    }

    /// <summary>
    /// Parses a CSV line into fields, handling quoted values
    /// </summary>
    private string[] ParseCsvLine(string line)
    {
        var fields = new List<string>();
        bool inQuotes = false;
        string currentField = "";

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    // Escaped quote
                    currentField += '"';
                    i++; // Skip next quote
                }
                else
                {
                    // Toggle quote state
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                // Field separator
                fields.Add(currentField);
                currentField = "";
            }
            else
            {
                currentField += c;
            }
        }

        // Add the last field
        fields.Add(currentField);

        return fields.ToArray();
    }

    /// <summary>
    /// Escapes a field for CSV format by wrapping in quotes if it contains commas, quotes, or newlines
    /// </summary>
    /// <param name="field">The field value to escape</param>
    /// <returns>The properly escaped CSV field</returns>
    private string EscapeCsvField(string field)
    {
        if (string.IsNullOrEmpty(field))
            return "\"\"";

        // If field contains comma, quote, or newline, wrap in quotes and escape internal quotes
        if (field.Contains(",") || field.Contains("\"") || field.Contains("\n") || field.Contains("\r"))
        {
            // Escape internal quotes by doubling them
            string escaped = field.Replace("\"", "\"\"");
            return $"\"{escaped}\"";
        }

        return field;
    }

    /// <summary>
    /// Logs search results to a text file with item name, price, and search name
    /// </summary>
    /// <param name="itemName">Name of the item</param>
    /// <param name="price">Price of the item</param>
    /// <param name="searchName">Name of the search that found this item</param>
    /// <param name="searchId">ID of the search</param>
    /// <param name="league">League name</param>
    /// <param name="autoBuyAttempted">Whether auto-buy was attempted for this item</param>
    private void LogSearchResult(string itemName, string price, string searchName, string searchId, string league, string autoBuyStatus = "MANUAL BUY")
    {
        try
        {
            LogMessage($"?? LOGGING ATTEMPT: LogSearchResults enabled = {Settings.LiveSearch.SearchSettings.LogSearchResults.Value}");

            if (!Settings.LiveSearch.SearchSettings.LogSearchResults.Value)
            {
                LogMessage("? LOGGING SKIPPED: Search results logging is disabled in settings");
                return;
            }

            // Get the plugin's temp directory path dynamically
            string pluginTempDir = GetPluginTempDirectory();
            LogMessage($"?? PLUGIN TEMP DIR: {pluginTempDir}");

            string logFileName = "search_results.csv";
            LogMessage("?? USING DEFAULT LOG FILE NAME: search_results.csv");

            // Ensure CSV extension
            if (!logFileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                logFileName = Path.ChangeExtension(logFileName, ".csv");
                LogMessage($"?? CHANGED EXTENSION TO CSV: {logFileName}");
            }

            // Combine the plugin temp directory with the log file name
            string logFilePath = Path.Combine(pluginTempDir, logFileName);
            LogMessage($"?? FULL LOG FILE PATH: {logFilePath}");

            // Ensure the directory exists
            string directory = Path.GetDirectoryName(logFilePath);
            LogMessage($"?? LOG DIRECTORY: {directory}");

            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
                LogMessage($"? CREATED LOG DIRECTORY: {directory}");
            }

            // Check if file exists and add CSV header if it's new
            bool isNewFile = !File.Exists(logFilePath);
            if (isNewFile)
            {
                string csvHeader = "Timestamp,Item Name,Price,Search Name,Search ID,League,Purchase Status,Auto Buy Enabled";
                File.WriteAllText(logFilePath, csvHeader + Environment.NewLine);
                LogMessage("?? CREATED NEW CSV FILE WITH HEADER");
            }

            // Format timestamp
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            bool autoBuyEnabled = Settings.LiveSearch.AutoFeatures.AutoBuy.Value;
            string autoBuyEnabledStatus = autoBuyEnabled ? "YES" : "NO";

            // Escape CSV fields that might contain commas or quotes
            string escapedItemName = EscapeCsvField(itemName);
            string escapedPrice = EscapeCsvField(price);
            string escapedSearchName = EscapeCsvField(searchName);
            string escapedLeague = EscapeCsvField(league);
            string escapedPurchaseStatus = EscapeCsvField(autoBuyStatus);

            // Create CSV line
            string csvLine = $"{timestamp},{escapedItemName},{escapedPrice},{escapedSearchName},{searchId},{escapedLeague},{escapedPurchaseStatus},{autoBuyEnabledStatus}";
            LogMessage($"?? WRITING CSV ENTRY: {csvLine}");

            // Use a lock to prevent concurrent access issues
            lock (_recentItemsLock)
            {
                File.AppendAllText(logFilePath, csvLine + Environment.NewLine);
                LogMessage($"? SUCCESSFULLY WROTE TO CSV FILE: {logFilePath}");
            }

            // Log debug message if debug mode is enabled
            if (Settings.LiveSearch.DebugMode.Value)
            {
                LogDebug($"?? LOGGED CSV: {csvLine}");
            }
        }
        catch (Exception ex)
        {
            LogError($"? FAILED TO LOG SEARCH RESULT: {ex.Message}");
            LogError($"? STACK TRACE: {ex.StackTrace}");
        }
    }

    /// <summary>
    /// Opens a trade search URL in the default browser
    /// </summary>
    /// <param name="searchId">The search ID to open</param>
    /// <param name="league">The league name</param>
    private void OpenSearchInBrowser(string searchId, string league)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(searchId))
            {
                LogError("? Cannot open search: Search ID is empty");
                return;
            }

            if (string.IsNullOrWhiteSpace(league))
            {
                league = "Rise of the Abyssal"; // Default league
            }

            string url = $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}/{searchId}";
            LogMessage($"?? Opening search in browser: {url}");
            
            ShellExecute(IntPtr.Zero, "open", url, null, null, 1);
        }
        catch (Exception ex)
        {
            LogError($"? Failed to open search in browser: {ex.Message}");
        }
    }

    /// <summary>
    /// Opens all enabled searches in the browser
    /// </summary>
    partial void OpenAllEnabledSearchesInBrowserInternal()
    {
        try
        {
            if (Settings?.LiveSearch.Groups == null || Settings.LiveSearch.Groups.Count == 0)
            {
                LogMessage("?? No search groups configured");
                return;
            }

            var enabledSearches = new List<(string searchId, string league, string name)>();
            
            foreach (var group in Settings.LiveSearch.Groups)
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

            if (enabledSearches.Count == 0)
            {
                LogMessage("?? No enabled searches found");
                return;
            }

            LogMessage($"?? Opening {enabledSearches.Count} enabled searches in browser...");
            
            foreach (var (searchId, league, name) in enabledSearches)
            {
                LogMessage($"  ? Opening: {name} ({searchId})");
                OpenSearchInBrowser(searchId, league);
                
                // Add configurable delay between opening tabs to prevent overwhelming the browser
                int delayMs = Settings.LiveSearch.SearchSettings.BrowserTabDelay.Value * 1000; // Convert seconds to milliseconds
                LogMessage($"  ? Waiting {Settings.LiveSearch.SearchSettings.BrowserTabDelay.Value} seconds before opening next tab...");
                System.Threading.Thread.Sleep(delayMs);
            }

            LogMessage($"? Successfully opened {enabledSearches.Count} searches in browser");
        }
        catch (Exception ex)
        {
            LogError($"? Failed to open enabled searches: {ex.Message}");
        }
    }


    /// <summary>
    /// Execute the complete auto stash routine
    /// </summary>
    private async Task ExecuteAutoStashRoutine()
    {
        try
        {
            _autoStashInProgress = true;
            _autoStashStartTime = DateTime.Now;

            LogMessage("?? AUTO STASH: Starting auto stash routine...");

            // Add overall timeout (5 minutes)
            var timeoutTask = Task.Delay(300000); // 5 minutes
            var stashTask = ExecuteAutoStashSteps();
            
            var completedTask = await Task.WhenAny(stashTask, timeoutTask);
            
            if (completedTask == timeoutTask)
            {
                LogMessage("? AUTO STASH: Process timed out after 5 minutes");
                return;
            }

            await stashTask; // Get any exceptions from the actual task
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH ERROR: {ex.Message}");
        }
        finally
        {
            // Step 7: Resume auto TP
            _autoTpPaused = false;
            _autoStashInProgress = false;
            LogMessage("?? AUTO STASH: Resumed auto teleporting");
        }
    }

    /// <summary>
    /// Execute the individual steps of the auto stash routine
    /// </summary>
    private async Task ExecuteAutoStashSteps()
    {
        // Pre-check: Ensure we're not in a loading state
        if (GameController.IsLoading || !GameController.InGame)
        {
            LogMessage("? AUTO STASH: Cannot proceed - game is loading or not in game");
            return;
        }
        
        // Step 1: Check if inventory is full (2x4 space check)
        if (!IsInventoryFullFor2x4Item())
        {
            return;
        }

        LogMessage("?? AUTO STASH: Inventory is full (no 2x4 space), proceeding with stash routine...");

        // Step 2: Pause auto TP
        _autoTpPaused = true;
        LogMessage("?? AUTO STASH: Paused auto teleporting");

        // Step 3: Go to hideout
        LogMessage("?? AUTO STASH: Teleporting to hideout...");
        await TravelToHideoutForStash();

        // Post-travel check: Ensure we're still in a valid state
        if (GameController.IsLoading || !GameController.InGame)
        {
            LogMessage("? AUTO STASH: Game entered loading state after travel, aborting");
            return;
        }

        // Step 4: Find and click stash
        LogMessage("?? AUTO STASH: Looking for stash...");
        if (!await FindAndClickStash())
        {
            LogMessage("? AUTO STASH: Failed to find or click stash");
            return;
        }

        // Step 5: Wait for stash to open
        LogMessage("? AUTO STASH: Waiting for stash to open...");
        if (!await WaitForStashToOpen())
        {
            LogMessage("? AUTO STASH: Stash failed to open");
            return;
        }

        // Step 6: Dump items to stash
        LogMessage("?? AUTO STASH: Dumping items to stash...");
        await DumpItemsToStash();

        LogMessage("? AUTO STASH: Auto stash routine completed successfully!");
    }

    /// <summary>
    /// Check if inventory is full (specifically checking for 2x4 item space)
    /// </summary>
    private bool IsInventoryFullFor2x4Item()
    {
        try
        {
            var inventoryItems = GameController.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems;
            
            // Track each inventory slot (12x5 grid)
            bool[,] inventorySlot = new bool[12, 5];

            // Mark used slots
            foreach (var inventoryItem in inventoryItems)
            {
                int x = inventoryItem.PosX;
                int y = inventoryItem.PosY;
                int height = inventoryItem.SizeY;
                int width = inventoryItem.SizeX;
                
                for (int row = x; row < x + width; row++)
                {
                    for (int col = y; col < y + height; col++)
                    {
                        if (row >= 0 && row < 12 && col >= 0 && col < 5)
                        {
                            inventorySlot[row, col] = true;
                        }
                    }
                }
            }

            // Check if there's space for a 2x4 item
            for (int x = 0; x <= 12 - 2; x++) // 2 width
            {
                for (int y = 0; y <= 5 - 4; y++) // 4 height
                {
                    bool canFit = true;
                    for (int checkX = x; checkX < x + 2; checkX++)
                    {
                        for (int checkY = y; checkY < y + 4; checkY++)
                        {
                            if (inventorySlot[checkX, checkY])
                            {
                                canFit = false;
                                break;
                            }
                        }
                        if (!canFit) break;
                    }
                    
                    if (canFit)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH: Error checking inventory fullness: {ex.Message}");
            return false; // Assume not full if we can't check
        }
    }

    /// <summary>
    /// Travel to hideout for stash operation
    /// </summary>
    private async Task TravelToHideoutForStash()
    {
        try
        {
            // Press Enter to open chat
            try
            {
                keybd_event(0x0D, 0, KEYEVENTF_KEYDOWN, UIntPtr.Zero); // Enter key down
                await Task.Delay(50);
                keybd_event(0x0D, 0, KEYEVENTF_KEYUP, UIntPtr.Zero); // Enter key up
                await Task.Delay(100);
            }
            catch (Exception ex)
            {
                LogError($"? AUTO STASH: Error pressing Enter: {ex.Message}");
                return;
            }

            // Type /hideout command using SendKeys only
            string hideoutCommand = "/hideout";
            try
            {
                // Use SendKeys for the entire command including Enter
                System.Windows.Forms.SendKeys.SendWait(hideoutCommand + "{ENTER}");
                await Task.Delay(200); // Give more time for the command to process
            }
            catch (Exception ex)
            {
                LogError($"? AUTO STASH: Error typing hideout command: {ex.Message}");
                return;
            }

            // Wait for area change (loading screen)
            await WaitForAreaLoad();
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH: Error traveling to hideout: {ex.Message}");
        }
    }

    /// <summary>
    /// Wait for area to finish loading
    /// </summary>
    private async Task WaitForAreaLoad()
    {
        int maxWaitTime = 30000; // 30 seconds max
        int waitTime = 0;
        
        // Wait for any loading to complete first
        while (waitTime < maxWaitTime)
        {
            bool isLoading = GameController.IsLoading;
            
            if (isLoading)
            {
                await Task.Delay(500);
                waitTime += 500;
            }
            else
            {
                break;
            }
        }
        
        // Now wait for area to stabilize (not loading AND not in transition state)
        waitTime = 0;
        while (waitTime < maxWaitTime)
        {
            bool isLoading = GameController.IsLoading;
            bool inGame = GameController.InGame;
            string currentArea = GameController?.Area?.CurrentArea?.Name ?? "unknown";
            
            if (isLoading || !inGame)
            {
                await Task.Delay(500);
                waitTime += 500;
            }
            else
            {
                // Additional check: make sure we're actually in a hideout area
                if (currentArea.ToLower().Contains("hideout"))
                {
                    LogMessage("? AUTO STASH: Area loaded successfully");
                    await Task.Delay(2000); // Give it extra time to fully load
                    return;
                }
                else
                {
                    await Task.Delay(500);
                    waitTime += 500;
                }
            }
        }
        
        LogMessage("?? AUTO STASH: Area load timeout, continuing anyway...");
    }

    /// <summary>
    /// Find and click the stash
    /// </summary>
    private async Task<bool> FindAndClickStash()
    {
        try
        {
            // Try multiple times to find the stash
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                var itemsOnGround = GameController.IngameState.IngameUi.ItemsOnGroundLabels;
                
                if (itemsOnGround == null)
                {
                    await Task.Delay(1000);
                    continue;
                }
                
                int stashFound = 0;
                foreach (var label in itemsOnGround)
                {
                    if (label?.Label?.Text == "Stash")
                    {
                        stashFound++;
                        var position = label.Label.GetClientRect().Center;
                        LogMessage($"?? AUTO STASH: Found stash, clicking...");
                        
                        // Click on the stash
                        try
                        {
                            System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)position.X, (int)position.Y);
                            await Task.Delay(100);
                            
                            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            await Task.Delay(50);
                            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                        }
                        catch (Exception ex)
                        {
                            LogError($"? AUTO STASH: Error clicking on stash: {ex.Message}");
                            return false;
                        }
                        
                        return true;
                    }
                }

                await Task.Delay(1000);
            }

            LogMessage("? AUTO STASH: Stash not found after 5 attempts");
            return false;
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH: Error finding/clicking stash: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Wait for stash to open
    /// </summary>
    private async Task<bool> WaitForStashToOpen()
    {
        int maxWaitTime = 10000; // 10 seconds max
        int waitTime = 0;
        
        while (waitTime < maxWaitTime)
        {
            bool isVisible = GameController.IngameState.IngameUi.StashElement.IsVisible;
            
            if (isVisible)
            {
                return true;
            }
            
            await Task.Delay(200);
            waitTime += 200;
        }
        
        LogMessage("? AUTO STASH: Stash failed to open within timeout");
        return false;
    }

    /// <summary>
    /// Dump items from inventory to stash using HighlightedItems logic
    /// </summary>
    private async Task DumpItemsToStash()
    {
        try
        {
            var inventoryItems = GameController.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems
                .Where(x => !IsInIgnoreCell(x))
                .OrderBy(x => x.PosX)
                .ThenBy(x => x.PosY)
                .ToList();

            int itemsProcessed = 0;
            foreach (var item in inventoryItems)
            {
                itemsProcessed++;
                
                if (!GameController.IngameState.IngameUi.InventoryPanel.IsVisible)
                {
                    LogMessage("? AUTO STASH: Inventory panel closed, stopping item dump");
                    break;
                }

                if (!GameController.IngameState.IngameUi.StashElement.IsVisible)
                {
                    LogMessage("? AUTO STASH: Stash closed, stopping item dump");
                    break;
                }

                await MoveItemToStash(item);
                await Task.Delay(200); // Increased delay between items to prevent system overload
            }

            LogMessage("? AUTO STASH: Item dump completed");
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH: Error dumping items: {ex.Message}");
        }
    }

    /// <summary>
    /// Move a single item to stash
    /// </summary>
    private async Task MoveItemToStash(ServerInventory.InventSlotItem item)
    {
        try
        {
            var itemRect = item.GetClientRect();
            var itemPosition = itemRect.Center;

            // Press Ctrl and Shift keys
            try
            {
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, UIntPtr.Zero);
                keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYDOWN, UIntPtr.Zero);
                await Task.Delay(10);

                // Move mouse to item
                System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)itemPosition.X, (int)itemPosition.Y);
                await Task.Delay(20);

                // Click and drag
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                await Task.Delay(5);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                await Task.Delay(5);

                // Release Ctrl and Shift keys
                keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch (Exception ex)
            {
                LogError($"? AUTO STASH: Error during item move: {ex.Message}");
                // Try to release Ctrl and Shift keys if they're still pressed
                try
                {
                    keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                    keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                }
                catch { }
                throw;
            }
        }
        catch (Exception ex)
        {
            LogError($"? AUTO STASH: Error moving item: {ex.Message}");
        }
    }

    /// <summary>
    /// Check if item is in ignore cell (copied from HighlightedItems logic)
    /// </summary>
    private bool IsInIgnoreCell(ServerInventory.InventSlotItem inventItem)
    {
        var inventPosX = inventItem.PosX;
        var inventPosY = inventItem.PosY;

        if (inventPosX < 0 || inventPosX >= 12)
            return true;
        if (inventPosY < 0 || inventPosY >= 5)
            return true;

        // For now, we don't have ignore cells configured, so return false
        // This can be extended later if needed
        return false;
    }

    /// <summary>
    /// Queue items for burst-protected processing
    /// </summary>
    private void QueueItemsForProcessing(string[] itemIds, Action<string> logMessage, Action<string> logError, string sessionId, SearchListener listener)
    {
        if (!Settings.LiveSearch.RateLimiting.BurstProtection.Value)
        {
            // Fallback to immediate processing if burst protection is disabled
            ProcessItemsImmediately(itemIds, logMessage, logError, sessionId, listener);
            return;
        }

        lock (_burstLock)
        {
            // Check queue size limit
            if (Settings.LiveSearch.RateLimiting.BurstQueueSize.Value > 0 && _burstQueue.Count >= Settings.LiveSearch.RateLimiting.BurstQueueSize.Value)
            {
                logMessage($"?? BURST QUEUE FULL: Dropping {itemIds.Length} items (queue limit: {Settings.LiveSearch.RateLimiting.BurstQueueSize.Value})");
                return;
            }

            // Queue each item as a separate action, capturing the listener context
            foreach (var itemId in itemIds)
            {
                _burstQueue.Enqueue(() => ProcessSingleItem(itemId, logMessage, logError, sessionId, listener));
            }

            logMessage($"?? QUEUED: {itemIds.Length} items (queue size: {_burstQueue.Count})");
        }
    }

    /// <summary>
    /// Process a single item (for burst protection)
    /// </summary>
    private async void ProcessSingleItem(string itemId, Action<string> logMessage, Action<string> logError, string sessionId, SearchListener listener)
    {
        try
        {
            if (listener == null)
            {
                logError("? No listener provided for item processing");
                return;
            }

            // Use the existing ProcessItemsImmediately method with single item
            await listener.ProcessItemsImmediately(new[] { itemId }, logMessage, logError, sessionId);
        }
        catch (Exception ex)
        {
            logError($"? Error processing single item {itemId}: {ex.Message}");
        }
    }

    /// <summary>
    /// Process burst queue with rate limiting
    /// </summary>
    private void ProcessBurstQueue()
    {
        if (!Settings.LiveSearch.RateLimiting.BurstProtection.Value || _burstQueue.Count == 0)
            return;

        lock (_burstLock)
        {
            // Reset counter if we're in a new second
            var now = DateTime.Now;
            if (now.Second != _currentSecond.Second)
            {
                _itemsProcessedThisSecond = 0;
                _currentSecond = now;
            }

            // Check if we've hit the rate limit for this second
            if (_itemsProcessedThisSecond >= Settings.LiveSearch.RateLimiting.MaxItemsPerSecond.Value)
            {
                return; // Wait for next second
            }

            // Process items up to the rate limit
            int itemsToProcess = Math.Min(
                Settings.LiveSearch.RateLimiting.MaxItemsPerSecond.Value - _itemsProcessedThisSecond,
                _burstQueue.Count
            );

            for (int i = 0; i < itemsToProcess; i++)
            {
                if (_burstQueue.Count > 0)
                {
                    var action = _burstQueue.Dequeue();
                    try
                    {
                        action();
                        _itemsProcessedThisSecond++;
                    }
                    catch (Exception ex)
                    {
                        LogError($"? Error executing burst queue action: {ex.Message}");
                    }
                }
            }

            if (itemsToProcess > 0)
            {
                LogMessage($"? BURST PROCESSED: {itemsToProcess} items (remaining: {_burstQueue.Count})");
            }
        }
    }

    /// <summary>
    /// Process items immediately (original behavior)
    /// </summary>
    private async void ProcessItemsImmediately(string[] itemIds, Action<string> logMessage, Action<string> logError, string sessionId, SearchListener listener = null)
    {
        // Find the appropriate listener for this item
        if (listener == null)
        {
            listener = _listeners.FirstOrDefault(l => l.Config.SearchId.Value != null);
        }
        if (listener == null)
        {
            logError("? No active listener found for item processing");
            return;
        }

        await listener.ProcessItemsImmediately(itemIds, logMessage, logError, sessionId);
    }

    /// <summary>
    /// Properly dispose of resources to prevent crashes when plugin stops/reloads
    /// </summary>
    partial void DisposeLiveSearch()
    {
        try
        {
            _isDisposed = true;
            
            // Cancel all pending audio tasks
            _audioDisposalToken?.Cancel();
            
            // Wait a short time for tasks to complete
            Thread.Sleep(100);
            
            // Dispose audio resources
            _audioDisposalToken?.Dispose();
            _audioSemaphore?.Dispose();
            
            // Stop all listeners
            foreach (var listener in _listeners.ToList())
            {
                try
                {
                    listener?.Stop();
                }
                catch (Exception ex)
                {
                    LogError($"Error stopping listener during disposal: {ex.Message}");
                }
            }
            
            _listeners.Clear();
            
            LogMessage("Plugin disposed successfully");
        }
        catch (Exception ex)
        {
            LogError($"Error during plugin disposal: {ex.Message}");
        }
        finally
        {
            base.Dispose();
        }
    }
}
