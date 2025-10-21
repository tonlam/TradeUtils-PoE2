using System;
using ExileCore2;
using ExileCore2.PoEMemory.MemoryObjects;

namespace TradeUtils;

public partial class TradeUtils : BaseSettingsPlugin<TradeUtilsSettings>
{
    // Wrapper properties to allow LiveSearch/LowerPrice code to access Settings directly
    // This avoids having to change thousands of Settings.X references to Settings.LiveSearch.X
    private LiveSearchSubSettings LiveSearchSettings => Settings.LiveSearch;
    private LowerPriceSubSettings LowerPriceSettings => Settings.LowerPrice;
    
    public override bool Initialise()
    {
        // Set plugin instance reference in settings for GUI access
        Settings.LiveSearch.GroupsConfig.PluginInstance = this;
        
        // Initialize LiveSearch sub-plugin if enabled
        if (Settings.LiveSearch.Enable.Value)
        {
            InitializeLiveSearch();
        }
        
        // Initialize LowerPrice sub-plugin if enabled
        if (Settings.LowerPrice.Enable.Value)
        {
            InitializeLowerPrice();
        }
        
        LogMessage("TradeUtils initialized successfully");
        LogMessage($"LiveSearch: {(Settings.LiveSearch.Enable.Value ? "ENABLED" : "DISABLED")}");
        LogMessage($"LowerPrice: {(Settings.LowerPrice.Enable.Value ? "ENABLED" : "DISABLED")}");
        
        return true;
    }

    public override void Render()
    {
        if (!Settings.Enable) return;

        // Render LiveSearch if enabled
        if (Settings.LiveSearch.Enable.Value)
        {
            RenderLiveSearch();
        }

        // Render LowerPrice if enabled
        if (Settings.LowerPrice.Enable.Value)
        {
            RenderLowerPrice();
        }
    }

    public override void AreaChange(AreaInstance area)
    {
        // Propagate area change to LiveSearch if enabled
        if (Settings.LiveSearch.Enable.Value)
        {
            AreaChangeLiveSearch(area);
        }
        
        // Propagate area change to LowerPrice if needed
        if (Settings.LowerPrice.Enable.Value)
        {
            AreaChangeLowerPrice(area);
        }
    }

    public override void Dispose()
    {
        DisposeLiveSearch();
        DisposeLowerPrice();
        base.Dispose();
    }

    public override void Tick()
    {
        if (!Settings.Enable) return;

        // Tick LiveSearch if enabled
        if (Settings.LiveSearch.Enable.Value)
        {
            TickLiveSearch();
        }

        // Tick LowerPrice if enabled (though it might not need ticking)
        if (Settings.LowerPrice.Enable.Value)
        {
            TickLowerPrice();
        }
    }
    
    // Placeholder methods - will be implemented in partial classes
    partial void InitializeLiveSearch();
    partial void InitializeLowerPrice();
    partial void RenderLiveSearch();
    partial void RenderLowerPrice();
    partial void AreaChangeLiveSearch(AreaInstance area);
    partial void AreaChangeLowerPrice(AreaInstance area);
    partial void DisposeLiveSearch();
    partial void DisposeLowerPrice();
    partial void TickLiveSearch();
    partial void TickLowerPrice();
    
    // Public method for opening all enabled searches in browser (called from settings UI)
    public void OpenAllEnabledSearchesInBrowser()
    {
        if (Settings.LiveSearch.Enable.Value)
        {
            OpenAllEnabledSearchesInBrowserInternal();
        }
        else
        {
            LogMessage("LiveSearch is disabled - enable it first to open searches in browser");
        }
    }
    
    partial void OpenAllEnabledSearchesInBrowserInternal();
}

