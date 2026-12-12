using MediaBrowser.Model.Plugins;

namespace ConsistentTVSeasonImages.Configuration
{
    public class PluginConfiguration : BasePluginConfiguration
    {
        public string TmdbApiKey { get; set; } = string.Empty;
        public string TvdbApiKey { get; set; } = string.Empty;
        public string TvdbPin { get; set; } = string.Empty;
        public string[] IgnoredSeriesIds { get; set; } = new string[0];
        public string NotifyWhenAvailable { get; set; } = string.Empty;
        public string NotifySeriesWhenAvailable { get; set; } = string.Empty;
        public bool SettingsInitialized { get; set; }
        public string ArtworkLayoutSeason { get; set; } = "poster,banner";
        public string ArtworkLayoutSeries { get; set; } = "poster,thumb,banner,backdrop";
    }
}
