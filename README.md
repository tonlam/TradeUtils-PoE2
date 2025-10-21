# TradeUtils Plugin

## Overview
TradeUtils is a merged plugin that combines LiveSearch and LowerPrice functionality into a single plugin with tileable sub-plugin architecture.

## Sub-Plugins

### 1. LiveSearch
- Live trade search monitoring via WebSocket
- Auto-teleport functionality
- Item tracking and notification
- **Enable/Disable:** Settings → TradeUtils → LiveSearch Settings → Enable LiveSearch

### 2. LowerPrice
- Automatic price reduction for trade items
- Value display for merchant panel
- Timer notifications
- **Enable/Disable:** Settings → TradeUtils → LowerPrice Settings → Enable LowerPrice

## Settings Structure
The settings are organized with collapsible dropdowns:
- **TradeUtils** (Main enable/disable)
  - **LiveSearch Settings** (Collapsible dropdown)
    - Enable LiveSearch checkbox
    - All LiveSearch-specific settings
  - **LowerPrice Settings** (Collapsible dropdown)
    - Enable LowerPrice checkbox
    - All LowerPrice-specific settings

## Adding New Sub-Plugins
The architecture is designed to be tileable. To add a new sub-plugin:

1. **Create Settings Class** in `TradeUtilsSettings.cs`:
   ```csharp
   [Submenu(CollapsedByDefault = false)]
   public class YourNewSubSettings
   {
       [Menu("Enable YourPlugin", "Enable or disable the plugin")]
       public ToggleNode Enable { get; set; } = new ToggleNode(true);
       
       // Add your settings here
   }
   ```

2. **Add to Main Settings**:
   ```csharp
   [Submenu(CollapsedByDefault = true)]
   [Menu("YourPlugin Settings")]
   public YourNewSubSettings YourPlugin { get; set; }
   ```

3. **Create Partial Class** (`TradeUtils.YourPlugin.cs`):
   ```csharp
   public partial class TradeUtils
   {
       partial void InitializeYourPlugin()
       {
           // Initialize your plugin
       }
       
       partial void RenderYourPlugin()
       {
           // Render your plugin UI
       }
       
       // ... other methods
   }
   ```

4. **Update Main Plugin** (`TradeUtils.cs`):
   Add calls in Initialise(), Render(), etc.

## Files Structure
```
TradeUtils/
├── TradeUtils.cs                    # Main plugin class
├── TradeUtilsSettings.cs            # Settings with sub-plugin dropdowns
├── TradeUtils.LiveSearch.cs         # LiveSearch partial implementation
├── TradeUtils.LowerPrice.cs         # LowerPrice partial implementation  
├── RecentItem.cs                    # Shared models
├── RateLimiter.cs                   # Utility classes
├── Models/                          # Data models
├── Utils/                           # Utility classes
├── sound/                           # LiveSearch sounds
├── sounds/                          # LowerPrice sounds
└── images/                          # UI images
```

## Development Status
- ✅ Settings structure with tileable dropdowns
- ✅ Independent enable/disable for each sub-plugin
- ⏳ LiveSearch integration (in progress)
- ⏳ LowerPrice integration (in progress)

## Dependencies
- ExileCore2
- GameOffsets2
- ItemFilterLibrary
- ImGui.NET
- Newtonsoft.Json
- NAudio

## Notes
- Each sub-plugin can be enabled/disabled independently
- The architecture supports easy addition of new sub-plugins
- All original functionality from both plugins is preserved

