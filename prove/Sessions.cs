using Strofa.Media;
using Strofa.Native;
using Strofa.Scenes;
using Strofa.Sync;
using Windows.Media;

namespace Strofa.Prove;

/// <summary>
/// Un lettore finto pubblica titolo e posizione nelle sessioni di Windows, come farebbe Spotify; il programma le legge.
/// La posizione vera è nota, quindi l'errore si misura. Non dice nulla sulla precisione di Spotify, che va provata a parte.
/// </summary>
static class Sessions
{
    internal sealed class FakePlayer
    {
        readonly SystemMediaTransportControls _controls;
        readonly nint _window;
        double _position, _at = Qpc.Now;
        public bool Playing { get; private set; }
        public double Duration = 180;

        public FakePlayer()
        {
            _window = Win32.CreateWindowExW(0, "Static", "Lettore finto", Win32.WS_POPUP, 0, 0, 10, 10, 0, 0, 0, 0);
            _controls = SystemMediaTransportControlsInterop.GetForWindow(_window);
            _controls.IsEnabled = _controls.IsPlayEnabled = _controls.IsPauseEnabled = true;
        }

        public double Truth(double now) => Playing ? _position + now - _at : _position;

        public void Title(string title, string artist, double duration)
        {
            Duration = duration;
            _controls.DisplayUpdater.Type = MediaPlaybackType.Music;
            _controls.DisplayUpdater.MusicProperties.Title = title;
            _controls.DisplayUpdater.MusicProperties.Artist = artist;
            _controls.DisplayUpdater.Update();
        }

        /// <summary>La copertina che passa a Windows, come PNG.</summary>
        public void Cover(byte[] png)
        {
            if (png.Length == 0) { _controls.DisplayUpdater.Thumbnail = null; return; }
            var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(stream)) { writer.WriteBytes(png); writer.StoreAsync().AsTask().Wait(); writer.DetachStream(); }
            stream.Seek(0);
            _controls.DisplayUpdater.Thumbnail = Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(stream);
        }

        public void Set(double position, bool playing)
        {
            (_position, _at, Playing) = (position, Qpc.Now, playing);
            Publish(0);
            _controls.PlaybackStatus = playing ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
        }

        /// <summary>Cambia solo lo stato, senza pubblicare la posizione: un lettore può farlo.</summary>
        public void SetStatusOnly(bool playing)
        {
            (_position, _at, Playing) = (Truth(Qpc.Now), Qpc.Now, playing);
            _controls.PlaybackStatus = playing ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
        }

        /// <param name="mistake">Imprecisione aggiunta di proposito, in secondi.</param>
        public void Publish(double mistake) => _controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
        {
            StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(Duration), MinSeekTime = TimeSpan.Zero, MaxSeekTime = TimeSpan.FromSeconds(Duration),
            Position = TimeSpan.FromSeconds(Math.Max(0, Truth(Qpc.Now) + mistake)),
        });

        public void Close() { _controls.PlaybackStatus = MediaPlaybackStatus.Closed; _controls.IsEnabled = false; Win32.DestroyWindow(_window); }
    }

    public static int Run()
    {
        var checks = new Checks();
        var fake = new FakePlayer();
        fake.Title("Brano sintetico", "Prove", 180);
        fake.Set(12, true);
        using var session = new WindowsSession(["Prove"], () => { });
        session.Start();
        for (int i = 0; i < 40 && session.Track == null; i++) Thread.Sleep(50);
        checks.That(session.Track is { Title: "Brano sintetico", Artist: "Prove" }, $"brano rilevato: {session.Track?.Title} — {session.Track?.Artist}, {session.Track?.Duration:0} s");
        if (session.Track == null) { Console.WriteLine(session.Problem); return checks.Result(); }

        Follow("aggiornamenti ogni 4 s, precisi", 9, () => { }, 4, 0, 20);
        Follow("aggiornamenti ogni 4 s, imprecisi di ±60 ms", 13, () => { }, 4, .06f, 75);
        Follow("nessun aggiornamento per 8 s", 8, () => { }, 99, 0, 75);
        Follow("pausa", 1.5, () => fake.Set(fake.Truth(Qpc.Now), false), 99, 0, 20);
        Follow("ripresa", 2, () => fake.Set(fake.Truth(Qpc.Now), true), 99, 0, 20);
        Follow("pausa comunicata senza posizione", 3, () => fake.SetStatusOnly(false), 99, 0, 20);
        Follow("ripresa comunicata senza posizione", 2, () => fake.SetStatusOnly(true), 99, 0, 20);
        Follow("salto avanti", 2, () => fake.Set(95, true), 99, 0, 20);
        Follow("salto indietro", 2, () => fake.Set(20, true), 99, 0, 20);

        var before = session.Track.Key;
        Follow("cambio brano, tempi pubblicati 200 ms dopo il titolo", 3, () => { fake.Title("Brano sintetico (Live)", "Prove", 200); Thread.Sleep(200); fake.Set(0, true); }, 99, 0, 20);
        checks.That(session.Track?.Key != before && session.Track!.Title.EndsWith("(Live)"), $"versione live riconosciuta come brano diverso, {session.Track?.Duration:0} s");

        fake.Close();
        for (int i = 0; i < 60 && session.Track != null; i++) Thread.Sleep(50);
        Console.WriteLine($"nota   lettore chiuso: brano {(session.Track == null ? "rimosso" : "ancora elencato da Windows")}, in riproduzione: {session.Playing}");
        return checks.Result();

        void Follow(string name, double seconds, Action action, double every, float mistake, double limit)
        {
            var random = new Rng(3);
            double from = Qpc.Now;
            action();
            double asked = Qpc.Now, nextUpdate = asked + every, aligned = 0, worst = 0, previous = double.MinValue, backwards = 0;
            while (Qpc.Now - asked < seconds)
            {
                double now = Qpc.Now;
                if (now >= nextUpdate) { fake.Publish(random.Range(-mistake, mistake)); nextUpdate += every; }
                double shown = session.PositionAt(now), error = Math.Abs(shown - fake.Truth(now)) * 1000;
                if (aligned == 0) { if (error < limit && session.Playing == fake.Playing) aligned = now; }
                else
                {
                    worst = Math.Max(worst, error);
                    backwards = Math.Max(backwards, previous - shown);
                }
                previous = shown;
                Thread.Sleep(5);
            }
            double delay = aligned == 0 ? double.PositiveInfinity : (aligned - asked) * 1000;
            checks.That(delay < 100 && worst < limit && backwards < .001, $"{name}: allineato in {delay:0} ms, errore massimo {worst:0.0} ms, passi indietro {backwards * 1000:0} ms");
        }
    }
}
