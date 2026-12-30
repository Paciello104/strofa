using Strofa.Lyrics;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Media;

/// <summary>
/// Lettore interno per i file dell'utente. La posizione arriva dal clock del dispositivo audio,
/// quindi il testo segue ciò che si sente e non ciò che è stato decodificato.
/// </summary>
sealed unsafe class AudioPlayer : IPlaybackSource, IDisposable
{
    readonly Lock _gate = new();              // protegge dispositivo, file e posizione di partenza
    readonly AutoResetEvent _wake = new(false);   // comandi e richieste di campioni svegliano lo stesso thread
    readonly Action _changed;
    readonly Thread _thread;

    Wasapi? _device;
    AudioFile? _file;
    double _origin;                           // posizione nel brano quando il clock del dispositivo segna zero
    double _held;                             // posizione mostrata in pausa
    double? _seek;
    bool _wanted, _started, _drained, _quit;

    public Track? Track { get; private set; }
    public int Listening { get; private set; }
    public bool Playing { get; private set; }
    public string? Problem { get; private set; }
    /// <summary>Quante volte si è svegliato il thread dell'audio: le prove controllano che in pausa dorma.</summary>
    internal int Wakes { get; private set; }
    /// <summary>Solo per le prove: il brano scorre davvero, con il clock dell'uscita audio, ma non si sente.</summary>
    internal bool Silent { get; set; }

    /// <param name="changed">Avvisa il ciclo principale, da un altro thread, che lo stato è cambiato.</param>
    public AudioPlayer(Action changed)
    {
        _changed = changed;
        _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Audio" };
        _thread.Start();
    }

    public void Open(string path)
    {
        var (print, old) = AudioFile.Fingerprint(path);
        var name = Path.GetFileNameWithoutExtension(path);
        var (artist, title) = name.Split(" - ", 2) is [var a, var t] ? (a.Trim(), t.Trim()) : ("", name);
        var tags = Artwork.Tags(path);
        if (tags.Title.Length > 0) (title, artist) = (tags.Title, tags.Artist.Length > 0 ? tags.Artist : artist);
        var lyrics = LyricFile.Extensions.Select(e => Path.ChangeExtension(path, e)).FirstOrDefault(File.Exists);
        var file = new AudioFile(path);                   // per ultimo: se qualcosa prima non riesce, non resta aperto nulla
        var track = new Track(print, title, artist, file.Duration, lyrics, tags.Album, path, old);
        lock (_gate)
        {
            CloseDevice();
            _file?.Dispose();
            _file = file;
            Track = track;
            _held = 0; _seek = 0; _wanted = true; Problem = null;
            Listening++;
        }
        _wake.Set();
    }

    public void Close()
    {
        lock (_gate)
        {
            CloseDevice();
            _file?.Dispose();
            _file = null; Track = null; _wanted = Playing = false; _held = 0; _seek = null;
        }
        _changed();
    }

    public void SetPlaying(bool playing)
    {
        lock (_gate)
        {
            if (_file == null) return;
            if (playing && _held >= _file.Duration - 0.05 && _seek == null) { _seek = 0; Listening++; }   // dopo la fine si riparte dall'inizio: è un altro ascolto
            _wanted = playing;
        }
        _wake.Set();
    }

    public void Seek(double position)
    {
        lock (_gate)
        {
            if (_file == null) return;
            _seek = Math.Clamp(position, 0, Math.Max(0, _file.Duration - 0.1));
        }
        _wake.Set();
    }

    public double PositionAt(double now)
    {
        lock (_gate)
        {
            if (_seek is { } target) return target;
            if (!Playing || _device == null) return _held;
            var (position, at) = _device.Clock();
            return _origin + position + Math.Clamp(now - at, -0.5, 0.5);
        }
    }

    void Run()
    {
        while (!_quit)
        {
            _wake.WaitOne(Playing ? 200 : Timeout.Infinite);
            Wakes++;
            bool before = Playing, sought;
            lock (_gate)
            {
                sought = _seek != null;
                try { Step(); Problem = null; }
                catch (NativeException error)
                {
                    // Cuffie scollegate o uscita cambiata: si riapre il dispositivo predefinito dallo stesso punto.
                    _seek ??= _held;
                    CloseDevice();
                    if (Problem == null) _wake.Set(); else _wanted = false;
                    Problem = error.Message;
                }
            }
            if (before != Playing || sought) _changed();
        }
    }

    void Step()
    {
        if (_file == null) { Playing = false; return; }

        if (_seek is { } target)
        {
            if (_started) { _device!.Stop(); _started = false; }
            _device?.Reset();
            _file.Seek(target);
            _origin = _held = target;
            _drained = false;
            _seek = null;
        }
        if (_wanted)
        {
            _device ??= new Wasapi(_file.Channels, _file.Rate, _wake);
            Fill();
            if (!_started) { _device.Start(); _started = true; }
            Playing = true;
            _held = _origin + _device.Clock().Position;
            if (_drained && _device.Padding == 0) { _wanted = false; _held = _file.Duration; CloseDevice(); }
        }
        else if (_started)
        {
            // L'uscita si chiude: anche ferma, Windows continuerebbe a svegliare questo thread cento volte al secondo.
            // Alla ripresa si riapre dal punto in cui ci si era fermati.
            _held = _origin + _device!.Clock().Position;
            CloseDevice();
            _seek = _held;
        }
        // Pausa e salto arrivati insieme: l'uscita è già ferma nel punto nuovo, ma va chiusa lo stesso, altrimenti il brano risulterebbe in corso pur stando fermo.
        else CloseDevice();
    }

    void Fill()
    {
        int free = _device!.BufferFrames - _device.Padding;
        while (free > 0 && !_drained)
        {
            if (_file!.Frames == 0 && !_file.Next()) { _drained = true; break; }
            int frames = Math.Min(free, _file.Frames);
            if (frames == 0) continue;
            long bytes = (long)frames * _file.Channels * sizeof(float);
            var target = _device.GetRenderBuffer(frames);
            if (Silent) new Span<byte>(target, (int)bytes).Clear(); else Buffer.MemoryCopy(_file.Data, target, bytes, bytes);
            _device.ReleaseRenderBuffer(frames);
            _file.Consume(frames);
            free -= frames;
        }
    }

    void CloseDevice()
    {
        _device?.Dispose();
        _device = null;
        _started = Playing = false;
    }

    public void Dispose()
    {
        _quit = true;
        _wake.Set();
        _thread.Join(1000);
        lock (_gate) { CloseDevice(); _file?.Dispose(); _file = null; }
        _wake.Dispose();
    }
}
