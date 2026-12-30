using Strofa.Sync;

namespace Strofa.Media;

/// <summary>Titolo, artista e album come li dichiara un lettore, e il modo di leggerne la copertina.</summary>
sealed record PlayerMedia(string Title, string Artist, string Album, Func<Task<PixelImage?>> Cover);

/// <param name="Stamp">Quando il lettore ha comunicato la posizione.</param>
/// <param name="Repeats">Vero se il lettore dichiara di ripetere il brano.</param>
readonly record struct PlayerTimeline(double Position, double Duration, DateTimeOffset Stamp, bool Playing, bool Repeats = false);

/// <summary>La sessione di un lettore. Le prove ne usano una finta, che risponde quando vogliono loro.</summary>
interface IPlayer
{
    string App { get; }
    Task<PlayerMedia?> Media();
    PlayerTimeline Timeline();
    void Listen(Action media, Action timeline);
    void Unlisten();
    /// <summary>Vero se è proprio la stessa sessione: lo stesso programma, riavviato, ne ha un'altra.</summary>
    bool Is(IPlayer other);
}

/// <summary>Le sessioni aperte in questo momento.</summary>
interface IPlayers
{
    IEnumerable<IPlayer> Sessions();
    void Listen(Action changed);
    void Unlisten();
}

/// <summary>
/// Segue titolo, stato e posizione di un lettore ammesso. Le risposte arrivano da altri thread, anche tardi e in disordine:
/// ognuna vale solo se è dell'ultima lettura cominciata, sulla sessione ancora in uso.
/// </summary>
class PlayerReader(string[] allowed, Action changed, Func<Task<IPlayers>> open) : IPlaybackSource, IDisposable
{
    const double SameLength = 1;                          // sotto un secondo di differenza la durata è la stessa, arrotondata diversamente
    const double LateLength = 1.2;                        // quanto si aspetta la durata di un brano nuovo prima di farne a meno
    const double Doubt = .6;                              // stesso titolo con un'altra durata: quanto si aspetta il titolo nuovo prima di crederci
    const double Sure = 1;                                // il brano sembra ricominciato: quanto si aspetta un titolo nuovo prima di crederci

    readonly Lock _gate = new();
    readonly PlaybackClock _clock = new();
    IPlayers? _players;
    IPlayer? _player;
    int _turn, _looks, _asked, _applied;                  // numeri d'ordine: letture del titolo, ricerche della sessione, letture della posizione
    DateTimeOffset _since = DateTimeOffset.MinValue, _stamp;
    double _titleAt, _otherLength, _otherAt;
    bool _settling, _untitled, _closed;                   // si attende la prima posizione del brano; sessione che non ha ancora dato un titolo
    int _restarts;                                        // numero d'ordine dei brani che sembrano ricominciati; se cambia, l'ultimo non conta più
    (Track Track, double Position, double At, bool Playing)? _gone;    // che cosa suonava quando la sessione è sparita

    public Track? Track { get; private set; }
    public int Listening { get; private set; }
    public bool Playing { get { lock (_gate) return _clock.Playing; } }
    public string? Problem { get; private set; }
    /// <summary>Copertina che il lettore consegna a Windows insieme al titolo. Resta in memoria: non viene scaricata né salvata.</summary>
    public PixelImage? Cover { get; private set; }
    /// <summary>Il nome che il lettore ha per Windows.</summary>
    public string? App => _player?.App;
    /// <summary>Cambia a ogni nuova copertina.</summary>
    public int CoverCount { get; private set; }
    /// <summary>Vero se <see cref="Cover"/> è quella di <see cref="Track"/>, e non ancora quella del brano di prima.</summary>
    public bool CoverReady { get; private set; }
    /// <summary>Vero se del brano appena cominciato manca ancora la durata, che fa parte della sua identità e di solito arriva subito dopo il titolo.</summary>
    public bool Waiting { get { lock (_gate) return Track is { Duration: < 1 } && Qpc.Now - _titleAt < LateLength; } }

    // Dati per la diagnostica: servono a giudicare quanto è affidabile il lettore.
    public int Updates { get; private set; }
    public double LastUpdate { get; private set; }
    public double LastError { get { lock (_gate) return _clock.LastError; } }
    public int Seeks { get { lock (_gate) return _clock.Seeks; } }

    public double PositionAt(double now) { lock (_gate) return _clock.PositionAt(now); }

    // ------------------------------------------------------------ quale lettore

    public async void Start()
    {
        try
        {
            var players = await open();
            lock (_gate)
            {
                if (_closed) return;                      // spento mentre Windows rispondeva
                _players = players;
                players.Listen(Attach);
            }
            Attach();
        }
        catch (Exception error) { Fail("Windows non espone le sessioni multimediali: " + error.Message); }
    }

