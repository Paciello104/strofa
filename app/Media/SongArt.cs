using Strofa.Native;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Media;

/// <summary>
/// Le immagini di un brano sulla scheda video: la copertina e ciò che sta dietro al testo, foto o video.
/// Arrivano dall'utente, dal file audio o dal lettore, che le consegna a Windows insieme al titolo. Della copertina si tengono tre versioni:
/// una piccola, da cui vengono i colori e che non cambia più; quella originale, la più grande che si trova; quella sullo schermo, ricavata dall'originale.
/// </summary>
sealed class SongArt(App app) : IDisposable
{
    /// <summary>Un'immagine in uso: da dove viene, la sua versione piccola e quella sulla scheda video.</summary>
    sealed class Slot
    {
        public string? From; public bool Ready; public PixelImage? Image; public Task Work = Task.CompletedTask;
        public Texture? Texture;                          // ciò che si vede
        public Texture? Before, After;                    // mentre si passa da un'immagine a un'altra
        public double Since;

        public void Settle() { Before?.Dispose(); After?.Dispose(); (Before, After) = (null, null); }
        public void Drop() { Settle(); Texture?.Dispose(); Texture = null; }
    }

    const string FromPlayer = "lettore", Nowhere = "";
    /// <summary>Quanto dura il passaggio da un'immagine all'altra.</summary>
    const double Passing = .8;

    readonly Slot _cover = new(), _photo = new();
    SongSession? _song;
    VideoWall? _video;
    int _count;
    CancellationTokenSource? _seeking;
    bool _sought, _seen;

    /// <summary>La versione piccola della copertina.</summary>
    public PixelImage? Image => _cover.Image;
    /// <summary>Dov'è conservata la versione a piena risoluzione. Nullo se non c'è, o se è solo dentro un file audio.</summary>
    public string? File { get; private set; }
    /// <summary>Vero se <see cref="Image"/> è quella del brano in corso, o se si sa che non ne ha. Falso mentre si aspetta: intanto resta quella di prima.</summary>
    public bool Settled => _song != null && _cover is { Ready: true, From: not null and not Nowhere };
    /// <summary>Vero se di questo brano si conosce la copertina, o si sa che non ne ha.</summary>
    public bool Shows(SongSession song) => _song == song && Settled;
    public Texture? Cover => _cover.Texture;
    /// <summary>Ciò che l'utente ha scelto come sfondo. Nullo: si usa la copertina.</summary>
    public Texture? Back => _video != null ? _video.Image : _photo.Texture;
    public VideoWall? Video => _video;
    /// <summary>Vero mentre un'immagine lascia il posto a un'altra: anche a brano fermo si ridisegna.</summary>
    public bool Turning => _cover.After != null || _photo.After != null;

    /// <summary>Carica ciò che il brano chiede adesso. Si chiama a ogni giro del ciclo: se non è cambiato nulla, sono pochi confronti.</summary>
    /// <param name="player">Il lettore esterno da cui arriva il brano, se arriva da lì.</param>
    public void Follow(SongSession? song, PlayerReader? player)
    {
        // Con il solo testo sullo schermo restano i colori, che vengono dalla versione piccola: le immagini sulla scheda video tornano quando c'è dove vederle.
        if (app.ShowsArt != _seen) { _seen = !_seen; if (_seen) Restore(); else { _cover.Drop(); _photo.Drop(); app.Gpu.Flush(); } }
        // Se un brano ne segue un altro, la vecchia copertina resta finché arriva la nuova: niente lampo tra i due.
        if (song != _song) { (_song, _cover.From) = (song, null); Forget(); }
        string? chosen = song?.Profile.CoverPath, audio = song?.Track.Path, back = song?.Show.Base.Picture;
        if (chosen != null) Load(_cover, chosen, () => Artwork.Load(chosen), true);
        else if (audio != null) Load(_cover, audio, () => Artwork.Cover(audio), false);
        else if (song != null && player != null) { if (player.CoverReady && (_cover.From != FromPlayer || _count != player.CoverCount)) { _count = player.CoverCount; Put(_cover, FromPlayer, player.Cover); } }
        else if (_cover.From != Nowhere) Put(_cover, Nowhere, null);
        // In una finestra piccola e trasparente la miniatura del lettore basta: la versione grande si cerca solo se c'è dove vederla.
        if (chosen == null && !_sought && Settled && app.ShowsGrounds) Seek(song!.Track, _cover.Image);

        // Foto e video si aprono solo se uno sfondo li mostra e una finestra ha lo sfondo: anche fermi, occuperebbero memoria.
        bool film = VideoWall.Plays(back), seen = back != null && app.ShowsGrounds && song!.Show.Uses(Params.BackImage);
        string? video = film && seen ? back : null;
        if (_video?.File != video)
        {
            // Il brano è finito ma sul desktop la sua scena resta: il video continua lì.
            if (_video != null && !app.Wallpaper.Adopt(_video)) _video.Dispose();
            _video = video == null ? null : new VideoWall(video, app.Wake, text => app.Post(() => app.Notify(text)));
            app.Refresh();
        }
        if (back != null && !film && (seen || _photo.From == back)) Load(_photo, back, () => Artwork.Load(back, Artwork.PhotoSide), true);
        else if (_photo.From != null) Put(_photo, null, null);
    }

