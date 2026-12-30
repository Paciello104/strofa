using Strofa.Native;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Output;

/// <summary>
/// Quando disegnare l'overlay. Sta sopra a tutto mentre il computer fa altro, quindi ha un ritmo suo, quello del suo schermo e non delle altre finestre;
/// tra un fotogramma e l'altro dorme finché l'immagine resta la stessa; e se per un po' non ha nulla da mostrare toglie la finestra dallo schermo,
/// così Windows può tornare a mostrare un gioco senza comporci sopra niente.
/// </summary>
sealed class Overlay(App app)
{
    /// <summary>Fin dove si guarda avanti, e ogni quanto si controlla comunque: la posizione nel brano può essere corretta.</summary>
    const double Ahead = .25, Idle = .5;
    /// <summary>Dopo quanto vuoto la finestra se ne va, e quanto deve mancare alla prossima frase perché ne valga la pena.</summary>
    const double Gone = 2, Far = 4;
    /// <summary>Da quanti pixel al secondo un movimento guadagna qualcosa da più di una sessantina di fotogrammi.</summary>
    const float Fast = 260;

    OutputWindow? _window;
    double _next, _last, _seen, _now, _time;
    bool _playing;
    (double At, Display? Display) _screen = (double.MinValue, null);
    Pulse _pulse = new();

    /// <summary>Fotogrammi calcolati e fotogrammi disegnati: la differenza è lavoro risparmiato.</summary>
    public int Looked { get; private set; }
    public int Drawn { get; private set; }

    /// <param name="alive">Falso se il tempo è fermo: allora anche l'immagine lo è.</param>
    /// <param name="turning">Vero mentre arrivano i colori della copertina.</param>
    /// <returns>I secondi da attendere.</returns>
    public double Update(double now, double time, bool playing, bool alive, bool turning)
    {
        if (app.Find(OutputKind.Overlay) is not { } window) { _window = null; return Rhythm.Forever; }
        if (window != _window) (_window, _next, _last, _seen, _pulse) = (window, 0, 0, now, new());
        // Una pausa, una ripresa o un salto nel brano non aspettano la sveglia.
        bool jumped = playing != _playing || Math.Abs(time - _time - (_playing ? now - _now : 0)) > .03;
        if (!window.Dirty && !turning && !jumped && now < _next - .0005) return _next - now;
        double step = Step(window, now);
        // Mai oltre il ritmo scelto, neppure se qualcosa chiede un ridisegno a ogni movimento del mouse.
        if (now < _last + step - .0005) return _last + step - now;
        // Sempre a metà tra due aggiornamenti dello schermo: anche il limite qui sopra deve contare da lì, o ci si sveglierebbe due volte per fotogramma.
        double Near(double at) => _pulse.Near(at, _screen.Display!.Area, _screen.Display.Hertz, now);
        _last = Near(now - _last < step * 1.5 ? _last + step : now);
        (_now, _time, _playing) = (now, time, playing);

        time += App.Unseen(1 / step);        // quello che si vedrà, non quello che si sente adesso
        var (frame, options) = (app.Frame(time), window.Options);
        Looked++;
        bool changed = window.Renderer.Compose(frame, window.Width, window.Height, options) || window.Dirty && !window.Asleep;
        if (changed) { window.Paint(frame); Drawn++; }
        window.Dirty = false;

        double activity = alive ? SceneRenderer.NextActivity(frame.Show, time, options) : Rhythm.Forever, until = activity == Rhythm.Forever ? activity : activity - time;
        double wait = turning ? step : !alive ? Rhythm.Forever : changed ? step : until > 0 && window.Renderer.Blank ? Math.Clamp(until, step, Idle)
            : window.Renderer.Stillness(frame, window.Width, window.Height, options, step, Ahead);
        if (!window.Renderer.Blank) { _seen = now; window.Asleep = false; }
        else if (!window.Asleep && until > Far)
        {
            if (now - _seen >= Gone) window.Asleep = true; else wait = Math.Min(wait, _seen + Gone - now + .001);
        }
        _next = wait == Rhythm.Forever ? wait : Math.Max(now, Near(Math.Max(_last, now - step / 2) + wait));
        return Math.Max(0, _next - Qpc.Now);
    }

    double Step(OutputWindow window, double now)
    {
        if (now - _screen.At > 1) _screen = (now, Displays.Of(window.Now));
        int most = Quality.Of(app.Settings).FrameRate;
        int wanted = app.Settings.OverlayPace switch { OverlayPace.Light => Math.Min(30, most), OverlayPace.Full => most, _ => window.Renderer.Speed > Fast ? most : Math.Min(60, most) };
        return 1 / App.Paced(_screen.Display!.Hertz, wanted);
    }
}
