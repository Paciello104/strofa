using Strofa.Lyrics;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Il programma vero, con tutte le uscite accese insieme su un desktop separato: di ogni fotogramma si legge quale istante del testo mostra e quando lo si è disegnato.</summary>
static unsafe partial class Pacing
{
    const double Delivered = .013;

    public static int Modes(string audio) => Walls.Apart((checks, _, desktop, _) =>
    {
        var due = typeof(App).GetMethod("Unseen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);        // non c'era prima della 0.16.0
        foreach (int rate in new[] { 30, 60, 120, 144 })
        {
            using var rig = new Walls.Rig("tempi" + rate, more: s => { (s.Quality, s.FrameRate, s.OverlayPace) = (QualityProfile.Custom, rate, OverlayPace.Full); s.Wallpaper.FrameRate = Math.Min(60, rate); }, desktop: desktop);
            rig.Screens[0] = Walls.Fake("uno", 0, 0, 1280, 720, true, rate); Displays.Forget();
            var app = rig.App;
            string song = Path.Combine(rig.Folder, "veloce.wav"); File.Copy(audio, song); File.WriteAllText(Path.ChangeExtension(song, ".lrc"), Lrc.Write(Sheet(Tunes[0])));
            if (!app.OpenAudio(song)) { checks.That(false, "Il brano di prova si apre"); return; }
            app.SetVisible(OutputKind.Visualizer, true); app.SetVisible(OutputKind.Overlay, true); rig.On();
            app.Player.SetPlaying(true); rig.Turn(.8);
            SceneRenderer? Of(string mode) => mode == "Wallpaper" ? rig.Wall.Renderer : app.Find(mode == "Overlay" ? OutputKind.Overlay : OutputKind.Visualizer)?.Renderer;
            var modes = new[] { "Visualizzatore", "Overlay", "Wallpaper" }; var seen = modes.ToDictionary(m => m, _ => new List<(double Lead, double At)>());
            double since = 0;
            // Come il ciclo del programma: si sveglia puntuale, non ogni quindici millesimi come farebbe la prova da sola.
            void Go(double seconds)
            {
                Win32.Message message;
                for (double until = Qpc.Now + seconds; Qpc.Now < until;)
                {
                    while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                    double wake = Qpc.Now + Math.Clamp(app.Tick(), 0, .015); Collect();
                    while (Qpc.Now < wake) if (wake - Qpc.Now > .002) Thread.Sleep(1); else Thread.SpinWait(50);
                }
            }
            void Collect()
            {
                foreach (var mode in modes)
                    if (Of(mode)?.Shown is { } shown && shown.At > since && (seen[mode].Count == 0 || seen[mode][^1].At != shown.At)) seen[mode].Add((shown.Time - app.Source!.PositionAt(shown.At), shown.At));
            }
            void Clear() { since = Qpc.Now; foreach (var list in seen.Values) list.Clear(); }
            void Report(string what, bool first)
            {
                foreach (var mode in modes)
                {
                    var list = seen[mode]; if (list.Count == 0) { checks.That(false, $"{rate} FPS, {mode}: nessun fotogramma ({what})"); continue; }
                    double pace = list.Count > 1 ? (list.Count - 1) / (list[^1].At - list[0].At) : 0, wanted = mode == "Wallpaper" ? rate > 120 ? 48 : Math.Min(60, rate) : rate;      // 144 Hz diviso tre
                    var late = (first ? list.Take(1) : list).Select(s => Delivered + .5 / wanted - s.Lead).Order().ToList();       // metà del tempo in cui il fotogramma resta fermo
                    double middle = At(late, .5), worst = late[^1], far = At(late, .95);
                    checks.That(due == null || Math.Abs(middle) < (first ? .020 : .004) && far < .020, $"{rate,3} FPS, {mode,-14} {what}: " + (first ? $"il primo fotogramma è a {middle * 1000:+0.0;-0.0;0.0} ms dal suono"
                        : $"{pace:0} fotogrammi al secondo, sullo schermo a {middle * 1000:+0.0;-0.0;0.0} ms dal suono (95% entro {far * 1000:+0.0;-0.0;0.0}, il peggiore {worst * 1000:+0.0;-0.0;0.0})"));
                }
            }
            Clear(); Go(3); Report("in ascolto", false);
            Thread.Sleep(300); Clear(); Go(.2); Report("dopo un blocco di 0,3 s", true);
            app.Player.Seek(app.Player.PositionAt(Qpc.Now) + 9); Clear(); Go(.2); Report("dopo un salto nel brano", true);
        }
    });
}