    void Attach()
    {
        int look = Interlocked.Increment(ref _looks);
        IPlayer? found;
        try
        {
            IPlayer? current;
            lock (_gate) current = _player;
            var open = _players!.Sessions().Where(p => allowed.Any(a => p.App.Contains(a, StringComparison.OrdinalIgnoreCase))).ToArray();
            found = (current == null ? null : Array.Find(open, p => p.Is(current))) ?? open.FirstOrDefault();
        }
        catch (Exception error) { Fail("Lettura delle sessioni non riuscita: " + error.Message); return; }

        lock (_gate)
        {
            if (_closed || look != _looks || (found == null ? _player == null : _player != null && found.Is(_player))) return;
            // Lo stesso programma con una sessione nuova può essere ancora sullo stesso brano: si resta lì finché non dice altro.
            bool same = found != null && found.App == _player?.App;
            _player?.Unlisten();
            (_player, _untitled) = (found, true);
            _turn++;
            if (!same) Clear();
            found?.Listen(() => ReadMedia(found), () => ReadTimeline(found));
        }
        if (found != null) ReadMedia(found);
        changed();
    }

    void Clear()
    {
        if (Track is { } track) _gone = (track, _clock.PositionAt(Qpc.Now), Qpc.Now, _clock.Playing);
        (Track, Cover, CoverReady) = (null, null, false);
        CoverCount++;
        _clock.Reset();
        (_since, _stamp) = (DateTimeOffset.MinValue, default);
    }

    // ------------------------------------------------------------ che cosa suona

    async void ReadMedia(IPlayer player)
    {
        int turn;
        lock (_gate) { if (player != _player) return; turn = ++_turn; }
        try
        {
            var media = await player.Media();
            var timeline = player.Timeline();
            double again;
            lock (_gate)
            {
                if (turn != _turn) return;
                Problem = null;
                if (string.IsNullOrWhiteSpace(media?.Title)) { if (!_untitled) return; Clear(); again = -1; }
                else { _untitled = false; again = Follow(media, timeline); }
            }
            if (again < 0) { changed(); return; }
            if (again > 0) _ = Task.Delay(TimeSpan.FromSeconds(again)).ContinueWith(_ => ReadMedia(player), TaskScheduler.Default);
            ReadTimeline(player);

            var image = await media!.Cover();
            lock (_gate)
            {
                if (turn != _turn) return;
                CoverReady = true;
                if (image == null ? Cover != null : Cover == null || !Cover.Bgra.AsSpan().SequenceEqual(image.Bgra)) { Cover = image; CoverCount++; }
            }
            changed();
        }
        catch (Exception error) { lock (_gate) if (turn != _turn) return; Fail("Lettura del brano non riuscita: " + error.Message); }
    }

    /// <summary>
    /// Titolo e tempi arrivano separati. Decide se è un brano nuovo, lo stesso di prima, o lo stesso di cui si è saputa ora la durata.
    /// </summary>
    /// <returns>Tra quanti secondi rileggere, zero se non serve.</returns>
    double Follow(PlayerMedia media, PlayerTimeline timeline)
    {
        double now = Qpc.Now, length = timeline.Duration;
        if (Track is not { } known || known.Title != media.Title || known.Artist != media.Artist || known.Album != media.Album)
        {
            if (Track is { } last)
            {
                // I tempi sono del brano nuovo se sono recenti quanto il titolo, oppure se danno già una durata diversa da quella di prima.
                var since = DateTimeOffset.UtcNow.AddMilliseconds(-300);
                bool longer = last.Duration >= 1 && length >= 1 && Math.Abs(length - last.Duration) >= SameLength;
                // Recenti ma del brano di prima: gli stessi già letti per lui, oppure proseguono esattamente da dov'era.
                double at = timeline.Position + (timeline.Playing ? Math.Max(0, (DateTimeOffset.UtcNow - timeline.Stamp).TotalSeconds) : 0);
                if (!longer && timeline.Position > 1 && (timeline.Stamp == _stamp || Math.Abs(at - _clock.PositionAt(now)) < .5) && timeline.Stamp >= since) since = timeline.Stamp.AddTicks(1);
                bool arrived = timeline.Stamp >= since || longer;
                _since = arrived && timeline.Stamp < since ? timeline.Stamp : since;
                if (!arrived) length = 0;
                // Finché non c'è una posizione del brano nuovo, si parte da zero.
                _clock.Report(0, now, _clock.Playing, now, settle: true);
            }
            if (!Back(media, timeline, now)) Listening++;
            _restarts++;
            (_settling, _stamp, _titleAt, _otherLength, CoverReady) = (true, default, now, 0, false);
            Track = new(Track.ExternalKey(media.Title, media.Artist, media.Album, length), media.Title, media.Artist, length, Album: media.Album);
            return length < 1 ? LateLength : 0;
        }
        if (length < 1 || Math.Abs(length - known.Duration) < SameLength) { _otherLength = 0; return 0; }
        if (known.Duration < 1)
        {
            // La durata di una lettura vecchia può essere quella del brano di prima: le si crede solo se non ne arriva una più recente.
            if (timeline.Stamp < _since && now - _titleAt < LateLength - .05) return LateLength - (now - _titleAt);
            Lengthen(length);
            return 0;
        }
        // Stesso titolo, altra durata: di solito sono i tempi del brano dopo, arrivati prima del suo titolo.
        if (Math.Abs(length - _otherLength) >= SameLength) { (_otherLength, _otherAt) = (length, now); return Doubt; }
        if (now - _otherAt >= Doubt - .1) { Lengthen(length); _otherLength = 0; }
        return 0;
    }

