# Final Integration Guide for TradeUtils

## Current Status

### ✅ Completed
1. **Directory Structure**: All directories created with resource files copied
2. **Settings Architecture**: TradeUtilsSettings with tileable dropdowns working
3. **Project File**: TradeUtils.csproj created with all dependencies
4. **Utility Files**: All utility classes copied and namespaces updated
5. **LiveSearch Files**: All partial classes copied and namespaces updated
6. **Models**: TradeModels.cs ready

### ⏳ Remaining Work

#### 1. Fix Settings References in LiveSearch Files
Run the PowerShell script: `.\COMPLETION_SCRIPT.ps1`

This will:
- Replace `Settings.` with `LiveSearchSettings.` in all LiveSearch files
- Rename override methods to partial methods
- Create LowerPrice stub file

#### 2. Complete LowerPrice Integration
Copy all methods from `LowerPrice.cs` to `TradeUtils.LowerPrice.cs`:

**Methods to copy:**
- `CalculateNewPrice()`
- `UpdateAllItemPrices()`
- `IsItemLocked()`
- `IsElementOrChildrenLocked()`
- `RenderTimerDisplay()`
- `RenderValueDisplay()`
- `CalculateItemValues()`
- `FindPriceInChildren()`
- `FindPriceInAllText()`
- `GetAllTextFromElement()`
- `GetRate()`
- `PlaySoundNotification()`
- `UpdateCurrencyRates()`

**Important replacements:**
- `Settings.` → `LowerPriceSettings.`
- Add `_lowerPrice` prefix to all private fields
- Update field references throughout

#### 3. Remove Duplicate Methods
Remove these methods from `TradeUtils.LiveSearch.Main.cs` as they're already in `TradeUtils.cs`:
- Keep only the implementation code
- The method signatures are already declared as `partial` in TradeUtils.cs

#### 4. Fix Return Types
In `TradeUtils.LiveSearch.Main.cs`:
- Change `public override Job Tick()` returns to just execute code
- Remove `return null;` statements
- Method should be `partial void TickLiveSearch()` instead

## Quick Start Guide

1. **Run the completion script:**
   ```powershell
   cd TradeUtils
   .\COMPLETION_SCRIPT.ps1
   ```

2. **Manual completion:**
   - Open `LowerPrice-master\LowerPrice.cs`
   - Copy all methods to `TradeUtils.LowerPrice.cs`
   - Do find/replace: `Settings.` → `LowerPriceSettings.`
   - Add `_lowerPrice` prefix to field names

3. **Test compilation:**
   ```powershell
   dotnet build TradeUtils.csproj
   ```

4. **Fix any errors:**
   - Check linter errors
   - Fix missing references
   - Ensure all namespaces are correct

## Settings Access Pattern

The plugin uses wrapper properties to simplify Settings access:

```csharp
// In TradeUtils.cs
private LiveSearchSubSettings LiveSearchSettings => Settings.LiveSearch;
private LowerPriceSubSettings LowerPriceSettings => Settings.LowerPrice;
```

This means:
- LiveSearch code uses `LiveSearchSettings.X` instead of `Settings.LiveSearch.X`
- LowerPrice code uses `LowerPriceSettings.X` instead of `Settings.LowerPrice.X`

## File Structure Summary

```
TradeUtils/
├── TradeUtils.cs                           # Main plugin (orchestrator)
├── TradeUtilsSettings.cs                   # Settings with sub-plugin dropdowns
├── TradeUtils.LiveSearch.Main.cs           # LiveSearch core logic
├── TradeUtils.LiveSearch.SearchListener.cs # WebSocket listener
├── TradeUtils.LiveSearch.Gui.cs            # GUI rendering
├── TradeUtils.LiveSearch.Teleport.cs       # Teleport functionality
├── TradeUtils.LowerPrice.cs                # LowerPrice logic (TO COMPLETE)
├── RecentItem.cs                           # Shared models
├── RateLimiter.cs                          # Rate limiting utility
├── EncryptedSettings.cs                    # Secure storage
├── SecureSessionManager.cs                 # Credential management
├── Models/TradeModels.cs                   # API models
├── Utils/Mouse.cs                          # Mouse utilities
├── Utils/Keyboard.cs                       # Keyboard utilities
└── TradeUtils.csproj                       # Project file
```

## Testing Checklist

- [ ] Plugin compiles without errors
- [ ] Plugin loads in ExileCore2
- [ ] LiveSearch can be enabled via Settings → TradeUtils → LiveSearch Settings
- [ ] LowerPrice can be enabled via Settings → TradeUtils → LowerPrice Settings
- [ ] LiveSearch works when enabled alone
- [ ] LowerPrice works when enabled alone
- [ ] Both work together when both enabled
- [ ] Disabling LiveSearch stops live searches
- [ ] Disabling LowerPrice stops price updates
- [ ] Settings dropdowns collapse/expand correctly

## Troubleshooting

### Compilation Errors

**Error**: `Settings does not contain a definition for 'X'`
- **Fix**: Change `Settings.X` to either `LiveSearchSettings.X` or `LowerPriceSettings.X`

**Error**: `Cannot override inherited member`
- **Fix**: Remove `override` keyword and use `partial` instead

**Error**: `Method must have a return type`
- **Fix**: Change `partial void MethodName()` declarations match implementations

### Runtime Errors

**Error**: NullReferenceException in Settings
- **Fix**: Ensure Settings.LiveSearch and Settings.LowerPrice are initialized in constructor

**Error**: Plugin doesn't appear in menu
- **Fix**: Check that TradeUtils.csproj is in the correct Plugins folder

## Next Plugin Addition Template

To add a third sub-plugin (e.g., "PriceChecker"):

1. **Add settings class** to `TradeUtilsSettings.cs`:
```csharp
[Submenu(CollapsedByDefault = false)]
public class PriceCheckerSubSettings
{
    [Menu("Enable PriceChecker", "...")]
    public ToggleNode Enable { get; set; } = new ToggleNode(true);
    // ... other settings
}
```

2. **Add to main settings**:
```csharp
[Submenu(CollapsedByDefault = true)]
[Menu("PriceChecker Settings")]
public PriceCheckerSubSettings PriceChecker { get; set; }
```

3. **Create** `TradeUtils.PriceChecker.cs` with partial methods

4. **Add wrapper** in `TradeUtils.cs`:
```csharp
private PriceCheckerSubSettings PriceCheckerSettings => Settings.PriceChecker;
```

5. **Update Initialise/Render** in `TradeUtils.cs`:
```csharp
if (Settings.PriceChecker.Enable.Value)
{
    InitializePriceChecker();
}
```

## Support

If you encounter issues:
1. Check the MERGE_SUMMARY.md for implementation details
2. Review the original plugin code for reference
3. Verify all namespaces are `TradeUtils` not `LiveSearch` or `LowerPrice`
4. Ensure Settings wrapper properties are used correctly

