using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Notifications;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Activity;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Providers;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Services;
using MediaBrowser.Model.Serialization;

namespace ConsistentTVSeasonImages.Services
{
    [Route("/ProviderImageHelper/Discover", "GET")]
    [Authenticated(Roles = "admin")]
    public sealed class DiscoverRequest : IReturn<DiscoverResult> { public string Filter { get; set; } public string Search { get; set; } public string AvailableType { get; set; } public string Level { get; set; } public bool IncludeAllLanguages { get; set; } public int? StartIndex { get; set; } public int? Limit { get; set; } }
    [Route("/ProviderImageHelper/Show", "GET")]
    [Authenticated(Roles = "admin")]
    public sealed class ShowRequest : IReturn<ShowResult> { public string SeriesId { get; set; } }
    [Route("/ProviderImageHelper/Fetch", "GET")]
    [Authenticated(Roles = "admin")]
    public sealed class FetchRequest : IReturn<FetchResult> { public string SeriesId { get; set; } public string SeasonId { get; set; } public bool SeriesOnly { get; set; } public bool IncludeAllLanguages { get; set; } public bool RefreshProviders { get; set; } }
    [Route("/ProviderImageHelper/Apply", "POST")]
    [Authenticated(Roles = "admin")]
    public sealed class ApplyRequest : IReturn<ApplyResult> { public string SeasonId { get; set; } public string SeriesId { get; set; } public int? ImageIndex { get; set; } public int? SourceImageIndex { get; set; } public string SourceImageType { get; set; } public string SourceImageTag { get; set; } public string ImageType { get; set; } public string ImageUrl { get; set; } public string SourceItemId { get; set; } }
    [Route("/ProviderImageHelper/Image", "DELETE")]
    [Authenticated(Roles = "admin")]
    public sealed class RemoveImageRequest : IReturn<ApplyResult> { public string SeasonId { get; set; } public string SeriesId { get; set; } public int? ImageIndex { get; set; } public string ImageType { get; set; } }
    [Route("/ProviderImageHelper/Cache", "DELETE")]
    [Authenticated(Roles = "admin")]
    public sealed class ClearCacheRequest : IReturn<ClearCacheResult> { }
    [Route("/ProviderImageHelper/Ignore", "POST")]
    [Authenticated(Roles = "admin")]
    public sealed class IgnoreRequest : IReturn<IgnoreResult> { public string SeriesId { get; set; } public bool Ignored { get; set; } }
    [Route("/ProviderImageHelper/Availability", "GET")]
    [Authenticated(Roles = "admin")]
    public sealed class AvailabilityRequest : IReturn<AvailabilityStatus> { public bool RefreshLiveState { get; set; } public bool IncludeAllLanguages { get; set; } }
    [Route("/ProviderImageHelper/Settings", "GET")]
    [Route("/ProviderImageHelper/Settings", "POST")]
    [Authenticated(Roles = "admin")]
    public sealed class SettingsRequest : IReturn<SettingsResult> { public string NotifyWhenAvailable { get; set; } public string NotifySeriesWhenAvailable { get; set; } public string ArtworkLayoutSeason { get; set; } public string ArtworkLayoutSeries { get; set; } }

    public sealed class ShowResult { public string Id { get; set; } public string Name { get; set; } public bool Ignored { get; set; } public bool Available { get; set; } public bool AvailablePoster { get; set; } public bool AvailablePosterIncludingSpecials { get; set; } public bool AvailableBanner { get; set; } public bool AvailableBannerIncludingSpecials { get; set; } public bool AvailableThumb { get; set; } public bool AvailableBackdrop { get; set; } public bool MissingPoster { get; set; } public bool MissingPosterIncludingSpecials { get; set; } public bool MissingBanner { get; set; } public bool MissingBannerIncludingSpecials { get; set; } public bool HasSeriesPoster { get; set; } public bool HasSeriesThumb { get; set; } public bool HasSeriesBanner { get; set; } public bool HasSeriesBackdrop { get; set; } public List<SeasonSummary> Seasons { get; set; } }
    public sealed class DiscoverResult { public List<ShowResult> Items { get; set; } public int TotalRecordCount { get; set; } public int StartIndex { get; set; } public int Limit { get; set; } }
    public sealed class SeasonSummary { public string Id { get; set; } public string Name { get; set; } public int? Number { get; set; } public bool CurrentPoster { get; set; } public bool CurrentBanner { get; set; } public string CurrentPosterTag { get; set; } public string CurrentBannerTag { get; set; } }
    public sealed class ImageResult { public string Url { get; set; } public string ThumbnailUrl { get; set; } public string Type { get; set; } public string Provider { get; set; } public int? Width { get; set; } public int? Height { get; set; } public bool Current { get; set; } public string ImageItemId { get; set; } public int? Index { get; set; } public string ImageTag { get; set; } }
    public sealed class ProviderDiagnostic { public string Provider { get; set; } public string Status { get; set; } public string Message { get; set; } public bool SupportsPosters { get; set; } public bool SupportsBanners { get; set; } public int PosterCount { get; set; } public int BannerCount { get; set; } public int Attempts { get; set; } public bool UsedStaleCache { get; set; } public double? StaleCacheAgeHours { get; set; } public int? RetryAfterSeconds { get; set; } }
    public sealed class SeasonResult { public string Id { get; set; } public string Name { get; set; } public int? Number { get; set; } public string CurrentPoster { get; set; } public string CurrentBanner { get; set; } public string CurrentPosterItemId { get; set; } public string CurrentBannerItemId { get; set; } public string CurrentPosterTag { get; set; } public string CurrentBannerTag { get; set; } public int? CurrentPosterWidth { get; set; } public int? CurrentPosterHeight { get; set; } public int? CurrentBannerWidth { get; set; } public int? CurrentBannerHeight { get; set; } public List<ImageResult> Posters { get; set; } public List<ImageResult> Banners { get; set; } public List<ProviderDiagnostic> ProviderDiagnostics { get; set; } }
    public sealed class SeriesArtworkResult { public string Id { get; set; } public string Name { get; set; } public List<ImageResult> Posters { get; set; } public List<ImageResult> Thumbs { get; set; } public List<ImageResult> Banners { get; set; } public List<ImageResult> Backdrops { get; set; } }
    public sealed class FetchResult { public string SeriesId { get; set; } public string Name { get; set; } public string CorrelationId { get; set; } public List<SeasonResult> Seasons { get; set; } public SeriesArtworkResult SeriesArtwork { get; set; } }
    public sealed class ApplyResult { public bool Success { get; set; } public string SeasonId { get; set; } public string ImageType { get; set; } }
    public sealed class ClearCacheResult { public bool Success { get; set; } public int FilesRemoved { get; set; } }
    public sealed class IgnoreResult { public bool Success { get; set; } public bool Ignored { get; set; } }
    public sealed class AvailabilityStatus { public double LiveStateElapsedMs { get; set; } public DateTime? LiveStateCapturedUtc { get; set; } public bool Ready { get; set; } public bool Building { get; set; } public double Progress { get; set; } public int AvailableShows { get; set; } public int AvailablePosterShows { get; set; } public int AvailablePosterShowsIncludingSpecials { get; set; } public int AvailableBannerShows { get; set; } public int AvailableBannerShowsIncludingSpecials { get; set; } public int AvailableSeriesPosterShows { get; set; } public int AvailableSeriesThumbShows { get; set; } public int AvailableSeriesBannerShows { get; set; } public int AvailableSeriesBackdropShows { get; set; } public DateTime? CreatedUtc { get; set; } }
    public sealed class SettingsResult { public string NotifyWhenAvailable { get; set; } public string NotifySeriesWhenAvailable { get; set; } public string ArtworkLayoutSeason { get; set; } public string ArtworkLayoutSeries { get; set; } public int AvailabilityCacheDays { get; set; } }
    public sealed class AvailabilityCache { public int Version { get; set; } public DateTime CreatedUtc { get; set; } public List<string> SeriesIds { get; set; } = new List<string>(); public List<AvailabilityOpportunity> Entries { get; set; } = new List<AvailabilityOpportunity>(); }
    public sealed class AvailabilitySeason { public string SeasonId { get; set; } public bool Poster { get; set; } public bool Banner { get; set; } public bool PosterAllLanguages { get; set; } public bool BannerAllLanguages { get; set; } public bool MissingPoster { get; set; } public bool MissingBanner { get; set; } }
    public sealed class AvailabilityOpportunity { public string SeriesId { get; set; } public string SeriesName { get; set; } public bool Poster { get; set; } public bool Banner { get; set; } public bool SeriesPoster { get; set; } public bool SeriesThumb { get; set; } public bool SeriesBanner { get; set; } public bool SeriesBackdrop { get; set; } public DateTime NextRefreshUtc { get; set; } public List<AvailabilitySeason> Seasons { get; set; } = new List<AvailabilitySeason>(); }
    public sealed class LiveStateSnapshot { public DateTime CapturedUtc { get; set; } public double ElapsedMs { get; set; } public Dictionary<string, LiveShowState> Shows { get; set; } = new Dictionary<string, LiveShowState>(StringComparer.OrdinalIgnoreCase); }
    public sealed class LiveShowState { public bool Ignored { get; set; } public bool MissingPoster { get; set; } public bool MissingBanner { get; set; } public bool MissingThumb { get; set; } public bool MissingBackdrop { get; set; } public bool MissingSeasonPoster { get; set; } public bool MissingSeasonBanner { get; set; } public HashSet<string> MissingSeasonPosterIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public HashSet<string> MissingSeasonBannerIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public HashSet<string> MissingSeasonPosterIncludingSpecialsIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public HashSet<string> MissingSeasonBannerIncludingSpecialsIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    public sealed class AvailabilityWork { public int CacheVersion { get; set; } public DateTime StartedUtc { get; set; } public List<string> CompletedSeriesIds { get; set; } = new List<string>(); public List<AvailabilityOpportunity> Opportunities { get; set; } = new List<AvailabilityOpportunity>(); }
    public sealed class ProviderImageCacheEntry { public DateTime CreatedUtc { get; set; } public List<CachedRemoteImage> Images { get; set; } }
    public sealed class CachedRemoteImage { public string ProviderName { get; set; } public string Url { get; set; } public string ThumbnailUrl { get; set; } public int? Height { get; set; } public int? Width { get; set; } public string Language { get; set; } public string DisplayLanguage { get; set; } public ImageType Type { get; set; } }

    public sealed class ProviderImageHelperService : IService
    {
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1);
        private static readonly TimeSpan SeriesCacheLifetime = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan AvailabilityLifetime = TimeSpan.FromDays(30);
        private static readonly TimeSpan AvailabilityJitterWindow = TimeSpan.FromDays(7);
        private static readonly object AvailabilitySync = new object();
        private static bool availabilityBuilding;
        private static double availabilityProgress;
        private static readonly object LiveStateSync = new object();
        private static readonly TimeSpan LiveStateRefreshInterval = TimeSpan.FromSeconds(15);
        private static LiveStateSnapshot liveStateSnapshot;
        private static readonly SemaphoreSlim CacheLock = new SemaphoreSlim(1, 1);
        private static readonly ConcurrentDictionary<string, ProviderGate> ProviderGates = new ConcurrentDictionary<string, ProviderGate>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ProviderMinimumInterval = TimeSpan.FromMilliseconds(350);
        private const int MaximumProviderAttempts = 3;
        private const int AvailabilityCacheVersion = 7;
        private const int PreviousAvailabilityCacheVersion = 0;
        private readonly ILibraryManager library; private readonly IProviderManager providers; private readonly IFileSystem fileSystem; private readonly IImageProcessor imageProcessor; private readonly IServerConfigurationManager configuration; private readonly IJsonSerializer json; private readonly ILogger logger; private readonly IUserManager users; private readonly ISessionManager sessions; private readonly IActivityManager activities; private readonly string cachePath; private readonly string availabilityPath; private readonly string availabilityWorkPath;
        public ProviderImageHelperService(ILibraryManager library, IProviderManager providers, IFileSystem fileSystem, IImageProcessor imageProcessor, IServerConfigurationManager configuration, IApplicationPaths applicationPaths, IJsonSerializer json, ILogManager logs, IUserManager users, ISessionManager sessions, IActivityManager activities)
        { this.library = library; this.providers = providers; this.fileSystem = fileSystem; this.imageProcessor = imageProcessor; this.configuration = configuration; this.json = json; this.users = users; this.sessions = sessions; this.activities = activities; cachePath = Path.Combine(applicationPaths.CachePath, "consistent-tv-season-images", "provider-images"); availabilityPath = Path.Combine(applicationPaths.CachePath, "consistent-tv-season-images", "availability.json"); availabilityWorkPath = Path.Combine(applicationPaths.CachePath, "consistent-tv-season-images", "availability-work.json"); logger = Plugin.Logger ?? logs.GetLogger("Consistent TV Season Images"); }