    /// <summary>
    /// Vero se è il brano che suonava quando il lettore è sparito, ed è ancora dov'era: la sessione si è solo interrotta, l'ascolto è lo stesso.
    /// </summary>
    bool Back(PlayerMedia media, PlayerTimeline timeline, double now)
    {
        if (_gone is not { } gone) return false;
        _gone = null;
        if ((gone.Track.Title, gone.Track.Artist, gone.Track.Album) != (media.Title, media.Artist, media.Album)) return false;
        const double Slack = 5;
        double at = timeline.Position + (timeline.Playing ? Math.Max(0, (DateTimeOffset.UtcNow - timeline.Stamp).TotalSeconds) : 0);
        return at > Slack && at >= gone.Position - Slack && at <= gone.Position + (gone.Playing ? now - gone.At : 0) + Slack;
    }

    /// <summary>
    /// Vero se il brano è arrivato in fondo ed è ricominciato. Chi torna all'inizio da un altro punto si sposta soltanto. Con la ripetizione accesa
    /// si guarda un po' più indietro, perché alcuni lettori sfumano la fine nell'inizio.
    /// </summary>
    /// <param name="before">Dov'era il brano un attimo prima, secondo l'orologio.</param>
    /// <param name="after">Dove dice di essere adesso.</param>
    internal static bool Restarted(double before, double after, double duration, bool repeats) =>
        duration >= 5 && before >= duration - Math.Min(repeats ? 12 : 3, duration * .1) && after <= 2 + Math.Max(0, before - duration) && after < duration * .5;

    /// <summary>Il brano dopo può annunciarsi con la posizione prima che con il titolo: è un nuovo ascolto solo se il titolo non cambia.</summary>
    async void Restart(Track track)
    {
        int turn = ++_restarts;
        await Task.Delay(TimeSpan.FromSeconds(Sure));
        lock (_gate)
        {
            if (_closed || turn != _restarts || Track is not { } now || (now.Title, now.Artist, now.Album) != (track.Title, track.Artist, track.Album)) return;
            Listening++;
        }
        changed();
    }

    /// <summary>Di questo brano si è saputa la durata. L'ascolto è lo stesso: la posizione non si tocca.</summary>
    void Lengthen(double length) => Track = Track! with { Key = Track.ExternalKey(Track.Title, Track.Artist, Track.Album, length), Duration = length };

    // ------------------------------------------------------------ a che punto è

    void ReadTimeline(IPlayer player)
    {
        try
        {
            int asked = Interlocked.Increment(ref _asked);
            lock (_gate) if (player != _player) return;
            var timeline = player.Timeline();
            double now = Qpc.Now, age = (DateTimeOffset.UtcNow - timeline.Stamp).TotalSeconds;
            bool ask = false;
            lock (_gate)
            {
                if (player != _player || asked < _applied) return;       // una lettura cominciata dopo è già stata usata
                _applied = asked;
                // Posizione del brano precedente, oppure già usata: di nuovo c'è solo lo stato. Riusarla alla ripresa conterebbe anche la pausa.
                bool stale = timeline.Stamp < _since || timeline.Stamp == _stamp && age > 0.05;
                if (!stale && !_settling && Track is { } playing)
                {
                    double before = _clock.PositionAt(now), after = timeline.Position + (timeline.Playing ? Math.Max(0, age) : 0);
                    // A brano fermo chi torna all'inizio si sta solo spostando.
                    if ((_clock.Playing || timeline.Playing) && Math.Abs(timeline.Duration - playing.Duration) < SameLength && Restarted(before, after, playing.Duration, timeline.Repeats)) Restart(playing);
                    // Subito dopo è andato altrove: anche il ritorno all'inizio era uno spostamento.
                    else if (Math.Abs(after - before) > 2) _restarts++;
                }
                if (stale) _clock.SetPlaying(timeline.Playing, now);
                else _clock.Report(timeline.Position, now - Math.Max(0, age), timeline.Playing, now, _settling);
                _settling &= stale;

                if (timeline.Stamp != _stamp) { _stamp = timeline.Stamp; Updates++; LastUpdate = now; }

                if (!stale && Track is { } t && timeline.Duration > 1 && Math.Abs(t.Duration - timeline.Duration) >= SameLength)
                {
                    if (t.Duration < 1) Lengthen(timeline.Duration);
                    else ask = Math.Abs(timeline.Duration - _otherLength) >= SameLength;
                }
            }
            if (ask) Task.Run(() => ReadMedia(player));
            changed();
        }
        catch (Exception error) { Fail("Lettura della posizione non riuscita: " + error.Message); }
    }

    void Fail(string problem) { lock (_gate) { if (_closed) return; Problem = problem; } changed(); }

    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            _turn++;
            _players?.Unlisten();
            _player?.Unlisten();
            _player = null;
            Clear();
        }
    }
}