    /// <summary>Porta avanti il video, se c'è, finché in uno di questi istanti si vede. Un istante che nessuno guarda è <see cref="double.NaN"/>.</summary>
    public void Update(double first, double second = double.NaN)
    {
        if (_video == null) return;
        _video.Update(app.Gpu, Seen(first) || Seen(second));
        bool Seen(double time) => !double.IsNaN(time) && _song?.Show.Shows(Params.BackImage, time) == true;
    }

    /// <summary>Porta avanti il passaggio tra un'immagine e l'altra.</summary>
    public void Pass(double now)
    {
        foreach (var slot in new[] { _cover, _photo })
        {
            if (slot.After == null) continue;
            float done = (float)Math.Clamp((now - slot.Since) / Passing, 0, 1);
            Refiner.Mix(app.Gpu, slot.Before!, slot.After, slot.Texture!, done * done * (3 - 2 * done));
            if (done >= 1) slot.Settle();
        }
    }

    void Load(Slot slot, string from, Func<Task<PixelImage?>> read, bool chosen)
    {
        if (slot.From == from) return;
        (slot.From, slot.Ready) = (from, false);
        if (slot == _cover) Forget();
        // Una alla volta: cambiando brano in fretta, le immagini già superate non si leggono nemmeno.
        slot.Work = slot.Work.ContinueWith(_ =>
        {
            if (Volatile.Read(ref slot.From) != from) return;
            var image = read().Result;
            var kept = image == null ? null : Artwork.Kept(image);
            app.Post(() =>
            {
                if (slot.From != from) return;           // intanto è cambiato il brano o la scelta
                if (image == null && chosen) app.Notify("Immagine non leggibile: " + Path.GetFileName(from));
                Put(slot, from, kept, image);
                if (slot == _cover && chosen && image != null) File = from;
            });
        }, TaskScheduler.Default);
    }

    /// <param name="full">La stessa immagine a piena risoluzione, se è un'altra. Non resta in memoria.</param>
    void Put(Slot slot, string? from, PixelImage? image, PixelImage? full = null)
    {
        (slot.From, slot.Image, slot.Ready) = (from, image, true);
        Show(slot, full ?? image);
        if (slot == _cover) { Forget(); _song?.SetCover(image); app.Reconsider(); }
        app.Refresh();
    }

    /// <summary>Mette in scena un'immagine. Prende il posto di quella di prima passandoci, se hanno la stessa forma.</summary>
    void Show(Slot slot, PixelImage? image)
    {
        if (image == null || !_seen) { slot.Drop(); return; }
        var next = Refiner.Prepare(app.Gpu, image);
        if (slot.Texture is not { } now || Math.Abs((double)now.Width / now.Height * next.Height / next.Width - 1) > .02) { slot.Drop(); slot.Texture = next; return; }
        slot.Settle();
        (slot.Before, slot.After, slot.Texture, slot.Since) = (now, next, app.Gpu.CreateTexture(next.Width, next.Height, Format.Deep, mips: true), Qpc.Now);
        Refiner.Mix(app.Gpu, now, next, slot.Texture, 0);
    }

    // ------------------------------------------------------------ la versione grande

    /// <summary>Riprova a cercare la versione grande, se manca ancora.</summary>
    public void Again() { if (File == null) Forget(); }

    void Forget() { _seeking?.Cancel(); (_seeking, _sought, File) = (null, false, null); }

    /// <summary>Cerca la stessa copertina a piena risoluzione. Quando arriva sostituisce la miniatura senza stacchi; i colori del brano restano quelli.</summary>
    void Seek(Track track, PixelImage? given)
    {
        var seeking = _seeking = new CancellationTokenSource();
        _sought = true;
        bool whole = app.Settings.Quality is QualityProfile.High or QualityProfile.Ultra or QualityProfile.Custom or QualityProfile.Auto && Displays.All.Exists(d => d.Area.Width > 2000);
        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var found in app.Covers.Improve(track, given, whole, seeking.Token))
                    app.Post(() =>
                    {
                        if (seeking.IsCancellationRequested) return;
                        File = found.File;
                        // Un brano di cui il lettore non dà la copertina prende da questa anche i colori.
                        if (_cover.Image == null) { _cover.Image = Artwork.Kept(found.Image); _song?.SetCover(_cover.Image); app.Reconsider(); }
                        Show(_cover, found.Image);
                        app.Refresh();
                    });
            }
            // Senza rete resta la miniatura, che si vede già; si riprova al prossimo ascolto.
            catch (Exception error) when (error is OperationCanceledException or IOException or NativeException or System.Text.Json.JsonException) { }
        });
    }

    /// <summary>Libera ciò che sta sulla vecchia scheda video; <see cref="Restore"/> lo ricrea sulla nuova.</summary>
    public void Release()
    {
        _cover.Drop(); _photo.Drop();
        _video?.Dispose();
        _video = null;
    }

    /// <summary>Subito le versioni piccole; quelle a piena risoluzione si rileggono da dove sono.</summary>
    public void Restore()
    {
        foreach (var slot in new[] { _cover, _photo }) if (slot.Image != null) { Show(slot, slot.Image); slot.From = null; }
        Forget();
    }

    public void Dispose() { Forget(); Release(); }
}