        public object Get(DiscoverRequest request)
        {
            var timer = Stopwatch.StartNew(); var filter = (request.Filter ?? "all").ToLowerInvariant(); var search = request.Search ?? string.Empty; var startIndex = Math.Max(0, request.StartIndex ?? 0); var limit = Math.Max(1, Math.Min(100, request.Limit ?? 50)); var level = string.Equals(request.Level, "series", StringComparison.OrdinalIgnoreCase) ? "series" : "season";
            try
            {
                var snapshot = GetLiveStateSnapshot(false); var availability = LoadAvailability(); var availabilityById = availability != null && availability.Version == AvailabilityCacheVersion ? availability.Entries.ToDictionary(x => x.SeriesId, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, AvailabilityOpportunity>(StringComparer.OrdinalIgnoreCase);
                var series = library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Series).Name }, Recursive = true, IsVirtualItem = false, HasPath = true }).OfType<Series>();
                var seasonsBySeries = level == "season" ? library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Season).Name }, Recursive = true }).OfType<Season>().ToLookup(x => x.SeriesId.ToString(CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase) : null;
                var results = series.Where(s => !string.IsNullOrEmpty(s.Path) && string.IsNullOrEmpty(s.ExternalId) && s.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).Select(s =>
                {
                    LiveShowState live; if (!snapshot.Shows.TryGetValue(s.GetClientId(), out live)) live = BuildLiveShowState(s, snapshot.Shows);
                    AvailabilityOpportunity opportunity; availabilityById.TryGetValue(s.GetClientId(), out opportunity); var providers = GetLiveAvailability(opportunity, level == "series" ? null : seasonsBySeries[s.InternalId.ToString(CultureInfo.InvariantCulture)], request.IncludeAllLanguages);
                    var result = CreateShowResult(s, null, false); result.Ignored = live.Ignored; result.MissingPoster = level == "series" ? live.MissingPoster : live.MissingSeasonPoster; result.MissingBanner = level == "series" ? live.MissingBanner : live.MissingSeasonBanner; result.HasSeriesPoster = !live.MissingPoster; result.HasSeriesThumb = !live.MissingThumb; result.HasSeriesBanner = !live.MissingBanner; result.HasSeriesBackdrop = !live.MissingBackdrop;
                    result.MissingPoster = level == "series" ? live.MissingPoster : live.MissingSeasonPoster; result.MissingPosterIncludingSpecials = level != "series" && live.MissingSeasonPosterIncludingSpecialsIds.Count > 0; result.MissingBanner = level == "series" ? live.MissingBanner : live.MissingSeasonBanner; result.MissingBannerIncludingSpecials = level != "series" && live.MissingSeasonBannerIncludingSpecialsIds.Count > 0;
                    var cachedPosterAvailable = opportunity?.Seasons != null && opportunity.Seasons.Any(a => (request.IncludeAllLanguages ? a.PosterAllLanguages : a.Poster) && live.MissingSeasonPosterIds.Contains(a.SeasonId)); var cachedPosterAvailableIncludingSpecials = opportunity?.Seasons != null && opportunity.Seasons.Any(a => (request.IncludeAllLanguages ? a.PosterAllLanguages : a.Poster) && live.MissingSeasonPosterIncludingSpecialsIds.Contains(a.SeasonId)); var cachedBannerAvailable = opportunity?.Seasons != null && opportunity.Seasons.Any(a => (request.IncludeAllLanguages ? a.BannerAllLanguages : a.Banner) && live.MissingSeasonBannerIds.Contains(a.SeasonId)); var cachedBannerAvailableIncludingSpecials = opportunity?.Seasons != null && opportunity.Seasons.Any(a => (request.IncludeAllLanguages ? a.BannerAllLanguages : a.Banner) && live.MissingSeasonBannerIncludingSpecialsIds.Contains(a.SeasonId));
                    result.AvailablePoster = level == "series" ? providers.SeriesPoster && live.MissingPoster : providers.Poster && cachedPosterAvailable; result.AvailablePosterIncludingSpecials = level != "series" && cachedPosterAvailableIncludingSpecials; result.AvailableBanner = level == "series" ? providers.SeriesBanner && live.MissingBanner : providers.Banner && cachedBannerAvailable; result.AvailableBannerIncludingSpecials = level != "series" && cachedBannerAvailableIncludingSpecials; result.AvailableThumb = providers.SeriesThumb && live.MissingThumb; result.AvailableBackdrop = providers.SeriesBackdrop && live.MissingBackdrop;
                    if (filter == "season-availableposter" && level != "series" && result.AvailablePoster)
                    {
                        var reasons = opportunity.Seasons.Where(a => (request.IncludeAllLanguages ? a.PosterAllLanguages : a.Poster) && live.MissingSeasonPosterIds.Contains(a.SeasonId)).Select(a => a.SeasonId).ToArray();
                        logger.Info("Available poster filter match. Show={0}, SeriesId={1}, IncludeAllLanguages={2}, ReasonSeasonIds={3}, ProviderScanCreatedUtc={4:O}, NextRefreshUtc={5:O}, EmbySnapshotUtc={6:O}", s.Name, s.GetClientId(), request.IncludeAllLanguages, string.Join(",", reasons), availability?.CreatedUtc, opportunity.NextRefreshUtc, snapshot.CapturedUtc);
                    }
                    return result;
                }).Where(s => filter == "ignored" ? s.Ignored : !s.Ignored && (filter == "all" || level == "series" && (filter == "show-missingposter" && s.MissingPoster || filter == "show-availableposter" && s.AvailablePoster || filter == "show-missingbanner" && s.MissingBanner || filter == "show-availablebanner" && s.AvailableBanner || filter == "show-missingthumb" && !s.HasSeriesThumb || filter == "show-availablethumb" && s.AvailableThumb || filter == "show-missingbackdrop" && !s.HasSeriesBackdrop || filter == "show-availablebackdrop" && s.AvailableBackdrop) || level == "season" && (filter == "season-missingposter" && s.MissingPoster || filter == "season-missingposterspecial" && s.MissingPosterIncludingSpecials || filter == "season-availableposter" && s.AvailablePoster || filter == "season-availableposterspecial" && s.AvailablePosterIncludingSpecials || filter == "season-missingbanner" && s.MissingBanner || filter == "season-missingbannerspecial" && s.MissingBannerIncludingSpecials || filter == "season-availablebanner" && s.AvailableBanner || filter == "season-availablebannerspecial" && s.AvailableBannerIncludingSpecials))).OrderBy(s => s.Name).ToList();
                var items = results.Skip(startIndex).Take(limit).ToList(); logger.Info("Discover filter members. Level={0}, Filter={1}, Total={2}, StartIndex={3}, Returned={4}, First10={5}, ElapsedMs={6}", level, filter, results.Count, startIndex, items.Count, string.Join(" | ", items.Take(10).Select(x => x.Name)), timer.ElapsedMilliseconds); return new DiscoverResult { Items = items, TotalRecordCount = results.Count, StartIndex = startIndex, Limit = limit };
            }
            catch (Exception ex) { logger.ErrorException("Discover failed. Filter={0}, Search={1}", ex, filter, search); throw; }
        }
        private LiveShowState BuildLiveShowState(Series series, Dictionary<string, LiveShowState> all)
        {
            var seasons = GetSeasons(series);
            var ignored = new HashSet<string>(Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
            var regular = seasons.Where(s => s.IndexNumber.HasValue && s.IndexNumber.Value >= 1).ToArray();
            return new LiveShowState { Ignored = ignored.Contains(series.GetClientId()), MissingPoster = !series.HasImage(ImageType.Primary, 0), MissingThumb = !series.HasImage(ImageType.Thumb, 0), MissingBanner = !series.HasImage(ImageType.Banner, 0), MissingBackdrop = !Enumerable.Range(0, 20).Any(i => series.HasImage(ImageType.Backdrop, i)), MissingSeasonPoster = regular.Any(s => !s.HasImage(ImageType.Primary, 0)), MissingSeasonBanner = regular.Any(s => !s.HasImage(ImageType.Banner, 0)) };
        }

        private LiveStateSnapshot GetLiveStateSnapshot(bool forceRefresh)
        {
            lock (LiveStateSync)
            {
                if (!forceRefresh && liveStateSnapshot != null && DateTime.UtcNow - liveStateSnapshot.CapturedUtc < LiveStateRefreshInterval) return liveStateSnapshot;
                var timer = Stopwatch.StartNew(); var snapshot = new LiveStateSnapshot();
                var series = library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Series).Name }, Recursive = true, IsVirtualItem = false, HasPath = true }).OfType<Series>().Where(s => !string.IsNullOrEmpty(s.Path) && string.IsNullOrEmpty(s.ExternalId)).ToArray();
                var seasons = library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Season).Name }, Recursive = true }).OfType<Season>().ToLookup(s => s.SeriesId.ToString(CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
                var ignored = new HashSet<string>(Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
                foreach (var show in series)
                {
                    var showSeasons = seasons[show.InternalId.ToString(CultureInfo.InvariantCulture)]; var regular = showSeasons.Where(s => s.IndexNumber.HasValue && s.IndexNumber.Value >= 1).ToArray();
                    var state = new LiveShowState { Ignored = ignored.Contains(show.GetClientId()), MissingPoster = !show.HasImage(ImageType.Primary, 0), MissingThumb = !show.HasImage(ImageType.Thumb, 0), MissingBanner = !show.HasImage(ImageType.Banner, 0), MissingBackdrop = !Enumerable.Range(0, 20).Any(i => show.HasImage(ImageType.Backdrop, i)) }; foreach (var season in showSeasons) { var missingPoster = !season.HasImage(ImageType.Primary, 0); var missingBanner = !season.HasImage(ImageType.Banner, 0); if (missingPoster) state.MissingSeasonPosterIncludingSpecialsIds.Add(season.GetClientId()); if (missingBanner) state.MissingSeasonBannerIncludingSpecialsIds.Add(season.GetClientId()); if (season.IndexNumber.HasValue && season.IndexNumber.Value >= 1) { if (missingPoster) state.MissingSeasonPosterIds.Add(season.GetClientId()); if (missingBanner) state.MissingSeasonBannerIds.Add(season.GetClientId()); } } state.MissingSeasonPoster = state.MissingSeasonPosterIds.Count > 0; state.MissingSeasonBanner = state.MissingSeasonBannerIds.Count > 0; snapshot.Shows[show.GetClientId()] = state;
                }
                timer.Stop(); snapshot.ElapsedMs = timer.Elapsed.TotalMilliseconds; snapshot.CapturedUtc = DateTime.UtcNow; liveStateSnapshot = snapshot;
                logger.Info("Live Emby state snapshot refreshed. Shows={0}, Seasons={1}, ElapsedMs={2:0.0}, CapturedUtc={3:O}", snapshot.Shows.Count, seasons.Sum(g => g.Count()), snapshot.ElapsedMs, snapshot.CapturedUtc);
                return snapshot;
            }
        }
        public object Get(AvailabilityRequest request)
        {
            var snapshot = GetLiveStateSnapshot(request.RefreshLiveState); var timer = Stopwatch.StartNew(); var cache = LoadAvailability(); var entries = cache?.Entries ?? new List<AvailabilityOpportunity>();
            IEnumerable<AvailabilityOpportunity> liveEntries = cache != null && cache.Version == AvailabilityCacheVersion ? entries : Enumerable.Empty<AvailabilityOpportunity>(); var seasonPosterCount = 0; var seasonPosterCountIncludingSpecials = 0; var seasonPosterCountAllLanguages = 0; var seasonPosterCountIncludingSpecialsAllLanguages = 0; var seasonBannerCount = 0; var seasonBannerCountIncludingSpecials = 0; var seasonBannerCountAllLanguages = 0; var seasonBannerCountIncludingSpecialsAllLanguages = 0; var showPoster = 0; var showThumb = 0; var showBanner = 0; var showBackdrop = 0;
            foreach (var entry in liveEntries) { LiveShowState live; if (!snapshot.Shows.TryGetValue(entry.SeriesId, out live) || live.Ignored) continue; if (entry.Seasons != null) { if (entry.Seasons.Any(a => a.Poster && live.MissingSeasonPosterIds.Contains(a.SeasonId))) seasonPosterCount++; if (entry.Seasons.Any(a => a.Poster && live.MissingSeasonPosterIncludingSpecialsIds.Contains(a.SeasonId))) seasonPosterCountIncludingSpecials++; if (entry.Seasons.Any(a => a.PosterAllLanguages && live.MissingSeasonPosterIds.Contains(a.SeasonId))) seasonPosterCountAllLanguages++; if (entry.Seasons.Any(a => a.PosterAllLanguages && live.MissingSeasonPosterIncludingSpecialsIds.Contains(a.SeasonId))) seasonPosterCountIncludingSpecialsAllLanguages++; if (entry.Seasons.Any(a => a.Banner && live.MissingSeasonBannerIds.Contains(a.SeasonId))) seasonBannerCount++; if (entry.Seasons.Any(a => a.Banner && live.MissingSeasonBannerIncludingSpecialsIds.Contains(a.SeasonId))) seasonBannerCountIncludingSpecials++; if (entry.Seasons.Any(a => a.BannerAllLanguages && live.MissingSeasonBannerIds.Contains(a.SeasonId))) seasonBannerCountAllLanguages++; if (entry.Seasons.Any(a => a.BannerAllLanguages && live.MissingSeasonBannerIncludingSpecialsIds.Contains(a.SeasonId))) seasonBannerCountIncludingSpecialsAllLanguages++; } if (entry.SeriesPoster && live.MissingPoster) showPoster++; if (entry.SeriesThumb && live.MissingThumb) showThumb++; if (entry.SeriesBanner && live.MissingBanner) showBanner++; if (entry.SeriesBackdrop && live.MissingBackdrop) showBackdrop++; }
            timer.Stop(); var status = new AvailabilityStatus { LiveStateElapsedMs = snapshot.ElapsedMs, LiveStateCapturedUtc = snapshot.CapturedUtc, Ready = cache != null && cache.Version == AvailabilityCacheVersion, Building = availabilityBuilding, Progress = availabilityProgress, AvailableShows = request.IncludeAllLanguages ? seasonPosterCountAllLanguages + seasonBannerCountAllLanguages : seasonPosterCount + seasonBannerCount, AvailablePosterShows = request.IncludeAllLanguages ? seasonPosterCountAllLanguages : seasonPosterCount, AvailablePosterShowsIncludingSpecials = request.IncludeAllLanguages ? seasonPosterCountIncludingSpecialsAllLanguages : seasonPosterCountIncludingSpecials, AvailableBannerShows = request.IncludeAllLanguages ? seasonBannerCountAllLanguages : seasonBannerCount, AvailableBannerShowsIncludingSpecials = request.IncludeAllLanguages ? seasonBannerCountIncludingSpecialsAllLanguages : seasonBannerCountIncludingSpecials, AvailableSeriesPosterShows = showPoster, AvailableSeriesThumbShows = showThumb, AvailableSeriesBannerShows = showBanner, AvailableSeriesBackdropShows = showBackdrop, CreatedUtc = cache?.CreatedUtc };
            logger.Info("Filter counts recalculated from shared live snapshot. ElapsedMs={0:0.0}, LiveSnapshotElapsedMs={1:0.0}, SnapshotUtc={2:O}, ProviderCacheReady={3}", timer.Elapsed.TotalMilliseconds, snapshot.ElapsedMs, snapshot.CapturedUtc, status.Ready); return status;
        }
        public object Get(SettingsRequest request) { if (!Plugin.Instance.Configuration.SettingsInitialized) { Plugin.Instance.Configuration.NotifyWhenAvailable = Plugin.Instance.Configuration.NotifyWhenAvailable ?? string.Empty; Plugin.Instance.Configuration.NotifySeriesWhenAvailable = Plugin.Instance.Configuration.NotifySeriesWhenAvailable ?? string.Empty; Plugin.Instance.Configuration.SettingsInitialized = true; Plugin.Instance.SaveConfiguration(); } return new SettingsResult { NotifyWhenAvailable = NormalizeNotificationPreference(Plugin.Instance.Configuration.NotifyWhenAvailable), NotifySeriesWhenAvailable = NormalizeSeriesNotificationPreference(Plugin.Instance.Configuration.NotifySeriesWhenAvailable), ArtworkLayoutSeason = NormalizeLayout(Plugin.Instance.Configuration.ArtworkLayoutSeason, new[] { "poster", "banner" }, "poster,banner"), ArtworkLayoutSeries = NormalizeLayout(Plugin.Instance.Configuration.ArtworkLayoutSeries, new[] { "poster", "thumb", "banner", "backdrop" }, "poster,thumb,banner,backdrop"), AvailabilityCacheDays = (int)AvailabilityLifetime.TotalDays }; }

        public object Post(SettingsRequest request)
        {
            if (request.NotifyWhenAvailable != null) Plugin.Instance.Configuration.NotifyWhenAvailable = NormalizeNotificationPreference(request.NotifyWhenAvailable);
            if (request.NotifySeriesWhenAvailable != null) Plugin.Instance.Configuration.NotifySeriesWhenAvailable = NormalizeSeriesNotificationPreference(request.NotifySeriesWhenAvailable);
            if (request.ArtworkLayoutSeason != null) Plugin.Instance.Configuration.ArtworkLayoutSeason = NormalizeLayout(request.ArtworkLayoutSeason, new[] { "poster", "banner" }, "poster,banner");
            if (request.ArtworkLayoutSeries != null) Plugin.Instance.Configuration.ArtworkLayoutSeries = NormalizeLayout(request.ArtworkLayoutSeries, new[] { "poster", "thumb", "banner", "backdrop" }, "poster,thumb,banner,backdrop");
            Plugin.Instance.SaveConfiguration(); logger.Info("Availability notification preference changed. Value={0}", Plugin.Instance.Configuration.NotifyWhenAvailable);
            return new SettingsResult { NotifyWhenAvailable = Plugin.Instance.Configuration.NotifyWhenAvailable, NotifySeriesWhenAvailable = Plugin.Instance.Configuration.NotifySeriesWhenAvailable, ArtworkLayoutSeason = Plugin.Instance.Configuration.ArtworkLayoutSeason, ArtworkLayoutSeries = Plugin.Instance.Configuration.ArtworkLayoutSeries, AvailabilityCacheDays = (int)AvailabilityLifetime.TotalDays };
        }

        public object Post(IgnoreRequest request)
        {
            if (library.GetItemById(request.SeriesId) as Series == null) throw new ArgumentException("Series not found.");
            var ids = new HashSet<string>(Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
            if (request.Ignored) ids.Add(request.SeriesId); else ids.Remove(request.SeriesId);
            Plugin.Instance.Configuration.IgnoredSeriesIds = ids.OrderBy(x => x).ToArray();
            Plugin.Instance.SaveConfiguration();
            logger.Info("Series ignored state changed. SeriesId={0}, Ignored={1}", request.SeriesId, request.Ignored);
            return new IgnoreResult { Success = true, Ignored = request.Ignored };
        }

        private AvailabilityCache LoadAvailability()
        {
            try { if (!fileSystem.FileExists(availabilityPath)) return null; using (var stream = fileSystem.OpenRead(availabilityPath)) { var value = json.DeserializeFromStream<AvailabilityCache>(stream); if (value == null) return null; value.SeriesIds = value.SeriesIds ?? new List<string>(); value.Entries = value.Entries ?? new List<AvailabilityOpportunity>(); return value; } }
            catch (Exception ex) { logger.ErrorException("Could not read availability cache.", ex); return null; }
        }

        private T LoadJson<T>(string path) where T : class
        {
            try { if (!fileSystem.FileExists(path)) return null; using (var stream = fileSystem.OpenRead(path)) return json.DeserializeFromStream<T>(stream); }
            catch (Exception ex) { logger.ErrorException("Could not read resumable cache file. Path={0}", ex, path); return null; }
        }

        private void WriteJsonAtomically<T>(string path, T value)
        {
            var temporary = path + ".tmp";
            fileSystem.CreateDirectory(Path.GetDirectoryName(path));
            using (var stream = fileSystem.GetFileStream(temporary, FileOpenMode.Create, FileAccessMode.Write, FileShareMode.None)) json.SerializeToStream(value, stream);
            fileSystem.MoveFile(temporary, path, true);
        }

        private async Task ReconcileAvailabilitySeason(Series series, Season season, bool posterAvailable, bool bannerAvailable, bool includeAllLanguages)
        {
            lock (AvailabilitySync) if (availabilityBuilding) return;
            await CacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var cache = LoadAvailability();
                if (cache == null || cache.Version != AvailabilityCacheVersion) return;
                var opportunity = cache.Entries.FirstOrDefault(x => string.Equals(x.SeriesId, series.GetClientId(), StringComparison.OrdinalIgnoreCase));
                var inventory = opportunity?.Seasons?.FirstOrDefault(x => string.Equals(x.SeasonId, season.GetClientId(), StringComparison.OrdinalIgnoreCase));
                if (inventory == null) return;
                var missingPoster = !season.HasImage(ImageType.Primary, 0); var missingBanner = !season.HasImage(ImageType.Banner, 0);
                var changed = (includeAllLanguages ? inventory.PosterAllLanguages != posterAvailable || inventory.BannerAllLanguages != bannerAvailable : inventory.Poster != posterAvailable || inventory.Banner != bannerAvailable) || inventory.MissingPoster != missingPoster || inventory.MissingBanner != missingBanner;
                if (includeAllLanguages) { inventory.PosterAllLanguages = posterAvailable; inventory.BannerAllLanguages = bannerAvailable; }
                else { inventory.Poster = posterAvailable; inventory.Banner = bannerAvailable; }
                inventory.MissingPoster = missingPoster; inventory.MissingBanner = missingBanner;
                opportunity.Poster = opportunity.Seasons.Any(x => x.Poster); opportunity.Banner = opportunity.Seasons.Any(x => x.Banner);
                if (changed) { WriteJsonAtomically(availabilityPath, cache); logger.Info("Availability season reconciled from selected-show fetch. Show={0}, Season={1}, SeasonId={2}, IncludeAllLanguages={3}, ProviderPosterAvailable={4}, ProviderBannerAvailable={5}, EmbyPosterMissing={6}, EmbyBannerMissing={7}", series.Name, season.Name, season.GetClientId(), includeAllLanguages, posterAvailable, bannerAvailable, missingPoster, missingBanner); }
            }
            finally { CacheLock.Release(); }
        }

    private sealed class AvailabilityFlags { public bool Poster { get; set; } public bool Banner { get; set; } public bool SeriesPoster { get; set; } public bool SeriesThumb { get; set; } public bool SeriesBanner { get; set; } public bool SeriesBackdrop { get; set; } }
        private static AvailabilityFlags GetLiveAvailability(AvailabilityOpportunity entry, IEnumerable<Season> seasons, bool includeAllLanguages = false)
        {
            var result = new AvailabilityFlags(); if (entry == null) return result;
            if (seasons == null) { result.SeriesPoster = entry.SeriesPoster; result.SeriesThumb = entry.SeriesThumb; result.SeriesBanner = entry.SeriesBanner; result.SeriesBackdrop = entry.SeriesBackdrop; return result; }
            if (entry.Seasons == null) return result;
            var cached = entry.Seasons.ToDictionary(x => x.SeasonId, StringComparer.OrdinalIgnoreCase);
            foreach (var season in seasons)
            {
                AvailabilitySeason inventory; if (!cached.TryGetValue(season.GetClientId(), out inventory)) continue;
                result.Poster |= (includeAllLanguages ? inventory.PosterAllLanguages : inventory.Poster) && (inventory.MissingPoster || !season.HasImage(ImageType.Primary, 0));
                result.Banner |= (includeAllLanguages ? inventory.BannerAllLanguages : inventory.Banner) && (inventory.MissingBanner || !season.HasImage(ImageType.Banner, 0));
            }
            return result;
        }

        public async Task BuildAvailabilityCache(CancellationToken cancellationToken, IProgress<double> progress)
        {
            lock (AvailabilitySync) { if (availabilityBuilding) return; availabilityBuilding = true; availabilityProgress = 0; }
            try
            {
                var priorCache = LoadAvailability();
                var series = library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Series).Name }, Recursive = true, IsVirtualItem = false, HasPath = true }).OfType<Series>().Where(x => string.IsNullOrEmpty(x.ExternalId)).ToArray();
                var work = LoadJson<AvailabilityWork>(availabilityWorkPath);
                if (work != null && work.CacheVersion != AvailabilityCacheVersion) work = null;
                if (work == null)
                {
                    var hasCurrentCache = priorCache != null && priorCache.Version == AvailabilityCacheVersion;
                    var canMigrateCache = priorCache != null && priorCache.Version == PreviousAvailabilityCacheVersion;
                    work = new AvailabilityWork { CacheVersion = AvailabilityCacheVersion, StartedUtc = DateTime.UtcNow };
                    if (hasCurrentCache || canMigrateCache)
                    {
                        foreach (var entry in priorCache.Entries.Where(x => canMigrateCache || x.NextRefreshUtc > DateTime.UtcNow))
                        {
                            if (canMigrateCache) entry.NextRefreshUtc = RandomizedRefreshUtc(entry.SeriesId, priorCache.CreatedUtc);
                            work.CompletedSeriesIds.Add(entry.SeriesId); work.Opportunities.Add(entry);
                        }
                    }
                }
                work.CompletedSeriesIds = work.CompletedSeriesIds ?? new List<string>(); work.Opportunities = work.Opportunities ?? new List<AvailabilityOpportunity>();
                var currentIds = new HashSet<string>(series.Select(x => x.GetClientId()), StringComparer.OrdinalIgnoreCase);
                work.CompletedSeriesIds = work.CompletedSeriesIds.Where(currentIds.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                work.Opportunities = work.Opportunities.Where(x => currentIds.Contains(x.SeriesId)).GroupBy(x => x.SeriesId, StringComparer.OrdinalIgnoreCase).Select(x => x.Last()).ToList();
                var representedIds = new HashSet<string>(work.Opportunities.Select(x => x.SeriesId), StringComparer.OrdinalIgnoreCase);
                work.CompletedSeriesIds = work.CompletedSeriesIds.Where(representedIds.Contains).ToList();
                var completed = new HashSet<string>(work.CompletedSeriesIds, StringComparer.OrdinalIgnoreCase); var failures = new List<string>();
                logger.Info("Availability cache build started or resumed. Shows={0}, AlreadyCompleted={1}", series.Length, completed.Count);
                for (var i = 0; i < series.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested(); var id = series[i].GetClientId();
                    if (completed.Contains(id)) { var resumedPct = series.Length == 0 ? 100 : completed.Count * 100d / series.Length; lock (AvailabilitySync) availabilityProgress = resumedPct; progress.Report(resumedPct); continue; }
                    try
                    {
                        var posterAvailable = false; var bannerAvailable = false; var seasonInventory = new List<AvailabilitySeason>();
                        var seriesImages = await GetRemoteImages((BaseItem)series[i], false, "availability", cancellationToken).ConfigureAwait(false);
                        if (seriesImages.Diagnostics.Any(x => !x.UsedStaleCache && (x.Status == "Paused" || x.Status == "RateLimited" || x.Status == "TimedOut" || x.Status == "Unavailable" || x.Status == "RateLimitSuspected"))) throw new IOException("A provider had a transient series artwork failure; this show will be retried.");
                        var seriesPoster = seriesImages.Images.Any(x => x.Type == ImageType.Primary); var seriesThumb = seriesImages.Images.Any(x => x.Type == ImageType.Thumb); var seriesBanner = seriesImages.Images.Any(x => x.Type == ImageType.Banner); var seriesBackdrop = seriesImages.Images.Any(x => x.Type == ImageType.Backdrop);
                        foreach (var season in GetSeasons(series[i]))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        var remote = await GetRemoteImages(season, false, "availability", cancellationToken).ConfigureAwait(false);
                            if (remote.Diagnostics.Any(x => !x.UsedStaleCache && (x.Status == "Paused" || x.Status == "RateLimited" || x.Status == "TimedOut" || x.Status == "Unavailable" || x.Status == "RateLimitSuspected"))) throw new IOException("A provider had a transient failure; this show will be retried.");
                            var allLanguages = await GetRemoteImages(season, true, "availability", cancellationToken).ConfigureAwait(false);
                            if (allLanguages.Diagnostics.Any(x => !x.UsedStaleCache && (x.Status == "Paused" || x.Status == "RateLimited" || x.Status == "TimedOut" || x.Status == "Unavailable" || x.Status == "RateLimitSuspected"))) throw new IOException("A provider had a transient failure; this show will be retried.");
                            var seasonPoster = remote.Images.Any(x => x.Type == ImageType.Primary); var seasonBanner = remote.Images.Any(x => x.Type == ImageType.Banner); var seasonPosterAllLanguages = allLanguages.Images.Any(x => x.Type == ImageType.Primary); var seasonBannerAllLanguages = allLanguages.Images.Any(x => x.Type == ImageType.Banner); var missingPoster = !season.HasImage(ImageType.Primary, 0); var missingBanner = !season.HasImage(ImageType.Banner, 0);
                            posterAvailable |= seasonPoster; bannerAvailable |= seasonBanner;
                            seasonInventory.Add(new AvailabilitySeason { SeasonId = season.GetClientId(), Poster = seasonPoster, Banner = seasonBanner, PosterAllLanguages = seasonPosterAllLanguages, BannerAllLanguages = seasonBannerAllLanguages, MissingPoster = missingPoster, MissingBanner = missingBanner });
                        }
                        work.Opportunities.RemoveAll(x => string.Equals(x.SeriesId, id, StringComparison.OrdinalIgnoreCase));
                        var nextRefresh = RandomizedRefreshUtc(id, DateTime.UtcNow);
                        work.Opportunities.Add(new AvailabilityOpportunity { SeriesId = id, SeriesName = series[i].Name, Poster = posterAvailable, Banner = bannerAvailable, SeriesPoster = seriesPoster, SeriesThumb = seriesThumb, SeriesBanner = seriesBanner, SeriesBackdrop = seriesBackdrop, NextRefreshUtc = nextRefresh, Seasons = seasonInventory });
                        work.CompletedSeriesIds.Add(id); completed.Add(id); WriteJsonAtomically(availabilityWorkPath, work);
                        var pct = series.Length == 0 ? 100 : completed.Count * 100d / series.Length; lock (AvailabilitySync) availabilityProgress = pct; progress.Report(pct);
                        logger.Info("Availability cache show completed. Show={0}, Available={1}, Progress={2:0.0}%", series[i].Name, posterAvailable || bannerAvailable, pct);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch (Exception ex) { failures.Add(id); logger.ErrorException("Availability cache show failed and will be retried. Show={0}, Id={1}", ex, series[i].Name, id); }
                }
                if (failures.Count > 0) throw new IOException("Availability scan retained its checkpoint but could not complete " + failures.Count + " show(s). They will be retried on the next run.");
                var rawPreference = Plugin.Instance.Configuration.NotifyWhenAvailable; var rawSeriesPreference = Plugin.Instance.Configuration.NotifySeriesWhenAvailable;
                var preference = NormalizeNotificationPreference(rawPreference); var seriesPreference = NormalizeSeriesNotificationPreference(rawSeriesPreference);
                logger.Debug("Availability notification settings read. NotifyWhenAvailableRaw={0}, NotifyWhenAvailable={1}, NotifySeriesWhenAvailableRaw={2}, NotifySeriesWhenAvailable={3}", rawPreference ?? "(null)", preference, rawSeriesPreference ?? "(null)", seriesPreference);
                var ignoredIds = new HashSet<string>(Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
                var posterNames = new List<string>(); var bannerNames = new List<string>();
                foreach (var opportunity in work.Opportunities)
                {
                    var item = library.GetItemById(opportunity.SeriesId) as Series; if (item == null) continue;
                    var currentSeasons = GetSeasons(item);
                    var live = GetLiveAvailability(opportunity, currentSeasons);
                    if (live.Poster && !ignoredIds.Contains(opportunity.SeriesId)) posterNames.Add(opportunity.SeriesName);
                    if (live.Banner && !ignoredIds.Contains(opportunity.SeriesId)) bannerNames.Add(opportunity.SeriesName);
                    if (ignoredIds.Contains(opportunity.SeriesId)) continue;
                    if (live.Poster) { if (PreferenceContains(preference, "Posters")) await SendTransientAdminToast("Season", "Posters", preference, "Season poster images available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false); else logger.Info("Availability notification skipped by preference. Type=Poster, Show={0}, Preference={1}", opportunity.SeriesName, preference); }
                    if (live.Banner) { if (PreferenceContains(preference, "Banners")) await SendTransientAdminToast("Season", "Banners", preference, "Season banner images available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false); else logger.Info("Availability notification skipped by preference. Type=Banner, Show={0}, Preference={1}", opportunity.SeriesName, preference); }
                    var seriesItem = library.GetItemById(opportunity.SeriesId) as Series;
                    if (seriesItem != null && (PreferenceContains(seriesPreference, "Posters")) && opportunity.SeriesPoster && !seriesItem.HasImage(ImageType.Primary, 0)) await SendTransientAdminToast("Series", "Posters", seriesPreference, "Series poster image available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false);
                    if (seriesItem != null && (PreferenceContains(seriesPreference, "Thumbs")) && opportunity.SeriesThumb && !seriesItem.HasImage(ImageType.Thumb, 0)) await SendTransientAdminToast("Series", "Thumbs", seriesPreference, "Series thumb image available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false);
                    if (seriesItem != null && (PreferenceContains(seriesPreference, "Banners")) && opportunity.SeriesBanner && !seriesItem.HasImage(ImageType.Banner, 0)) await SendTransientAdminToast("Series", "Banners", seriesPreference, "Series banner image available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false);
                    if (seriesItem != null && (PreferenceContains(seriesPreference, "Backdrops")) && opportunity.SeriesBackdrop && !Enumerable.Range(0, 20).Any(n => seriesItem.HasImage(ImageType.Backdrop, n))) await SendTransientAdminToast("Series", "Backdrops", seriesPreference, "Series backdrop image available for show " + opportunity.SeriesName, cancellationToken).ConfigureAwait(false);
                }
                var posterShows = posterNames.Count; var bannerShows = bannerNames.Count;
                var finalCache = new AvailabilityCache { Version = AvailabilityCacheVersion, CreatedUtc = DateTime.UtcNow, Entries = work.Opportunities.ToList(), SeriesIds = work.Opportunities.Where(x => x.Poster || x.Banner).Select(x => x.SeriesId).Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
                WriteJsonAtomically(availabilityPath, finalCache);
                if (fileSystem.FileExists(availabilityWorkPath)) fileSystem.DeleteFile(availabilityWorkPath);
                logger.Info("Availability provider opportunity counts. Shows={0}, ShowPoster={1}, ShowThumb={2}, ShowBanner={3}, ShowBackdrop={4}, SeasonPoster={5}, SeasonBanner={6}", work.Opportunities.Count, work.Opportunities.Count(x => x.SeriesPoster), work.Opportunities.Count(x => x.SeriesThumb), work.Opportunities.Count(x => x.SeriesBanner), work.Opportunities.Count(x => x.SeriesBackdrop), work.Opportunities.Count(x => x.Poster), work.Opportunities.Count(x => x.Banner));
                var overview = FormatAvailabilityOverview(work.Opportunities);
                logger.Info("Availability dashboard alert text. Text={0}", overview);
                CreateRunActivity("Consistent Season Images availability cache completed", overview, LogSeverity.Info);
                logger.Info("Availability cache build completed. Shows={0}, AvailableShows={1}, PosterShows={2}, BannerShows={3}", series.Length, finalCache.SeriesIds.Count, posterShows, bannerShows);
            }
            catch (OperationCanceledException) { CreateRunActivity("Consistent Season Images availability cache cancelled", "The resumable checkpoint was retained.", LogSeverity.Info); throw; }
            catch (Exception ex) { CreateRunActivity("Consistent Season Images availability cache failed", ex.Message, LogSeverity.Error); throw; }
            finally { lock (AvailabilitySync) availabilityBuilding = false; }
        }

        private string FormatAvailabilityOverview(IList<AvailabilityOpportunity> opportunities)
        {
            var showPosters = new List<string>(); var showThumbs = new List<string>(); var showBanners = new List<string>(); var showBackdrops = new List<string>();
            var seasonPosters = new List<string>(); var seasonBanners = new List<string>();
            var ignored = new HashSet<string>(Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
            foreach (var opportunity in opportunities)
            {
                var seriesItem = library.GetItemById(opportunity.SeriesId) as Series;
                if (seriesItem == null) continue;
                if (opportunity.SeriesPoster && !seriesItem.HasImage(ImageType.Primary, 0)) showPosters.Add(opportunity.SeriesName);
                if (opportunity.SeriesThumb && !seriesItem.HasImage(ImageType.Thumb, 0)) showThumbs.Add(opportunity.SeriesName);
                if (opportunity.SeriesBanner && !seriesItem.HasImage(ImageType.Banner, 0)) showBanners.Add(opportunity.SeriesName);
                if (opportunity.SeriesBackdrop && !Enumerable.Range(0, 20).Any(i => seriesItem.HasImage(ImageType.Backdrop, i))) showBackdrops.Add(opportunity.SeriesName);
                var live = GetLiveAvailability(opportunity, GetSeasons(seriesItem));
                if (!ignored.Contains(opportunity.SeriesId))
                {
                    if (live.Poster) seasonPosters.Add(opportunity.SeriesName);
                    if (live.Banner) seasonBanners.Add(opportunity.SeriesName);
                }
            }
            var groups = new List<string>();
            Action<string, IList<string>> addGroup = (label, names) =>
            {
                if (names.Count == 0) return;
                var distinctNames = names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var group = distinctNames.Length + " " + label;
                if (distinctNames.Length < 5) group += " (" + string.Join(", ", distinctNames) + ")";
                groups.Add(group);
            };
            addGroup("Show poster", showPosters); addGroup("Show thumb", showThumbs); addGroup("Show banner", showBanners); addGroup("Show backdrop", showBackdrops);
            addGroup("Season poster", seasonPosters); addGroup("Season banner", seasonBanners);
            return "Missing Image Availability: " + (groups.Count == 0 ? "No missing images" : string.Join("; ", groups));
        }
        private static string FormatAvailableShowCount(IList<string> names)
        {
            return names.Count + (names.Count > 0 && names.Count < 5 ? " (" + string.Join(", ", names) + ")" : string.Empty);
        }

        private static DateTime RandomizedRefreshUtc(string seriesId, DateTime refreshedUtc)
        {
            using (var sha = SHA256.Create())
            {
                var seed = (seriesId ?? string.Empty) + "|" + refreshedUtc.Ticks.ToString(CultureInfo.InvariantCulture);
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                var fraction = BitConverter.ToUInt32(bytes, 0) / (double)uint.MaxValue;
                var jitterTicks = (long)((fraction - 0.5d) * AvailabilityJitterWindow.Ticks);
                return refreshedUtc.Add(AvailabilityLifetime).AddTicks(jitterTicks);
            }
        }

        private static bool PreferenceContains(string preference, string value)
        {
            return (preference ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Any(x => string.Equals(x.Trim(), value, StringComparison.OrdinalIgnoreCase));
        }

        private static string NormalizeNotificationPreference(string value)
        {
            return NormalizePreferenceList(value, new[] { "Posters", "Banners" });
        }

        private static string NormalizeSeriesNotificationPreference(string value)
        {
            return NormalizePreferenceList(value, new[] { "Posters", "Thumbs", "Banners", "Backdrops" });
        }

        private static string NormalizeLayout(string value, string[] allowed, string fallback)
        {
            var selected = (value ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => allowed.FirstOrDefault(a => string.Equals(a, x.Trim(), StringComparison.OrdinalIgnoreCase)))
                .Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return selected.Length == 0 ? fallback : string.Join(",", selected);
        }

        private static string NormalizePreferenceList(string value, string[] allowed)
        {
            if (string.Equals(value, "All", StringComparison.OrdinalIgnoreCase)) return string.Join(",", allowed);
            var selected = (value ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => allowed.FirstOrDefault(a => string.Equals(a, x.Trim(), StringComparison.OrdinalIgnoreCase)))
                .Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return string.Join(",", selected);
        }
        private async Task SendTransientAdminToast(string scope, string imageType, string preference, string text, CancellationToken cancellationToken)
        {
            logger.Debug("Transient admin notification firing. Scope={0}, ImageType={1}, PreferenceSetting={2}, PreferenceValue={3}, Header={4}, Text={5}, TimeoutMs={6}", scope, imageType, scope == "Season" ? "NotifyWhenAvailable" : "NotifySeriesWhenAvailable", preference, "Consistent Season Images", text, 3000);
            var administratorIds = new HashSet<long>(users.GetUserIdList(new UserQuery { IsAdministrator = true, IsDisabled = false }, cancellationToken));
            var targets = sessions.Sessions.Where(x => administratorIds.Contains(x.UserInternalId)).ToArray(); var delivered = 0;
            foreach (var session in targets)
            {
                try { await sessions.SendMessageCommand(null, session.Id, new MediaBrowser.Model.Session.MessageCommand { Header = "Consistent Season Images", Text = text, TimeoutMs = 3000 }, cancellationToken).ConfigureAwait(false); delivered++; }
                catch (Exception ex) { logger.ErrorException("Transient admin notification failed. Session={0}, User={1}", ex, session.Id, session.UserName); }
            }
            logger.Debug("Transient admin notification completed. Scope={0}, ImageType={1}, PreferenceSetting={2}, PreferenceValue={3}, ActiveAdminSessions={4}, Delivered={5}, Header={6}, Text={7}", scope, imageType, scope == "Season" ? "NotifyWhenAvailable" : "NotifySeriesWhenAvailable", preference, targets.Length, delivered, "Consistent Season Images", text);
            logger.Info("Transient admin notification fired. ActiveAdminSessions={0}, Delivered={1}, Text={2}", targets.Length, delivered, text);
        }

        private void CreateRunActivity(string name, string overview, LogSeverity severity)
        {
            try { activities.Create(new ActivityLogEntry { Name = name, Overview = overview, ShortOverview = overview, Type = "ConsistentSeasonImagesAvailability", Date = DateTimeOffset.UtcNow, Severity = severity }); logger.Info("Persistent dashboard activity created. Name={0}", name); }
            catch (Exception ex) { logger.ErrorException("Persistent dashboard activity could not be created. Name={0}", ex, name); }
        }

        public object Get(ShowRequest request)
        {
            var series = library.GetItemById(request.SeriesId) as Series;
            if (series == null) throw new ArgumentException("Series not found.");
            var result = CreateShowResult(series, GetSeasons(series), true);
            result.Ignored = (Plugin.Instance.Configuration.IgnoredSeriesIds ?? new string[0]).Contains(result.Id, StringComparer.OrdinalIgnoreCase);
            var availability = LoadAvailability(); var opportunity = availability != null && availability.Version == AvailabilityCacheVersion ? availability.Entries.FirstOrDefault(x => string.Equals(x.SeriesId, result.Id, StringComparison.OrdinalIgnoreCase)) : null;
            var cachedSeasons = opportunity?.Seasons?.ToDictionary(x => x.SeasonId, StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, AvailabilitySeason>(StringComparer.OrdinalIgnoreCase);
            foreach (var season in result.Seasons)
            {
                AvailabilitySeason inventory; var hasInventory = cachedSeasons.TryGetValue(season.Id, out inventory); var regular = season.Number.HasValue && season.Number.Value >= 1;
                logger.Info("Selected show season classification. Show={0}, Season={1}, SeasonId={2}, Number={3}, RegularSeason={4}, EmbyPoster={5}, ProviderPosterAvailableSelectedLanguage={6}, ProviderPosterAvailableAllLanguages={7}, MissingPosterAvailableEligible={8}, ProviderScanCreatedUtc={9:O}, NextRefreshUtc={10:O}", series.Name, season.Name, season.Id, season.Number, regular, season.CurrentPoster, hasInventory && inventory.Poster, hasInventory && inventory.PosterAllLanguages, regular && !season.CurrentPoster && hasInventory && inventory.Poster, availability?.CreatedUtc, opportunity?.NextRefreshUtc);
            }
            logger.Info("Selected show summary. Show={0}, Id={1}, SeasonCount={2}, RegularMissingPoster={3}, MissingPosterIncludingSpecials={4}, AvailabilityCacheReady={5}", series.Name, request.SeriesId, result.Seasons.Count, result.MissingPoster, result.MissingPosterIncludingSpecials, availability != null && availability.Version == AvailabilityCacheVersion);
            return result;
        }

        public async Task<object> Get(FetchRequest request)
        {
            var fetchTimer = Stopwatch.StartNew();
            var correlationId = Guid.NewGuid().ToString("N").Substring(0, 12);
            logger.Debug("Fetch started. CorrelationId={0}, SeriesId={1}", correlationId, request.SeriesId);
            try
            {
                var series = library.GetItemById(request.SeriesId) as Series; if (series == null) throw new ArgumentException("Series not found.");
                if (request.SeriesOnly)
                {
                    var remoteSeries = await GetRemoteImages((BaseItem)series, request.IncludeAllLanguages, correlationId, default(CancellationToken), request.RefreshProviders).ConfigureAwait(false);
                    logger.Debug("Fetching series artwork. CorrelationId={0}, Name={1}, Id={2}, ProviderIds={3}, IncludeAllLanguages={4}", correlationId, series.Name, series.GetClientId(), string.Join(",", series.ProviderIds.Select(x => x.Key + "=" + x.Value)), request.IncludeAllLanguages);
                    var localPosters = LocalImages(series, ImageType.Primary); var localThumbs = LocalImages(series, ImageType.Thumb); var localBanners = LocalImages(series, ImageType.Banner); var localBackdrops = LocalImages(series, ImageType.Backdrop);
                    logger.Debug("Local series artwork inventory. CorrelationId={0}, Name={1}, Id={2}, Primary={3}, Thumb={4}, Banner={5}, Backdrop={6}, BackdropIndexes={7}", correlationId, series.Name, series.GetClientId(), localPosters.Count, localThumbs.Count, localBanners.Count, localBackdrops.Count, string.Join(",", localBackdrops.Select(x => x.Index)));
                    return new FetchResult { SeriesId = request.SeriesId, Name = series.Name, CorrelationId = correlationId, Seasons = new List<SeasonResult>(), SeriesArtwork = new SeriesArtworkResult { Id = series.GetClientId(), Name = series.Name, Posters = localPosters.Concat(Map(remoteSeries.Images, ImageType.Primary, "Poster")).ToList(), Thumbs = localThumbs.Concat(Map(remoteSeries.Images, ImageType.Thumb, "Thumb")).ToList(), Banners = localBanners.Concat(Map(remoteSeries.Images, ImageType.Banner, "Banner")).ToList(), Backdrops = localBackdrops.Concat(Map(remoteSeries.Images, ImageType.Backdrop, "Backdrop")).ToList() } };
                }
                var seasons = GetSeasons(series).Where(s => string.IsNullOrEmpty(request.SeasonId) || string.Equals(s.GetClientId(), request.SeasonId, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.IndexNumber).ToArray();
                if (!string.IsNullOrEmpty(request.SeasonId) && seasons.Length == 0) throw new ArgumentException("Season not found in series.");
                logger.Debug("Fetch resolved series. Name={0}, Path={1}, Seasons={2}, ProviderIds={3}", series.Name, series.Path ?? "(null)", seasons.Length, string.Join(",", series.ProviderIds.Select(x => x.Key + "=" + x.Value)));
                LogAvailableProviders("Series", series);
                var result = new FetchResult { SeriesId = request.SeriesId, Name = series.Name, CorrelationId = correlationId, Seasons = new List<SeasonResult>() };
                var cacheHits = 0; var cacheMisses = 0; var providerMilliseconds = 0L;
                foreach (var season in seasons)
                {
                    var seasonTimer = Stopwatch.StartNew();
                    logger.Debug("Fetch season identity. Season={0}, Id={1}, SeriesId={2}, ProviderIds={3}, ImageInfos={4}", season.Name, season.GetClientId(), season.SeriesId, string.Join(",", season.ProviderIds.Select(x => x.Key + "=" + x.Value)), string.Join(";", season.ImageInfos.Select(x => x.Type + "=" + x.Path)));
                    LogAvailableProviders("Season", season);
                    var fetched = await GetRemoteImages(season, request.IncludeAllLanguages, correlationId).ConfigureAwait(false);
                    cacheHits += fetched.CacheHits; cacheMisses += fetched.CacheMisses; providerMilliseconds += fetched.ProviderMilliseconds;
                    var posters = fetched.Images.Where(x => x.Type == ImageType.Primary).ToList();
                    var banners = fetched.Images.Where(x => x.Type == ImageType.Banner).ToList();
                    await ReconcileAvailabilitySeason(series, season, posters.Count > 0, banners.Count > 0, request.IncludeAllLanguages).ConfigureAwait(false);
                    var posterResults = Map(posters, ImageType.Primary); var bannerResults = Map(banners, ImageType.Banner);
                    posterResults = DistinctImages(posterResults); bannerResults = DistinctImages(bannerResults);
                    logger.Info("Fetch season completed. Show={0}, Season={1}, Id={2}, HasCurrentPoster={3}, PosterCount={4}, ProviderPosterCounts={5}, ElapsedMs={6}, CacheHits={7}, CacheMisses={8}", series.Name, season.Name, season.GetClientId(), season.HasImage(ImageType.Primary, 0), posterResults.Count, ProviderImageSummary(fetched.Images), seasonTimer.ElapsedMilliseconds, fetched.CacheHits, fetched.CacheMisses);
                    LogProviderCounts(season, posterResults.Concat(bannerResults));
                    var seasonPoster = LocalImageUrl(season, ImageType.Primary); var seasonBanner = LocalImageUrl(season, ImageType.Banner);
                    var posterTag = ImageTag(season, ImageType.Primary); var bannerTag = ImageTag(season, ImageType.Banner);
                    var posterInfo = season.GetImageInfo(ImageType.Primary, 0); var bannerInfo = season.GetImageInfo(ImageType.Banner, 0);
                    logger.Debug("Current Emby image URL. Season={0}, Id={1}, Type=Primary, Url={2}", season.Name, season.GetClientId(), CurrentImageUrl(season, ImageType.Primary, posterTag) ?? "(none)");
                    logger.Debug("Current Emby image URL. Season={0}, Id={1}, Type=Banner, Url={2}", season.Name, season.GetClientId(), CurrentImageUrl(season, ImageType.Banner, bannerTag) ?? "(none)");
                    result.Seasons.Add(new SeasonResult { Id = season.GetClientId(), Name = season.Name, Number = season.IndexNumber, CurrentPoster = seasonPoster, CurrentBanner = seasonBanner, CurrentPosterItemId = seasonPoster == null ? null : season.GetClientId(), CurrentBannerItemId = seasonBanner == null ? null : season.GetClientId(), CurrentPosterTag = posterTag, CurrentBannerTag = bannerTag, CurrentPosterWidth = DisplayWidth(posterInfo), CurrentPosterHeight = DisplayHeight(posterInfo), CurrentBannerWidth = DisplayWidth(bannerInfo), CurrentBannerHeight = DisplayHeight(bannerInfo), Posters = posterResults, Banners = bannerResults, ProviderDiagnostics = fetched.Diagnostics });
                }
                logger.Info("Fetch completed. CorrelationId={0}, Series={1}, Seasons={2}, TotalPosters={3}, TotalBanners={4}, ElapsedMs={5}, ProviderElapsedMs={6}, CacheHits={7}, CacheMisses={8}", correlationId, series.Name, result.Seasons.Count, result.Seasons.Sum(x => x.Posters.Count), result.Seasons.Sum(x => x.Banners.Count), fetchTimer.ElapsedMilliseconds, providerMilliseconds, cacheHits, cacheMisses);
                return result;
            }
            catch (Exception ex) { logger.ErrorException("Fetch failed. CorrelationId={0}, SeriesId={1}", ex, correlationId, request.SeriesId); throw; }
        }

        public async Task<object> Post(ApplyRequest request)
        {
            var applyTimer = Stopwatch.StartNew();
            logger.Debug("Apply started. SeasonId={0}, ImageType={1}, Url={2}, SourceItemId={3}", request.SeasonId, request.ImageType, request.ImageUrl ?? "(null)", request.SourceItemId ?? "(null)");
            try
            {
                var itemId = request.SeriesId ?? request.SeasonId;
                var item = library.GetItemById(itemId);
                if (!(item is Series) && !(item is Season)) throw new ArgumentException("Series or season not found.");
                ImageType type;
                var name = request.ImageType == "Poster" ? "Primary" : request.ImageType;
                if (!Enum.TryParse(name, true, out type) || type != ImageType.Primary && type != ImageType.Banner && type != ImageType.Thumb && type != ImageType.Backdrop) throw new ArgumentException("Unsupported image type.");

                var source = request.ImageUrl;
                if (!string.IsNullOrEmpty(request.SourceItemId))
                {
                    var sourceItem = library.GetItemById(request.SourceItemId);
                    ImageType sourceType;
                    var sourceTypeName = string.IsNullOrEmpty(request.SourceImageType) ? name : request.SourceImageType == "Poster" ? "Primary" : request.SourceImageType;
                    if (!Enum.TryParse(sourceTypeName, true, out sourceType)) throw new ArgumentException("Invalid source image type.");

                    var requestedIndex = request.SourceImageIndex ?? request.ImageIndex ?? 0;
                    var sourceInfo = sourceItem?.GetImageInfo(sourceType, requestedIndex);
                    var sourcePathAvailable = sourceInfo != null && !string.IsNullOrEmpty(sourceInfo.Path) && fileSystem.FileExists(sourceInfo.Path);

                    // Image indices can shift when Emby refreshes its image list between display and drop.
                    // Resolve by the captured tag to preserve the image the user dragged.
                    if (!string.IsNullOrEmpty(request.SourceImageTag) && sourceInfo != null && imageProcessor.GetImageCacheTag(sourceItem, sourceInfo) != request.SourceImageTag)
                    {
                        sourceInfo = null;
                        sourcePathAvailable = false;
                    }
                    if (!sourcePathAvailable && !string.IsNullOrEmpty(request.SourceImageTag) && sourceItem != null)
                    {
                        for (var i = 0; i < 20; i++)
                        {
                            var candidate = sourceItem.GetImageInfo(sourceType, i);
                            if (candidate == null || string.IsNullOrEmpty(candidate.Path) || !fileSystem.FileExists(candidate.Path)) continue;
                            if (imageProcessor.GetImageCacheTag(sourceItem, candidate) != request.SourceImageTag) continue;
                            sourceInfo = candidate;
                            sourcePathAvailable = true;
                            break;
                        }
                    }
                    if (!sourcePathAvailable) throw new ArgumentException("The selected current source image is unavailable or has changed. Refresh the series images and try again.");
                    source = sourceInfo.Path;
                }
                else
                {
                    Uri uri;
                    if (!Uri.TryCreate(source, UriKind.Absolute, out uri) || uri.Scheme != "https" && uri.Scheme != "http") throw new ArgumentException("A valid HTTP(S) image URL is required.");
                }

                var saveTimer = Stopwatch.StartNew();
                await providers.SaveImage(item, library.GetLibraryOptions(item), source, type, type == ImageType.Backdrop ? request.ImageIndex : 0, new long[0], new DirectoryService(logger, fileSystem), true, CancellationToken.None).ConfigureAwait(false);
                saveTimer.Stop();
                logger.Debug("Apply image saved. Item={0}, Id={1}, ImageType={2}, SaveImageElapsedMs={3}", item.Name, item.GetClientId(), type, saveTimer.ElapsedMilliseconds);
                item.UpdateToRepository(ItemUpdateType.ImageUpdate);
                applyTimer.Stop();
                logger.Info("Apply completed. Item={0}, Id={1}, ImageType={2}, ElapsedMs={3}, SaveImageElapsedMs={4}", item.Name, item.GetClientId(), type, applyTimer.ElapsedMilliseconds, saveTimer.ElapsedMilliseconds);
                return new ApplyResult { Success = true, SeasonId = itemId, ImageType = request.ImageType };
            }
            catch (Exception ex) { logger.ErrorException("Apply failed. SeasonId={0}, ImageType={1}, Url={2}", ex, request.SeasonId, request.ImageUrl); throw; }
        }

        public object Delete(RemoveImageRequest request)
        {
            logger.Debug("Remove image started. SeasonId={0}, ImageType={1}", request.SeasonId, request.ImageType);
            try
            {
                var itemId = request.SeriesId ?? request.SeasonId;
                var season = library.GetItemById(itemId);
                if (!(season is Series) && !(season is Season)) throw new ArgumentException("Series or season not found.");
                ImageType type;
                var name = request.ImageType == "Poster" ? "Primary" : request.ImageType;
                if (!Enum.TryParse(name, true, out type) || type != ImageType.Primary && type != ImageType.Banner && type != ImageType.Thumb && type != ImageType.Backdrop) throw new ArgumentException("Unsupported image type.");
                var imageIndex = request.ImageIndex ?? 0;
                if (!season.HasImage(type, imageIndex)) throw new ArgumentException("The selected current image no longer exists.");
                season.DeleteImage(type, imageIndex);
                season.UpdateToRepository(ItemUpdateType.ImageUpdate);
                logger.Info("Remove image completed. Season={0}, Id={1}, ImageType={2}", season.Name, request.SeasonId, type);
                return new ApplyResult { Success = true, SeasonId = request.SeasonId, ImageType = request.ImageType };
            }
            catch (Exception ex) { logger.ErrorException("Remove image failed. SeasonId={0}, ImageType={1}", ex, request.SeasonId, request.ImageType); throw; }
        }

        public object Delete(ClearCacheRequest request)
        {
            var removed = fileSystem.DirectoryExists(cachePath) ? fileSystem.GetFilePaths(cachePath, true).Count() : 0;
            if (fileSystem.DirectoryExists(cachePath)) fileSystem.DeleteDirectory(cachePath, true);
            logger.Info("Provider image cache cleared. Path={0}, FilesRemoved={1}", cachePath, removed);
            return new ClearCacheResult { Success = true, FilesRemoved = removed };
        }

        private ShowResult CreateShowResult(Series series, Season[] seasons, bool includeSeasons)
        {
            seasons = seasons ?? new Season[0];
            var regularSeasons = seasons.Where(x => x.IndexNumber.HasValue && x.IndexNumber.Value >= 1).ToArray();
            return new ShowResult
            {
                Id = series.GetClientId(),
                Name = series.Name,
                MissingPoster = regularSeasons.Any(x => !x.HasImage(ImageType.Primary, 0)),
                MissingPosterIncludingSpecials = seasons.Any(x => !x.HasImage(ImageType.Primary, 0)),
                MissingBanner = regularSeasons.Any(x => !x.HasImage(ImageType.Banner, 0)),
                MissingBannerIncludingSpecials = seasons.Any(x => !x.HasImage(ImageType.Banner, 0)),
                HasSeriesPoster = series.HasImage(ImageType.Primary, 0), HasSeriesThumb = series.HasImage(ImageType.Thumb, 0), HasSeriesBanner = series.HasImage(ImageType.Banner, 0), HasSeriesBackdrop = Enumerable.Range(0, 20).Any(i => series.HasImage(ImageType.Backdrop, i)),
                Seasons = includeSeasons ? seasons.OrderBy(x => x.IndexNumber).Select(x => new SeasonSummary { Id = x.GetClientId(), Name = x.Name, Number = x.IndexNumber, CurrentPoster = x.HasImage(ImageType.Primary, 0), CurrentBanner = x.HasImage(ImageType.Banner, 0), CurrentPosterTag = ImageTag(x, ImageType.Primary), CurrentBannerTag = ImageTag(x, ImageType.Banner) }).ToList() : null
            };
        }

        private Season[] GetSeasons(Series series) { return library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { typeof(Season).Name }, AncestorIds = new[] { series.InternalId }, Recursive = true }).OfType<Season>().ToArray(); }
        private sealed class ProviderFetchResult { public List<RemoteImageInfo> Images { get; set; } = new List<RemoteImageInfo>(); public List<ProviderDiagnostic> Diagnostics { get; set; } = new List<ProviderDiagnostic>(); public int CacheHits { get; set; } public int CacheMisses { get; set; } public long ProviderMilliseconds { get; set; } }
        private sealed class CacheReadResult { public List<RemoteImageInfo> Images { get; set; } public DateTime CreatedUtc { get; set; } public bool IsFresh { get; set; } }
        private sealed class ProviderGate { public SemaphoreSlim Lock { get; } = new SemaphoreSlim(1, 1); public DateTime NextRequestUtc { get; set; } public int ConsecutiveFailures { get; set; } public DateTime OpenUntilUtc { get; set; } }
        private sealed class ProviderCircuitOpenException : Exception { public int RetryAfterSeconds { get; } public ProviderCircuitOpenException(int seconds) : base("Provider requests are paused after repeated failures.") { RetryAfterSeconds = seconds; } }
        private async Task<ProviderFetchResult> GetRemoteImages(BaseItem season, bool includeAllLanguages, string correlationId, CancellationToken cancellationToken = default(CancellationToken), bool forceRefresh = false)
        {
            var isSeries = season is Series;
            var libraryOptions = library.GetLibraryOptions(season);
            var fetched = await GetRegisteredProviderImages(season, libraryOptions, IsAllowedImageProvider, "TheMovieDb+TheTVDB", correlationId, cancellationToken, forceRefresh).ConfigureAwait(false);
            // These BaseItem helpers apply Emby's inheritance rules. Reading LibraryOptions or
            // ServerConfiguration directly can legitimately return blank even when Emby's image
            // picker has resolved a current language for this item.
            var language = FirstNonBlank(season.GetPreferredImageLanguage(libraryOptions), season.GetPreferredMetadataLanguage(libraryOptions), libraryOptions.PreferredImageLanguage, libraryOptions.PreferredMetadataLanguage, configuration.Configuration.PreferredMetadataLanguage, "en");
            var beforeFilter = fetched.Images.Count;
            var providerLanguages = LanguageSummary(fetched.Images);
            var eligibleImages = fetched.Images.Where(x => (x.Type == ImageType.Primary || x.Type == ImageType.Banner || isSeries && (x.Type == ImageType.Thumb || x.Type == ImageType.Backdrop)) && (!isSeries || IsMovieDb(x.ProviderName) || IsTvdb(x.ProviderName))).ToList();
            var excludedProviderImages = fetched.Images.Except(eligibleImages).Where(x => x.Type == ImageType.Primary || x.Type == ImageType.Banner || isSeries && (x.Type == ImageType.Thumb || x.Type == ImageType.Backdrop)).ToList();
            if (excludedProviderImages.Count > 0) logger.Warn("Series artwork excluded results from non-TMDB/TVDB providers. CorrelationId={0}, Item={1}, Id={2}, Excluded={3}", correlationId, season.Name, season.GetClientId(), ProviderImageSummary(excludedProviderImages));
            var languageMatches = eligibleImages.Where(x => includeAllLanguages || MatchesLanguage(x, language)).ToList();
            logger.Debug("Series artwork provider results before language filtering. CorrelationId={0}, Item={1}, Id={2}, EffectiveLanguage={3}, AllLanguages={4}, Eligible={5}, TypeCounts={6}, ProviderTypeCounts={7}, Languages={8}", correlationId, season.Name, season.GetClientId(), language ?? "(none)", includeAllLanguages, eligibleImages.Count, ImageTypeCounts(eligibleImages), ProviderImageSummary(eligibleImages), LanguageSummary(eligibleImages));
            var rejectedLanguageImages = eligibleImages.Except(languageMatches).ToList();
            if (rejectedLanguageImages.Count > 0) logger.Debug("Provider images filtered by language. CorrelationId={0}, Item={1}, Id={2}, EffectiveLanguage={3}, Filtered={4}, Languages={5}, ProviderTypeCounts={6}", correlationId, season.Name, season.GetClientId(), language ?? "(none)", rejectedLanguageImages.Count, LanguageSummary(rejectedLanguageImages), ProviderImageSummary(rejectedLanguageImages));
            fetched.Images = languageMatches.GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList();
            foreach (var diagnostic in fetched.Diagnostics)
            {
                diagnostic.PosterCount = fetched.Images.Count(x => SameProvider(x.ProviderName, diagnostic.Provider) && x.Type == ImageType.Primary);
                diagnostic.BannerCount = fetched.Images.Count(x => SameProvider(x.ProviderName, diagnostic.Provider) && x.Type == ImageType.Banner);
                if ((diagnostic.Status == "Success" || diagnostic.Status == "Cached") && diagnostic.PosterCount + diagnostic.BannerCount == 0) { diagnostic.Status = "Empty"; diagnostic.Message = includeAllLanguages ? "Provider returned no images." : "Provider returned no images matching the selected language."; }
            }
            logger.Debug("Provider image aggregation completed. CorrelationId={0}, Item={1}, Id={2}, IsSeries={3}, IncludeAllLanguages={4}, EffectiveLanguage={5}, BeforeLanguageFilter={6}, AfterLanguageFilter={7}, ProviderLanguages={8}, ProviderCounts={9}, ProviderTypeCounts={10}, CacheHits={11}, CacheMisses={12}, ProviderMilliseconds={13}", correlationId, season.Name, season.GetClientId(), isSeries, includeAllLanguages, language ?? "(none)", beforeFilter, fetched.Images.Count, providerLanguages, ProviderSummary(fetched.Images), ProviderImageSummary(fetched.Images), fetched.CacheHits, fetched.CacheMisses, fetched.ProviderMilliseconds);
            return fetched;
        }
        private async Task<ProviderFetchResult> GetRegisteredProviderImages(BaseItem item, MediaBrowser.Model.Configuration.LibraryOptions libraryOptions, Func<IRemoteImageProvider, bool> selector, string selectionName, string correlationId, CancellationToken cancellationToken, bool forceRefresh = false)
        {
            var result = new ProviderFetchResult();
            var property = providers.GetType().GetProperty("ImageProviders");
            var registered = property == null ? null : property.GetValue(providers, null) as IEnumerable;
            if (registered == null)
            {
                logger.Error("Provider manager does not expose its ImageProviders collection. RuntimeType={0}, PropertyFound={1}", providers.GetType().AssemblyQualifiedName, property != null);
                return result;
            }
            var remoteProviders = registered.Cast<object>().OfType<IRemoteImageProvider>().ToArray();
            logger.Debug("Registered remote-provider inventory. Item={0}, ItemType={1}, Count={2}, Providers={3}", item.Name, item.GetType().FullName, remoteProviders.Length, string.Join(";", remoteProviders.Select(x => x.Name + "|" + x.GetType().FullName)));
            var selectedProviders = remoteProviders.Where(selector).ToArray();
            logger.Debug("Registered image-provider selection. Selection={0}, Item={1}, Matches={2}, Providers={3}", selectionName, item.Name, selectedProviders.Length, string.Join(",", selectedProviders.Select(x => x.Name + "|" + x.GetType().FullName)));
            foreach (var provider in selectedProviders)
            {
                ProviderDiagnostic diagnostic = null;
                try
                {
                    var supports = provider.Supports(item);
                    var supportedTypes = supports ? provider.GetSupportedImages(item).ToArray() : new ImageType[0];
                    if (!supports || !supportedTypes.Any(x => x == ImageType.Primary || x == ImageType.Banner || item is Series && (x == ImageType.Thumb || x == ImageType.Backdrop))) { logger.Debug("Provider skipped for item. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, Supports={4}, SupportedTypes={5}, IsSeries={6}", correlationId, item.Name, item.GetClientId(), provider.Name, supports, string.Join(",", supportedTypes), item is Series); continue; }
                    logger.Debug("Provider eligible for item. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, RuntimeType={4}, SupportedTypes={5}", correlationId, item.Name, item.GetClientId(), provider.Name, provider.GetType().FullName, string.Join(",", supportedTypes));
                    diagnostic = new ProviderDiagnostic { Provider = provider.Name, SupportsPosters = supportedTypes.Contains(ImageType.Primary), SupportsBanners = supportedTypes.Contains(ImageType.Banner) };
                    result.Diagnostics.Add(diagnostic);
                    var cached = await ReadCache(item, provider, libraryOptions).ConfigureAwait(false);
                    if (cached != null && cached.IsFresh && !forceRefresh) { result.Images.AddRange(cached.Images); result.CacheHits++; diagnostic.Status = "Cached"; diagnostic.Message = "Loaded from the provider metadata cache."; diagnostic.Attempts = 0; logger.Debug("Using fresh provider cache entry. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, AgeMinutes={4:F1}, Results={5}, TypeCounts={6}, ProviderTypeCounts={7}", correlationId, item.Name, item.GetClientId(), provider.Name, (DateTime.UtcNow - cached.CreatedUtc).TotalMinutes, cached.Images.Count, ImageTypeCounts(cached.Images), ProviderImageSummary(cached.Images)); continue; }
                    if (cached != null && cached.IsFresh && forceRefresh) logger.Debug("Bypassing fresh provider cache at user request. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, AgeMinutes={4:F1}, CachedResults={5}, CachedTypeCounts={6}", correlationId, item.Name, item.GetClientId(), provider.Name, (DateTime.UtcNow - cached.CreatedUtc).TotalMinutes, cached.Images.Count, ImageTypeCounts(cached.Images));
                    result.CacheMisses++;
                    var timer = Stopwatch.StartNew();
                    Exception lastError = null;
                    List<RemoteImageInfo> matching = null;
                    for (var attempt = 1; attempt <= MaximumProviderAttempts; attempt++)
                    {
                        diagnostic.Attempts = attempt;
                        try { matching = await InvokeProvider(provider, item, libraryOptions, correlationId, forceRefresh, cancellationToken).ConfigureAwait(false); lastError = null; break; }
                        catch (Exception ex)
                        {
                            if (cancellationToken.IsCancellationRequested) throw;
                            lastError = ex;
                            var transient = IsTransient(ex);
                            logger.Debug("Provider attempt failed. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, Attempt={4}/{5}, ElapsedMs={6}, Transient={7}, ExceptionType={8}, Error={9}", correlationId, item.Name, item.GetClientId(), provider.Name, attempt, MaximumProviderAttempts, timer.ElapsedMilliseconds, transient, ex.GetType().FullName, FlattenMessage(ex));
                            if (!transient || attempt == MaximumProviderAttempts || ex is ProviderCircuitOpenException) break;
                            var retryAfter = TryGetRetryAfterSeconds(ex);
                            await Task.Delay(TimeSpan.FromSeconds(retryAfter.HasValue ? Math.Min(120, Math.Max(1, retryAfter.Value)) : attempt == 1 ? 1 : 3), cancellationToken).ConfigureAwait(false);
                        }
                    }
                    timer.Stop(); result.ProviderMilliseconds += timer.ElapsedMilliseconds;
                    if (lastError == null)
                    {
                        result.Images.AddRange(matching); await WriteCache(item, provider, libraryOptions, matching).ConfigureAwait(false);
                        diagnostic.Status = matching.Count == 0 ? "Empty" : "Success"; diagnostic.Message = matching.Count == 0 ? "Provider returned no images." : "Provider responded normally.";
                        logger.Debug("Provider response image breakdown. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, Attempts={4}, ElapsedMs={5}, Results={6}, TypeCounts={7}, ProviderTypeCounts={8}, Languages={9}", correlationId, item.Name, item.GetClientId(), provider.Name, diagnostic.Attempts, timer.ElapsedMilliseconds, matching.Count, ImageTypeCounts(matching), ProviderImageSummary(matching), LanguageSummary(matching));
                        if (diagnostic.Attempts > 1) logger.Info("Provider recovered after retry. CorrelationId={0}, Item={1}, Provider={2}, Results={3}, Attempts={4}, ElapsedMs={5}", correlationId, item.Name, provider.Name, matching.Count, diagnostic.Attempts, timer.ElapsedMilliseconds);
                        else logger.Debug("Registered provider invocation completed. CorrelationId={0}, Item={1}, Provider={2}, Results={3}, Attempts={4}, ElapsedMs={5}", correlationId, item.Name, provider.Name, matching.Count, diagnostic.Attempts, timer.ElapsedMilliseconds);
                    }
                    else
                    {
                        ClassifyFailure(lastError, diagnostic);
                        if (cached != null) { result.Images.AddRange(cached.Images); diagnostic.UsedStaleCache = true; diagnostic.StaleCacheAgeHours = (DateTime.UtcNow - cached.CreatedUtc).TotalHours; diagnostic.Message += " Showing stale cached results."; logger.Debug("Using stale provider cache after request failure. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, AgeHours={4:F1}, Results={5}, TypeCounts={6}, ProviderTypeCounts={7}, FailureStatus={8}", correlationId, item.Name, item.GetClientId(), provider.Name, diagnostic.StaleCacheAgeHours, cached.Images.Count, ImageTypeCounts(cached.Images), ProviderImageSummary(cached.Images), diagnostic.Status); }
                        logger.ErrorException("Registered provider invocation failed. CorrelationId={0}, Item={1}, Provider={2}, Status={3}, Attempts={4}, UsedStaleCache={5}", lastError, correlationId, item.Name, provider.Name, diagnostic.Status, diagnostic.Attempts, diagnostic.UsedStaleCache);
                    }
                }
                catch (Exception ex)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    if (diagnostic == null) { diagnostic = new ProviderDiagnostic { Provider = provider.Name }; result.Diagnostics.Add(diagnostic); }
                    ClassifyFailure(ex, diagnostic);
                    logger.ErrorException("Registered provider setup failed. CorrelationId={0}, Item={1}, Provider={2}, RuntimeType={3}", ex, correlationId, item.Name, provider.Name, provider.GetType().AssemblyQualifiedName);
                }
            }
            return result;
        }
        private async Task<List<RemoteImageInfo>> InvokeProvider(IRemoteImageProvider provider, BaseItem item, MediaBrowser.Model.Configuration.LibraryOptions libraryOptions, string correlationId, bool forceRefresh, CancellationToken cancellationToken)
        {
            var gateKey = provider.GetType().AssemblyQualifiedName ?? provider.Name;
            var gate = ProviderGates.GetOrAdd(gateKey, _ => new ProviderGate());
            await gate.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var now = DateTime.UtcNow;
                if (gate.OpenUntilUtc > now) throw new ProviderCircuitOpenException(Math.Max(1, (int)Math.Ceiling((gate.OpenUntilUtc - now).TotalSeconds)));
                var delay = gate.NextRequestUtc - now;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                gate.NextRequestUtc = DateTime.UtcNow + ProviderMinimumInterval;
                try
                {
                    using (var timeout = new CancellationTokenSource(ProviderTimeout))
                    using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
                    {
                        var providerCall = Stopwatch.StartNew();
                        logger.Debug("Remote image provider request started. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, RuntimeType={4}, ProviderIds={5}, PreferredImageLanguage={6}, PreferredMetadataLanguage={7}, RefreshProviders={8}, TimeoutSeconds={9}", correlationId, item.Name, item.GetClientId(), provider.Name, provider.GetType().FullName, string.Join(",", item.ProviderIds.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value)), libraryOptions.PreferredImageLanguage ?? "(none)", libraryOptions.PreferredMetadataLanguage ?? "(none)", forceRefresh, ProviderTimeout.TotalSeconds);
                        IEnumerable<RemoteImageInfo> fetched;
                        if (provider is IRemoteImageProviderWithOptions withOptions)
                        {
                            var options = new RemoteImageFetchOptions { Item = item, LibraryOptions = libraryOptions, DirectoryService = new DirectoryService(logger, fileSystem) };
                            fetched = await withOptions.GetImages(options, cancellation.Token).ConfigureAwait(false);
                        }
                        else fetched = await provider.GetImages(item, libraryOptions, cancellation.Token).ConfigureAwait(false);
                        gate.ConsecutiveFailures = 0; gate.OpenUntilUtc = DateTime.MinValue;
                        var allImages = (fetched ?? Enumerable.Empty<RemoteImageInfo>()).ToList();
                        var relevantImages = allImages.Where(x => x.Type == ImageType.Primary || x.Type == ImageType.Banner || item is Series && (x.Type == ImageType.Thumb || x.Type == ImageType.Backdrop)).ToList();
                        providerCall.Stop();
                        logger.Debug("Remote image provider response received. CorrelationId={0}, Item={1}, Id={2}, Provider={3}, RuntimeType={4}, ElapsedMs={5}, AllResults={6}, AllTypeCounts={7}, RelevantResults={8}, RelevantTypeCounts={9}, Images={10}", correlationId, item.Name, item.GetClientId(), provider.Name, provider.GetType().FullName, providerCall.ElapsedMilliseconds, allImages.Count, ImageTypeCounts(allImages), relevantImages.Count, ImageTypeCounts(relevantImages), RemoteImageDetails(allImages));
                        return relevantImages;
                    }
                }
                catch
                {
                    gate.ConsecutiveFailures++;
                    if (gate.ConsecutiveFailures >= MaximumProviderAttempts) gate.OpenUntilUtc = DateTime.UtcNow.AddMinutes(1);
                    throw;
                }
            }
            finally { gate.Lock.Release(); }
        }
        private static bool SameProvider(string imageProvider, string diagnosticProvider)
        {
            if (string.Equals(imageProvider, diagnosticProvider, StringComparison.OrdinalIgnoreCase)) return true;
            return IsMovieDb(imageProvider) && IsMovieDb(diagnosticProvider) || IsTvdb(imageProvider) && IsTvdb(diagnosticProvider);
        }
        private static bool IsTransient(Exception ex)
        {
            if (ex is ProviderCircuitOpenException || ex is TimeoutException || ex is TaskCanceledException || ex is OperationCanceledException) return true;
            var status = TryGetStatusCode(ex);
            if (status == 408 || status == 425 || status == 429 || status >= 500 && status <= 599) return true;
            var text = FlattenMessage(ex).ToLowerInvariant();
            return text.Contains("timeout") || text.Contains("timed out") || text.Contains("too many request") || text.Contains("rate limit") || text.Contains("temporar") || text.Contains("connection") || text.Contains("unavailable") || text.Contains("dns") || text.Contains("socket");
        }
        private static void ClassifyFailure(Exception ex, ProviderDiagnostic diagnostic)
        {
            var status = TryGetStatusCode(ex);
            var text = FlattenMessage(ex).ToLowerInvariant();
            if (ex is ProviderCircuitOpenException circuit)
            {
                diagnostic.Status = "Paused"; diagnostic.Message = "Provider requests are temporarily paused after repeated failures."; diagnostic.RetryAfterSeconds = circuit.RetryAfterSeconds;
            }
            else if (status == 429) { diagnostic.Status = "RateLimited"; diagnostic.Message = "Provider rate-limited the request."; diagnostic.RetryAfterSeconds = TryGetRetryAfterSeconds(ex); }
            else if (ex is TimeoutException || ex is TaskCanceledException || ex is OperationCanceledException || text.Contains("timeout") || text.Contains("timed out")) { diagnostic.Status = "TimedOut"; diagnostic.Message = "Provider timed out."; }
            else if (status >= 500 && status <= 599 || text.Contains("unavailable") || text.Contains("connection") || text.Contains("dns") || text.Contains("socket")) { diagnostic.Status = "Unavailable"; diagnostic.Message = "Provider appears to be unavailable."; }
            else if (text.Contains("too many request") || text.Contains("rate limit")) { diagnostic.Status = "RateLimitSuspected"; diagnostic.Message = "Provider rate limiting is suspected."; }
            else { diagnostic.Status = "Failed"; diagnostic.Message = "Provider request failed; see the Emby server log."; }
        }
        private static int? TryGetStatusCode(Exception ex)
        {
            for (var current = ex; current != null; current = current.InnerException)
            {
                foreach (var name in new[] { "StatusCode", "HttpStatusCode" })
                {
                    try
                    {
                        var property = current.GetType().GetProperty(name);
                        if (property != null) { var value = property.GetValue(current, null); if (value != null) return Convert.ToInt32(value); }
                    }
                    catch { }
                }
                var message = current.Message ?? string.Empty;
                foreach (var code in new[] { 408, 425, 429, 500, 502, 503, 504 }) if (message.IndexOf(code.ToString(), StringComparison.Ordinal) >= 0) return code;
            }
            return null;
        }
        private static int? TryGetRetryAfterSeconds(Exception ex)
        {
            for (var current = ex; current != null; current = current.InnerException)
            {
                try
                {
                    var property = current.GetType().GetProperty("RetryAfter") ?? current.GetType().GetProperty("RetryAfterSeconds");
                    if (property == null) continue;
                    var value = property.GetValue(current, null);
                    if (value is TimeSpan span) return Math.Max(1, (int)Math.Ceiling(span.TotalSeconds));
                    if (value is DateTime date) return Math.Max(1, (int)Math.Ceiling((date.ToUniversalTime() - DateTime.UtcNow).TotalSeconds));
                    if (value != null) return Math.Max(1, Convert.ToInt32(value));
                }
                catch { }
            }
            return null;
        }
        private static string FlattenMessage(Exception ex)
        {
            var messages = new List<string>();
            for (var current = ex; current != null; current = current.InnerException) if (!string.IsNullOrWhiteSpace(current.Message)) messages.Add(current.Message);
            return string.Join(" --> ", messages);
        }
        private static bool MatchesLanguage(RemoteImageInfo image, string preferredLanguage)
        {
            if (string.IsNullOrWhiteSpace(preferredLanguage) || string.IsNullOrWhiteSpace(image.Language)) return true;
            var preferred = preferredLanguage.Split('-')[0];
            var actual = image.Language.Split('-')[0];
            return string.Equals(preferredLanguage, image.Language, StringComparison.OrdinalIgnoreCase) || string.Equals(preferred, actual, StringComparison.OrdinalIgnoreCase);
        }
        private static string FirstNonBlank(params string[] values) { return values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)); }
        private static string LanguageSummary(IEnumerable<RemoteImageInfo> images)
        {
            var groups = images.GroupBy(x => string.IsNullOrWhiteSpace(x.Language) ? "(neutral)" : x.Language, StringComparer.OrdinalIgnoreCase).Select(x => x.Key + "=" + x.Count()).ToArray();
            return groups.Length == 0 ? "(none)" : string.Join(",", groups);
        }
        private string CacheFile(BaseItem item, IRemoteImageProvider provider, MediaBrowser.Model.Configuration.LibraryOptions options)
        {
            var identity = item.GetClientId() + "|" + provider.GetType().AssemblyQualifiedName + "|" + (options.PreferredImageLanguage ?? options.PreferredMetadataLanguage ?? string.Empty) + "|" + string.Join(";", item.ProviderIds.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value));
            using (var sha = SHA256.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", string.Empty).ToLowerInvariant();
                return Path.Combine(cachePath, hash + ".json");
            }
        }
        private async Task<CacheReadResult> ReadCache(BaseItem item, IRemoteImageProvider provider, MediaBrowser.Model.Configuration.LibraryOptions options)
        {
            var path = CacheFile(item, provider, options);
            await CacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!fileSystem.FileExists(path)) return null;
                var entry = json.DeserializeFromFile<ProviderImageCacheEntry>(path);
                if (entry == null) return null;
                var age = DateTime.UtcNow - entry.CreatedUtc;
                var imageCount = entry.Images == null ? 0 : entry.Images.Count;
                var lifetime = item is Series ? SeriesCacheLifetime : CacheLifetime;
                var fresh = age < lifetime;
                logger.Debug("Provider image cache {0}. Item={1}, Id={2}, Provider={3}, AgeMinutes={4:F1}, LifetimeMinutes={5}, Results={6}, TypeCounts={7}, ProviderTypeCounts={8}", fresh ? "hit" : "stale", item.Name, item.GetClientId(), provider.Name, age.TotalMinutes, lifetime.TotalMinutes, imageCount, ImageTypeCounts(entry.Images ?? new List<CachedRemoteImage>()), CachedProviderImageSummary(entry.Images));
                return new CacheReadResult { CreatedUtc = entry.CreatedUtc, IsFresh = fresh, Images = (entry.Images ?? new List<CachedRemoteImage>()).Select(FromCached).ToList() };
            }
            catch (Exception ex) { logger.Warn("Provider image cache read failed; fetching fresh. Path={0}, Error={1}", path, ex.Message); return null; }
            finally { CacheLock.Release(); }
        }
        private async Task WriteCache(BaseItem item, IRemoteImageProvider provider, MediaBrowser.Model.Configuration.LibraryOptions options, List<RemoteImageInfo> images)
        {
            var path = CacheFile(item, provider, options);
            await CacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!fileSystem.DirectoryExists(cachePath)) fileSystem.CreateDirectory(cachePath);
                json.SerializeToFile(new ProviderImageCacheEntry { CreatedUtc = DateTime.UtcNow, Images = images.Select(ToCached).ToList() }, path);
            }
            catch (Exception ex) { logger.Warn("Provider image cache write failed. Path={0}, Error={1}", path, ex.Message); }
            finally { CacheLock.Release(); }
        }
        private static CachedRemoteImage ToCached(RemoteImageInfo image) { return new CachedRemoteImage { ProviderName = image.ProviderName, Url = image.Url, ThumbnailUrl = image.ThumbnailUrl, Height = image.Height, Width = image.Width, Language = image.Language, DisplayLanguage = image.DisplayLanguage, Type = image.Type }; }
        private static RemoteImageInfo FromCached(CachedRemoteImage image) { return new RemoteImageInfo { ProviderName = image.ProviderName, Url = image.Url, ThumbnailUrl = image.ThumbnailUrl, Height = image.Height, Width = image.Width, Language = image.Language, DisplayLanguage = image.DisplayLanguage, Type = image.Type }; }
        private static bool IsMovieDb(string providerName)
        {
            return !string.IsNullOrWhiteSpace(providerName) && (providerName.IndexOf("MovieDb", StringComparison.OrdinalIgnoreCase) >= 0 || providerName.IndexOf("Movie Database", StringComparison.OrdinalIgnoreCase) >= 0 || string.Equals(providerName, "TMDB", StringComparison.OrdinalIgnoreCase));
        }
        private static bool IsTvdb(string providerName)
        {
            return !string.IsNullOrWhiteSpace(providerName) && providerName.IndexOf("TVDB", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        private static bool IsAllowedImageProvider(IRemoteImageProvider provider)
        {
            var name = provider.Name ?? string.Empty;
            var type = provider.GetType().FullName ?? string.Empty;
            return string.Equals(name, "TheMovieDb", StringComparison.OrdinalIgnoreCase)
                && type.StartsWith("MovieDb.", StringComparison.OrdinalIgnoreCase)
                && (type.IndexOf("SeriesImageProvider", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("SeasonImageProvider", StringComparison.OrdinalIgnoreCase) >= 0)
                || string.Equals(name, "TheTVDB", StringComparison.OrdinalIgnoreCase)
                && type.StartsWith("Tvdb.", StringComparison.OrdinalIgnoreCase)
                && (type.IndexOf("SeriesImageProvider", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("SeasonImageProvider", StringComparison.OrdinalIgnoreCase) >= 0);
        }
        private static string ProviderSummary(IEnumerable<RemoteImageInfo> images)
        {
            var groups = images.GroupBy(x => x.ProviderName ?? "(unknown)").Select(x => x.Key + "=" + x.Count()).ToArray();
            return groups.Length == 0 ? "(none)" : string.Join(",", groups);
        }
        private static string ImageTypeCounts(IEnumerable<RemoteImageInfo> images) { return string.Join(",", images.GroupBy(x => x.Type).Select(x => x.Key + "=" + x.Count())); }
        private static string ProviderImageSummary(IEnumerable<RemoteImageInfo> images) { return string.Join(";", images.GroupBy(x => new { Provider = x.ProviderName ?? "(unknown)", x.Type }).Select(x => x.Key.Provider + "/" + x.Key.Type + "=" + x.Count())); }
        private static string RemoteImageDetails(IEnumerable<RemoteImageInfo> images) { return string.Join(" || ", images.Select(x => "Provider=" + (x.ProviderName ?? "(unknown)") + ",Type=" + x.Type + ",Language=" + (x.Language ?? "(none)") + ",Size=" + (x.Width.HasValue ? x.Width.Value.ToString() : "?") + "x" + (x.Height.HasValue ? x.Height.Value.ToString() : "?") + ",Url=" + SafeImageUrl(x.Url))); }
        private static string SafeImageUrl(string value) { if (string.IsNullOrWhiteSpace(value)) return "(none)"; Uri uri; if (!Uri.TryCreate(value, UriKind.Absolute, out uri)) return value; var builder = new UriBuilder(uri) { Query = string.Empty, Fragment = string.Empty }; return builder.Uri.ToString(); }
        private static string ImageTypeCounts(IEnumerable<CachedRemoteImage> images) { return string.Join(",", (images ?? Enumerable.Empty<CachedRemoteImage>()).GroupBy(x => x.Type).Select(x => x.Key + "=" + x.Count())); }
        private static string CachedProviderImageSummary(IEnumerable<CachedRemoteImage> images) { return string.Join(";", (images ?? Enumerable.Empty<CachedRemoteImage>()).GroupBy(x => new { Provider = x.ProviderName ?? "(unknown)", x.Type }).Select(x => x.Key.Provider + "/" + x.Key.Type + "=" + x.Count())); }
        private void LogAvailableProviders(string itemKind, BaseItem item)
        {
            var available = providers.GetRemoteImageProviderInfo(item, library.GetLibraryOptions(item)).ToArray();
            if (available.Length == 0) { logger.Warn("No remote image fetchers registered. ItemKind={0}, Name={1}, Id={2}", itemKind, item.Name, item.GetClientId()); return; }
            foreach (var provider in available) logger.Debug("Remote image fetcher available. ItemKind={0}, Name={1}, Id={2}, Fetcher={3}, Supported={4}", itemKind, item.Name, item.GetClientId(), provider.Name, string.Join(",", provider.SupportedImages));
        }
        private string ImageTag(BaseItem item, ImageType type) { return ImageTag(item, type, 0); }
        private string ImageTag(BaseItem item, ImageType type, int index) { var info = item.GetImageInfo(type, index); return info == null ? null : imageProcessor.GetImageCacheTag(item, info); }
        private static string CurrentImageUrl(BaseItem item, ImageType type, string tag) { return CurrentImageUrl(item, type, tag, 0); }
        private static string CurrentImageUrl(BaseItem item, ImageType type, string tag, int index) { return item.HasImage(type, index) ? "/Items/" + item.GetClientId() + "/Images/" + type + (index > 0 ? "/" + index : string.Empty) + "?tag=" + Uri.EscapeDataString(tag ?? string.Empty) + "&quality=90" : null; }
        private static List<ImageResult> DistinctImages(IEnumerable<ImageResult> images) { return images.Where(x => !string.IsNullOrWhiteSpace(x.Url)).GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList(); }
        private void LogProviderCounts(Season season, IEnumerable<ImageResult> images) { foreach (var group in images.GroupBy(x => new { x.Provider, x.Type })) logger.Debug("Fetcher result. Season={0}, Fetcher={1}, Type={2}, Count={3}", season.Name, group.Key.Provider ?? "(unknown)", group.Key.Type, group.Count()); }
        private static string LocalImageUrl(BaseItem item, ImageType type) { return item.HasImage(type, 0) ? "/Items/" + item.GetClientId() + "/Images/" + type : null; }
        // Emby stores the pixel size as written in the file; orientations 5-8 are displayed rotated a quarter turn, and 0 means not yet probed.
        private static bool IsTransposed(ItemImageInfo info) { var orientation = info.Orientation.HasValue ? (int)info.Orientation.Value : 1; return orientation >= 5 && orientation <= 8; }
        private static int? DisplayWidth(ItemImageInfo info) { var value = info == null ? 0 : IsTransposed(info) ? info.Height : info.Width; return value > 0 ? value : (int?)null; }
        private static int? DisplayHeight(ItemImageInfo info) { var value = info == null ? 0 : IsTransposed(info) ? info.Width : info.Height; return value > 0 ? value : (int?)null; }
        private List<ImageResult> LocalImages(BaseItem item, ImageType type) { var result = new List<ImageResult>(); for (var i = 0; i < 20; i++) { var info = item.GetImageInfo(type, i); if (info == null || string.IsNullOrWhiteSpace(info.Path)) continue; var tag = imageProcessor.GetImageCacheTag(item, info); var url = CurrentImageUrl(item, type, tag, i); if (url != null) result.Add(new ImageResult { Url = url, ThumbnailUrl = url, Type = type == ImageType.Primary ? "Poster" : type.ToString(), Provider = "Current", Width = DisplayWidth(info), Height = DisplayHeight(info), Current = true, ImageItemId = item.GetClientId(), Index = i, ImageTag = tag }); } return result; }
        private static List<ImageResult> Map(IEnumerable<RemoteImageInfo> images, ImageType type) { return Map(images, type, type == ImageType.Primary ? "Poster" : type.ToString()); }
        private static List<ImageResult> Map(IEnumerable<RemoteImageInfo> images, ImageType type, string name) { return images.Where(i => i.Type == type).Select(i => new ImageResult { Url = i.Url, ThumbnailUrl = i.ThumbnailUrl ?? i.Url, Type = name, Provider = i.ProviderName, Width = i.Width, Height = i.Height }).ToList(); }
    }

}
