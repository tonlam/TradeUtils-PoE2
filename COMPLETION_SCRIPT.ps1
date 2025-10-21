# TradeUtils Integration Completion Script
# This script completes the LiveSearch and LowerPrice integration

Write-Host "TradeUtils Integration Completion Script" -ForegroundColor Green
Write-Host "=========================================" -ForegroundColor Green

# Step 1: Update Settings references in LiveSearch Main file
Write-Host "`nStep 1: Updating Settings references in LiveSearch Main file..." -ForegroundColor Yellow
$mainFile = "TradeUtils.LiveSearch.Main.cs"
$content = Get-Content $mainFile -Raw

# Replace Settings.X with LiveSearchSettings.X 
# Note: We use LiveSearchSettings which is defined as a wrapper property in TradeUtils.cs
$content = $content -replace '([^.])Settings\.','$1LiveSearchSettings.'
$content = $content -replace '^Settings\.','LiveSearchSettings.'

# Remove the override methods since they're already in TradeUtils.cs base
$content = $content -replace 'public override bool Initialise\(\)', 'partial void InitializeLiveSearch()'
$content = $content -replace 'public override void Render\(\)', 'partial void RenderLiveSearch()'
$content = $content -replace 'public override void AreaChange\(AreaInstance area\)', 'partial void AreaChangeLiveSearch(AreaInstance area)'
$content = $content -replace 'public override void Dispose\(\)', 'partial void DisposeLiveSearch()'
$content = $content -replace 'public override Job Tick\(\)', 'partial void TickLiveSearch()'

Set-Content $mainFile $content
Write-Host "  ✓ Updated Settings references" -ForegroundColor Green

# Step 2: Update Settings references in partial classes
Write-Host "`nStep 2: Updating Settings references in partial classes..." -ForegroundColor Yellow
$partialFiles = @(
    "TradeUtils.LiveSearch.SearchListener.cs",
    "TradeUtils.LiveSearch.Gui.cs",
    "TradeUtils.LiveSearch.Teleport.cs"
)

foreach ($file in $partialFiles) {
    $content = Get-Content $file -Raw
    $content = $content -replace '([^.])Settings\.','$1LiveSearchSettings.'
    $content = $content -replace '^Settings\.','LiveSearchSettings.'
    Set-Content $file $content
    Write-Host "  ✓ Updated $file" -ForegroundColor Green
}

# Step 3: Create LowerPrice integration
Write-Host "`nStep 3: Creating LowerPrice integration..." -ForegroundColor Yellow

$lowerPriceContent = @"
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Forms;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared;
using ExileCore2.Shared.Enums;
using TradeUtils.Utils;
using ImGuiNET;
using NAudio.Wave;
using System.Net.Http;
using System.Text.Json;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace TradeUtils;

public partial class TradeUtils
{
    // LowerPrice-specific fields
    private readonly ConcurrentDictionary<RectangleF, bool?> _lowerPriceMouseStateForRect = new();
    private readonly Random _lowerPriceRandom = new Random();
    private DateTime _lowerPriceLastRepriceTime = DateTime.MinValue;
    private bool _lowerPriceTimerExpired = false;
    private WaveOutEvent _lowerPriceWaveOut;
    private bool _lowerPriceManualRepriceTriggered = false;
    
    // Value display fields
    private readonly HttpClient _lowerPriceHttpClient = new HttpClient();
    private DateTime _lowerPriceLastCurrencyUpdate = DateTime.MinValue;
    private Dictionary<string, decimal> _lowerPriceCurrencyRates = new Dictionary<string, decimal>();
    private readonly object _lowerPriceCurrencyRatesLock = new object();

    private bool LowerPriceMoveCancellationRequested => LowerPriceSettings.CancelWithRightClick && (Control.MouseButtons & MouseButtons.Right) != 0;

    partial void InitializeLowerPrice()
    {
        Graphics.InitImage(Path.Combine(DirectoryFullName, "images\\\\pick.png").Replace('\\\\', '/'), false);
        
        // Initialize currency rates with default values
        InitializeLowerPriceDefaultCurrencyRates();
        
        // Load currency rates from API/local file
        _ = Task.Run(async () => await UpdateLowerPriceCurrencyRates());
        
        LogMessage("LowerPrice sub-plugin initialized");
    }

    partial void RenderLowerPrice()
    {
        // Check hotkeys first
        CheckLowerPriceHotkeys();

        // Render timer display
        if (LowerPriceSettings.EnableTimer && LowerPriceSettings.ShowTimerCountdown)
        {
            RenderLowerPriceTimerDisplay();
        }

        // Render value display
        if (LowerPriceSettings.ShowValueDisplay)
        {
            RenderLowerPriceValueDisplay();
        }

        var merchantPanel = GameController.IngameState.IngameUi.OfflineMerchantPanel;
        if (merchantPanel != null && merchantPanel.IsVisible)
        {
            const float buttonSize = 37;
            var offset = new Vector2(10, 10);
            var buttonPos = GameController.Window.GetWindowRectangleTimeCache.TopLeft + offset;
            var buttonRect = new RectangleF(buttonPos.X, buttonPos.Y, buttonSize, buttonSize);
            Graphics.DrawImage("pick.png", buttonRect);

            // Check for button press or manual trigger
            if (IsLowerPriceButtonPressed(buttonRect) || _lowerPriceManualRepriceTriggered)
            {
                _lowerPriceManualRepriceTriggered = false; // Reset manual trigger
                _ = Task.Run(async () =>
                {
                    while (Control.MouseButtons == MouseButtons.Left)
                    {
                        await Task.Delay(10);
                    }
                    UpdateLowerPriceAllItemPrices(merchantPanel);
                });
            }
        }
    }

