using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Render;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;

namespace Strofa.Media;

/// <summary>
/// Un video dell'utente come sfondo: muto e in ripetizione. Lo decodifica Windows, di solito con il circuito video della scheda,
/// e ogni fotogramma arriva già in una texture: il programma non tocca mai i punti dell'immagine.
/// </summary>
sealed unsafe class VideoWall : IDisposable
{
    public const string Filter = "*.mp4;*.m4v;*.mov;*.webm;*.mkv;*.avi;*.wmv";
    public static bool Plays(string? path) => path != null && Path.GetExtension(path) is { Length: > 1 } extension && Filter.Contains("*" + extension.ToLowerInvariant());

    [DllImport("d3d11.dll")] static extern int CreateDirect3D11SurfaceFromDXGISurface(void* dxgi, void** surface);

    readonly MediaPlayer _player;
    readonly Action _changed;
    // Scritti dai thread di Windows, letti dal ciclo principale.
    volatile bool _open, _fresh, _closed;
    bool _running;
    Texture? _draft, _image;                              // il fotogramma appena copiato, e la sua copia con le riduzioni
    IDirect3DSurface? _surface;

    public string File { get; }
    /// <summary>Ultimo fotogramma, nullo finché il video non è pronto.</summary>
    public Texture? Image => _image;
    public int Frames { get; private set; }

    public VideoWall(string file, Action changed, Action<string> failed)
    {
        (File, _changed) = (file, changed);
        _player = new MediaPlayer { IsVideoFrameServerEnabled = true, IsMuted = true, IsLoopingEnabled = true, AutoPlay = false };
        _player.CommandManager.IsEnabled = false;         // altrimenti Windows lo elencherebbe tra i lettori, e risponderebbe ai tasti multimediali
        _player.MediaOpened += (_, _) => { _open = true; _changed(); };
        _player.VideoFrameAvailable += (_, _) => { _fresh = true; _changed(); };
        _player.MediaFailed += (_, error) => failed("Video non riproducibile: " + Path.GetFileName(file) + (error.Error == MediaPlayerError.SourceNotSupported ? ". Windows non ha il suo formato" : ""));
        Task.Run(() =>
        {
            try
            {
                var source = MediaSource.CreateFromStorageFile(StorageFile.GetFileFromPathAsync(Path.GetFullPath(file)).AsTask().Result);   // Windows accetta solo percorsi interi, con le barre rovesciate
                if (!_closed) _player.Source = source;
            }
            catch (Exception) { failed("Video non leggibile: " + Path.GetFileName(file)); }
        });
    }

    /// <summary>Copia il fotogramma nuovo, se c'è, e fa scorrere il video solo mentre qualcuno lo guarda.</summary>
    public void Update(Gpu gpu, bool running)
    {
        if (!_open) return;
        if (_draft == null)
        {
            var session = _player.PlaybackSession;
            double w = session.NaturalVideoWidth, h = session.NaturalVideoHeight, scale = Math.Min(1, Artwork.VideoSide / Math.Max(w, h));
            if (w < 1 || h < 1) return;                  // un file con il solo audio
            _draft = gpu.CreateTexture((int)(w * scale), (int)(h * scale), Format.Bgra8);
            void* dxgi = ComApi.Query(_draft.Resource, new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec")), surface;
            int code = CreateDirect3D11SurfaceFromDXGISurface(dxgi, &surface);
            ComApi.Release(ref dxgi);
            ComApi.Check(code, "Superficie del video");
            _surface = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi((nint)surface);
            ComApi.Release(ref surface);
            _fresh = true;
        }
        if (running != _running) { _running = running; if (running) _player.Play(); else _player.Pause(); }
        if (!_fresh) return;
        _fresh = false;
        _player.CopyFrameToVideoSurface(_surface);
        _image ??= gpu.CreateTexture(_draft.Width, _draft.Height, Format.Bgra8, mips: true);
        gpu.CopyTo(_draft, _image);
        Frames++;
    }

    public void Dispose()
    {
        _closed = true;
        _player.Dispose();
        _surface?.Dispose();
        _draft?.Dispose();
        _image?.Dispose();
        (_draft, _image) = (null, null);
    }
}
