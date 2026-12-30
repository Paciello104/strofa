using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Strofa.Media;

/// <summary>
/// Legge titolo, stato e posizione che un lettore dichiara a Windows, come fa il pannello del volume.
/// Sola lettura: non riceve audio, non comanda il lettore e considera soltanto le app nell'elenco ammesso.
/// </summary>
sealed class WindowsSession(string[] allowed, Action changed) : PlayerReader(allowed, changed, async () => new Players(await Manager.RequestAsync()))
{
    sealed class Players(Manager manager) : IPlayers
    {
        Action? _changed;
        public IEnumerable<IPlayer> Sessions() => manager.GetSessions().Select(s => new Player(s));
        public void Listen(Action changed) { _changed = changed; manager.SessionsChanged += OnChanged; }
        public void Unlisten() { manager.SessionsChanged -= OnChanged; _changed = null; }
        void OnChanged(Manager sender, SessionsChangedEventArgs change) => _changed?.Invoke();
    }

    sealed class Player(Session session) : IPlayer
    {
        Action? _media, _timeline;
        readonly Session _session = session;

        public string App { get; } = session.SourceAppUserModelId;
        public bool Is(IPlayer other) => other is Player player && player._session.Equals(_session);

        public async Task<PlayerMedia?> Media() => await _session.TryGetMediaPropertiesAsync() is { } media
            ? new(media.Title, media.Artist, media.AlbumTitle, async () => media.Thumbnail is { } picture ? await Artwork.Read(picture) : null) : null;

        public PlayerTimeline Timeline()
        {
            var timeline = _session.GetTimelineProperties();
            var info = _session.GetPlaybackInfo();
            return new((timeline.Position - timeline.StartTime).TotalSeconds, (timeline.EndTime - timeline.StartTime).TotalSeconds, timeline.LastUpdatedTime,
                info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, info?.AutoRepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.Track);
        }

        public void Listen(Action media, Action timeline)
        {
            (_media, _timeline) = (media, timeline);
            _session.MediaPropertiesChanged += OnMedia;
            _session.PlaybackInfoChanged += OnPlayback;
            _session.TimelinePropertiesChanged += OnTimeline;
        }

        public void Unlisten()
        {
            _session.MediaPropertiesChanged -= OnMedia;
            _session.PlaybackInfoChanged -= OnPlayback;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }

        void OnMedia(Session sender, object _) => _media?.Invoke();
        void OnPlayback(Session sender, object _) => _timeline?.Invoke();
        void OnTimeline(Session sender, object _) => _timeline?.Invoke();
    }
}