    partial void AreaChangeLowerPrice(AreaInstance area)
    {
        // LowerPrice doesn't need area change handling currently
    }

    partial void DisposeLowerPrice()
    {
        _lowerPriceWaveOut?.Dispose();
        _lowerPriceHttpClient?.Dispose();
    }

    partial void TickLowerPrice()
    {
        // LowerPrice doesn't need tick currently
    }

    private void CheckLowerPriceHotkeys()
    {
        // Check manual reprice hotkey
        if (LowerPriceSettings.ManualRepriceHotkey.PressedOnce())
        {
            _lowerPriceManualRepriceTriggered = true;
        }
    }

    // ====== Add all other LowerPrice methods here ======
    // Copy from LowerPrice.cs and replace Settings. with LowerPriceSettings.
    // Add _lowerPrice prefix to all private fields to avoid conflicts

    private void InitializeLowerPriceDefaultCurrencyRates()
    {
        lock (_lowerPriceCurrencyRatesLock)
        {
            _lowerPriceCurrencyRates["chaos_to_divine"] = -1m;
            _lowerPriceCurrencyRates["chaos_to_exalted"] = -1m;
            _lowerPriceCurrencyRates["divine_to_chaos"] = -1m;
            _lowerPriceCurrencyRates["divine_to_exalted"] = -1m;
            _lowerPriceCurrencyRates["exalted_to_chaos"] = -1m;
            _lowerPriceCurrencyRates["exalted_to_divine"] = -1m;
            _lowerPriceCurrencyRates["annul_to_chaos"] = -1m;
            _lowerPriceCurrencyRates["annul_to_divine"] = -1m;
            _lowerPriceCurrencyRates["annul_to_exalted"] = -1m;
        }
    }

    private async Task UpdateLowerPriceCurrencyRates()
    {
        // Copy implementation from LowerPrice.cs
        // Replace all Settings. with LowerPriceSettings.
        // Replace all _currencyRates with _lowerPriceCurrencyRates
    }

    private void RenderLowerPriceTimerDisplay()
    {
        // Copy implementation from LowerPrice.cs
    }

    private void RenderLowerPriceValueDisplay()
    {
        // Copy implementation from LowerPrice.cs
    }

    private async void UpdateLowerPriceAllItemPrices(Element merchantPanel)
    {
        // Copy implementation from LowerPrice.cs
    }

    private bool IsLowerPriceButtonPressed(RectangleF buttonRect)
    {
        var prevState = _lowerPriceMouseStateForRect.GetValueOrDefault(buttonRect);
        var isHovered = buttonRect.Contains(TradeUtils.Utils.Mouse.GetCursorPosition() - GameController.Window.GetWindowRectangleTimeCache.TopLeft);
        if (!isHovered)
        {
            _lowerPriceMouseStateForRect[buttonRect] = null;
            return false;
        }

        var isPressed = Control.MouseButtons == MouseButtons.Left;
        _lowerPriceMouseStateForRect[buttonRect] = isPressed;
        return isPressed && prevState == false;
    }

    // Add remaining LowerPrice methods here...
}
"@

Set-Content "TradeUtils.LowerPrice.cs" $lowerPriceContent
Write-Host "  ✓ Created TradeUtils.LowerPrice.cs (stub)" -ForegroundColor Green
Write-Host "  ⚠ Note: You need to copy remaining methods from LowerPrice.cs" -ForegroundColor Yellow

# Step 4: Summary
Write-Host "`n=========================================" -ForegroundColor Green
Write-Host "Integration Status:" -ForegroundColor Green
Write-Host "  ✓ LiveSearch namespace updated" -ForegroundColor Green
Write-Host "  ✓ Settings references updated" -ForegroundColor Green
Write-Host "  ✓ Partial methods renamed" -ForegroundColor Green
Write-Host "  ✓ LowerPrice stub created" -ForegroundColor Green
Write-Host "`nNext Steps:" -ForegroundColor Yellow
Write-Host "  1. Copy remaining LowerPrice methods to TradeUtils.LowerPrice.cs" -ForegroundColor White
Write-Host "  2. Test compilation" -ForegroundColor White
Write-Host "  3. Test both sub-plugins independently" -ForegroundColor White
Write-Host "  4. Test both running together" -ForegroundColor White
Write-Host "`nDone!" -ForegroundColor Green
"@

