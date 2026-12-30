using System.Numerics;
using System.Runtime.Intrinsics;
using Strofa.Media;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Render;

/// <summary>
/// La parte che disegna nelle finestre piccole e trasparenti. Un overlay sta sopra a ciò che l'utente sta facendo e mostra quasi sempre parole ferme:
/// prima si calcola che cosa si vedrebbe, senza toccare la scheda video, poi si disegna soltanto se è diverso da ciò che è già sullo schermo.
/// </summary>
sealed unsafe partial class SceneRenderer
{
    /// <summary>Una frase in un istante: quanti quadrilateri e con che luce.</summary>
    readonly record struct Phrase(SceneSheet Sheet, int Count, Vector3 Tint, Vector3 Fade, float Gradient);

    /// <summary>Ciò che cambia l'immagine senza essere una parola.</summary>
    readonly record struct Setting(int Width, int Height, int Prop, bool Waves, bool Edit, bool Post, float Shadow, float Fade, Vector4 FxA, Vector4 FxB, float Beat, Vector4 Plate, Vector4 PlateFx, Vector4 PlateTone, Vector4 Edge);

    /// <summary>Tutto ciò che si vede in un istante. Due uguali danno la stessa immagine.</summary>
    sealed class Picture
    {
        public readonly List<Phrase> Phrases = [];
        public GpuItem[] Items = new GpuItem[64];
        public int Count;
        public Setting Setting;
        public double Time;
        /// <summary>Qualcosa si muove senza sosta: la barra audio, un disco che gira, un disturbo dell'immagine.</summary>
        public bool Moves;
        /// <summary>Qualcosa si muove da sé, ma così piano che trenta fotogrammi al secondo bastano.</summary>
        public bool Slow;
        public bool Blank => Count == 0 && Setting is { Prop: 0, Waves: false, Edit: false, PlateFx.Y: 0 };

        public void Clear() { Phrases.Clear(); (Count, Moves, Slow, Setting) = (0, false, false, default); }

        public void Add(SceneSheet sheet, ReadOnlySpan<GpuItem> items, Look look)
        {
            if (items.Length == 0) return;
            if (Count + items.Length > Items.Length) Array.Resize(ref Items, Math.Max(Items.Length * 2, Count + items.Length));
            items.CopyTo(Items.AsSpan(Count));
            Count += items.Length;
            // Le scritte hanno colori loro: luce emessa e sfumatura seguono la frase, mai la scena.
            var (_, tint, fade) = look.Ink(sheet.Plan.View.Clear);
            Phrases.Add(new(sheet, items.Length, tint, fade, look[P.Gradient]));
        }
    }

    /// <summary>Lo spazio di una frase, e da quando a quando ciò che le sta dietro deve esserci.</summary>
    /// <param name="Next">Quando arriva la frase seguente, se segue da vicino: fino ad allora il fondo resta, e poi passa dall'una all'altra senza spegnersi.</param>
    readonly record struct Backing(int Scene, Vector2 Low, Vector2 High, float Size, double From, double To, double? Next)
    {
        const double In = .30, Out = .40;
        public float Weight(double time)
        {
            double came = Math.Clamp((time - From) / In, 0, 1), gone = Next is { } next ? Math.Clamp((time - next) / In, 0, 1) : Math.Clamp((time - To) / Out, 0, 1);
            return Smooth(came) * (1 - Smooth(gone));
        }
        static float Smooth(double x) => (float)(x * x * (3 - 2 * x));
        public bool Over(double time) => time > (Next ?? To) + 1 || time < From - 2;
    }
    /// <summary>Sotto questa pausa tra due frasi il fondo non si spegne: lampeggerebbe.</summary>
    const double Bridge = 1.6;
    readonly List<Backing> _backs = [];

    const double Slowly = 1 / 30.0;
    Picture? _shown, _coming, _ahead;
    FrameConstants _small;

    /// <summary>Vero se nell'ultimo fotogramma disegnato non c'era nulla da vedere.</summary>
    public bool Blank => _shown == null || _shown.Blank && _note == null;
    /// <summary>Quanto correva ciò che si muoveva di più nell'ultimo fotogramma disegnato, in pixel al secondo.</summary>
    public float Speed { get; private set; }

    /// <summary>Calcola il fotogramma di una finestra piccola. Vero se è diverso da quello disegnato per ultimo: allora va chiesto a <see cref="Paint"/>.</summary>
    public bool Compose(in FrameInput frame, int width, int height, in RenderOptions options)
    {
        Shown = (frame.Time, Sync.Qpc.Now);
        var (show, time) = (frame.Show, frame.Time);
        var look = (show?.LookAt(time) ?? Look.Waiting).Over();
        int prop = PropOf(look, options);
        Ready(show, new ViewSpec(width, height, true, Rows(show, look, options), prop > 0 ? height * 1.02f : 0, true), false);
        if (show != null) Update(show, time);
        Support(show, look, time);
        _moment = (Moment.Still, 0, 0);
        Gather(_coming ??= new(), frame, look, width, height, options, out _small);
        if (_shown == null) return true;
        bool moves = _coming.Moves || _coming.Slow && Math.Abs(time - _shown.Time) >= Slowly - .001;
        return moves || Differs(_coming, _shown);
    }

    /// <summary>Tra quanti secondi l'immagine appena disegnata comincerà a cambiare. Il movimento dipende solo dal tempo, quindi si può guardare avanti e poi dormire fino a lì.</summary>
    /// <param name="step">Il passo con cui si guarda, cioè il tempo tra due fotogrammi.</param>
    /// <param name="most">Fin dove si guarda.</param>
    public double Stillness(in FrameInput frame, int width, int height, in RenderOptions options, double step, double most)
    {
        if (_shown == null || _shown.Moves) return step;
        if (_shown.Slow) most = Math.Min(most, Math.Max(step, Slowly));
        if (frame.Show is not { } show) return most;
        for (double ahead = step; ahead < most; ahead += step)
        {
            var then = frame with { Time = frame.Time + ahead };
            Gather(_ahead ??= new(), then, show.LookAt(then.Time).Over(), width, height, options, out _);
            if (_ahead.Moves || Differs(_ahead, _shown)) return ahead;
        }
        return most;
    }

    void Gather(Picture into, in FrameInput frame, Look look, int width, int height, in RenderOptions options, out FrameConstants constants)
    {
        var (show, time) = (frame.Show, frame.Time);
        into.Clear();
        into.Time = time;
        bool sung = show is { Sung: true }, effects = frame.Quality.Effects && frame.Reduce < 2;
        int prop = PropOf(look, options);
        constants = Constants(frame, look, options, Stage.Of(look, width, height, !sung, compact: true), Pose.Still, prop, width, height, _view, effects);
        if (constants.PropLook.Y <= 0) prop = 0;
        Cover = prop == 0 ? null : (new(constants.PropBox.X, constants.PropBox.Y), new Vector2(constants.PropSize.X, constants.PropSize.Y) * constants.PropBox.Z, constants.PropLook.X);

        // In pausa, se così si è scelto, tutto svanisce insieme. Ma chi lo sta spostando deve vederlo.
        float fade = _fade = look.Pick(P.OverRest) == 1 && !options.EditFrame ? frame.Life * frame.Life * (3 - 2 * frame.Life) : 1;
        constants.PropLook.Y *= fade;
        if (constants.PropLook.Y <= 0) prop = 0;
        if (show != null && fade > 0)
            foreach (var (scene, sheet) in _ready)
            {
                var (from, to) = show.Window(scene, _view.Rows, true);
                if (time < from || time > to) continue;
                sheet.Plan.Left = fade;
                var own = scene >= 0 && sheet.Plan.Kind != SceneKind.List ? show.LineLook(scene, time).Over() : look;
                into.Add(sheet, sheet.Write(own, show.Seed, time, constants.Audio.X, _scratch), own);
            }
        bool waves = show != null && Waves.In(look, true, show.Lyrics.Lines.Length > 0) && Swell(show, look, frame, _view, Stage.Of(look, width, height, !sung, compact: true), default).Opacity > 0;
        Behind(ref constants, look, time, fade);
        // Gli effetti sull'intera immagine non hanno nulla su cui lavorare se non c'è niente da vedere.
        bool post = (constants.FxA != default || constants.FxB.X > 0 || constants.FxB.Y > .003f) && (into.Count > 0 || waves || prop > 0);
        if (!post) (constants.FxA, constants.FxB) = (default, default);
        into.Setting = new(width, height, prop, waves, options.EditFrame, post, constants.Shadow, fade, constants.FxA, constants.FxB, constants.FxA.X > 0 ? constants.Audio.X : 0, constants.Plate, constants.PlateFx, constants.PlateTone, constants.Edge);
        into.Moves = waves || post && (constants.FxA.Y > 0 || constants.FxA.Z > 0 || constants.FxA.W > 0) || prop > 0 && (prop != Params.Sleeve && look[P.PropSpin] > 0 || frame.Audio != null);
        into.Slow = prop > 0;
    }

    /// <summary>Prende nota dello spazio delle frasi pronte, per ciò che ci sta dietro.</summary>
    void Support(Show? show, Look look, double time)
    {
        // Cicli semplici e non ricerche: questo passa a ogni fotogramma, e non deve lasciare memoria da raccogliere.
        if (show == null || look.Pick(P.OverPlate) == 0) { _backs.Clear(); return; }
        for (int i = _backs.Count - 1; i >= 0; i--) if (_backs[i].Over(time)) _backs.RemoveAt(i);
        foreach (var (scene, sheet) in _ready)
        {
            if (scene < Show.CardScene || sheet.Plan.Items.Length == 0 || Backed(scene)) continue;
            var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
            float size = 0;
            foreach (var item in sheet.Plan.Items)
            {
                (low, high) = (Vector2.Min(low, new(item.Left, item.Top)), Vector2.Max(high, new(item.Right, item.Bottom)));
                size = Math.Max(size, item.Size);
            }
            double? next = scene >= 0 && scene + 1 < show.Lyrics.Lines.Length ? show.Window(scene + 1, _view.Rows, true).From : null;
            _backs.Add(new(scene, low, high, size, show.Window(scene, _view.Rows, true).From, sheet.Plan.ExitAt, next - sheet.Plan.ExitAt < Bridge ? next : null));
        }
    }

    bool Backed(int scene) { foreach (var back in _backs) if (back.Scene == scene) return true; return false; }

    /// <summary>Il fondo dell'overlay e la leggibilità delle scritte in un istante. Tra una frase e l'altra il fondo prende via via la forma della nuova.</summary>
    void Behind(ref FrameConstants constants, Look look, double time, float fade)
    {
        constants.Edge = new(look[P.OverEdge] * .08f, look[P.OverShadow] > 0 ? look[P.OverShadowFar] * .12f : 0, look[P.OverShadow] > 0 ? look[P.OverShadowHard] : 0, Look.Luma(look.Ink(true).Text) < .4f ? 1 : 0);
        int kind = look.Pick(P.OverPlate);
        if (kind == 0) return;
        float total = 0, size = 0; Vector2 low = default, high = default;
        foreach (var back in _backs)
        {
            float weight = back.Weight(time);
            if (weight <= 0) continue;
            (total, size, low, high) = (total + weight, size + back.Size * weight, low + back.Low * weight, high + back.High * weight);
        }
        if (total <= 0) return;
        if (total != 1) (size, low, high) = (size / total, low / total, high / total);
        // Lo stesso spostamento e la stessa misura che il brano dà alle sue scritte.
        Vector2 center = (low + high) / 2 + new Vector2(look[P.MoveX], look[P.MoveY]) * new Vector2(_view.Width, _view.Height), half = (high - low) / 2 * look[P.Scale];
        float air = Math.Min(Safe.Air(look, _view), size * (.22f + .60f * look[P.OverPlateAir])), soft = Math.Min(_view.Height * .12f, size * .70f);
        // La fascia svanisce verso i lati della finestra, ma non sopra alle parole.
        if (kind == 3) soft = Math.Clamp(Math.Min(center.X - half.X, _view.Width - center.X - half.X), .04f * _view.Width, .16f * _view.Width);
        half += kind == 1 ? new Vector2(air + soft * .5f) : new Vector2(air * 1.5f, air);
        // Dentro la finestra per intero, il velo con tutta la sua sfumatura: altrimenti si vedrebbe tagliato.
        var most = new Vector2(kind == 1 ? soft : 1);
        Vector2 from = Vector2.Max(center - half, most), to = Vector2.Min(center + half, new Vector2(_view.Width, _view.Height) - most);
        (center, half) = ((from + to) / 2, Vector2.Max((to - from) / 2, new(1)));
        constants.Plate = new(center, half.X, half.Y);
        constants.PlateFx = new(kind, look[P.OverPlateAlpha] * Math.Min(1, total) * fade * look[P.Opacity], kind == 1 ? Math.Min(half.X, half.Y) : look[P.OverPlateRound] * Math.Min(half.Y, size * 1.1f), kind == 1 ? 0 : look[P.OverPlateLine]);
        constants.PlateTone = new(look.Plate, soft);
    }

    /// <summary>Vero se tra due immagini c'è una differenza che si può vedere. Non lo sono gli spostamenti sotto un sedicesimo di pixel e le tinte sotto un livello di colore o poco più.</summary>
    static bool Differs(Picture a, Picture b)
    {
        if (a.Setting != b.Setting || a.Count != b.Count || a.Phrases.Count != b.Phrases.Count) return true;
        for (int i = 0; i < a.Phrases.Count; i++)
        {
            var (p, q) = (a.Phrases[i], b.Phrases[i]);
            if (p.Sheet != q.Sheet || p.Count != q.Count || p.Gradient != q.Gradient) return true;
            if (!Near(new(p.Tint, 0), new(q.Tint, 0), Shade) || p.Gradient > 0 && !Near(new(p.Fade, 0), new(q.Fade, 0), Shade)) return true;
        }
        for (int i = 0; i < a.Count; i++) if (!Same(a.Items[i], b.Items[i])) return true;
        return false;
    }

    const float Shift = 1 / 16f, Shade = 1 / 200f;
    static bool Near(Vector4 a, Vector4 b, float most) => Vector128.LessThanOrEqualAll(Vector128.Abs((a - b).AsVector128()), Vector128.Create(most));

    internal static bool Same(in GpuItem a, in GpuItem b)
    {
        if (a.Uv != b.Uv) return false;
        // Quanto si sposta l'angolo che si sposta di più: posizione, scala e rotazione insieme.
        Vector4 box = Vector4.Abs(a.Box - b.Box), turn = Vector4.Abs(a.Turn - b.Turn);
        float reach = Math.Abs(a.More.X) + a.Box.Z, tall = Math.Abs(a.More.Y) + a.Box.W;
        if (box.X + box.Z + turn.X * reach + turn.Y * tall > Shift || box.Y + box.W + turn.Z * reach + turn.W * tall > Shift || !Near(Cut(a.Clip), Cut(b.Clip), Shift) || !Near(a.More, b.More, Shift)) return false;
        // Ciò che è trasparente in entrambe può avere qualsiasi colore.
        if (!Near(a.Lit, b.Lit, Shade) && Math.Max(a.Lit.W, b.Lit.W) > Shade || !Near(a.Unlit, b.Unlit, Shade) && Math.Max(a.Unlit.W, b.Unlit.W) > Shade) return false;
        // Il confine tra cantato e da cantare è sfumato: conta quanto cambia la tinta, non di quanto si sposta. L'alone fuori dalle lettere arriva al massimo a metà della sua forza.
        return a.Fx.Y == b.Fx.Y && Math.Abs(a.Fx.X - b.Fx.X) <= Math.Max(.01f, Math.Abs(a.Fx.Y)) * Shade && Math.Abs(a.Fx.Z - b.Fx.Z) <= Shade / 1.5f && Math.Abs(a.Fx.W - b.Fx.W) <= Shade * 2;
    }

    /// <summary>I limiti di una parola che non è tagliata sono lontanissimi: di quanto, non importa.</summary>
    static Vector4 Cut(Vector4 clip) => new(Math.Max(clip.X, -1e5f), Math.Min(clip.Y, 1e5f), clip.Z, clip.W);

    /// <summary>Quanta strada ha fatto la parola che corre di più.</summary>
    static float Farthest(Picture a, Picture b)
    {
        if (a.Count != b.Count || a.Phrases.Count != b.Phrases.Count) return 0;
        float most = 0;
        for (int i = 0; i < a.Count; i++)
            if (a.Items[i].Uv == b.Items[i].Uv && a.Items[i].Lit.W + a.Items[i].Unlit.W > .1f) most = Math.Max(most, Math.Max(Math.Abs(a.Items[i].Box.X - b.Items[i].Box.X), Math.Abs(a.Items[i].Box.Y - b.Items[i].Box.Y)));
        return most;
    }

    /// <summary>Disegna il fotogramma appena calcolato da <see cref="Compose"/>.</summary>
    public void Paint(in FrameInput frame, void* target, in RenderOptions options)
    {
        var now = _coming!;
        var (width, height, prop, waves, edit, post) = (now.Setting.Width, now.Setting.Height, now.Setting.Prop, now.Setting.Waves, now.Setting.Edit, now.Setting.Post);
        ref var constants = ref _small;
        var look = (frame.Show?.LookAt(frame.Time) ?? Look.Waiting).Over();
        Bar = null;

        void* surface = target;
        gpu.SetTexture(5, null);
        if (post) surface = Fit(ref _scene, width, height, 1, Format.Bgra8, false).Target; else Drop(ref _scene);
        gpu.SetTarget(surface, width, height);
        gpu.Clear(surface);
        if (constants.PlateFx.Y > 0)
        {
            constants.Tint = look.Ink(true).Accent;
            gpu.SetConstants(constants);
            // Si colora solo dove serve: il pannello, o la zona in cui il velo si perde.
            var plate = constants.Plate;
            float more = constants.PlateFx.X == 1 ? constants.PlateTone.W + 1 : 2;
            int left = constants.PlateFx.X == 3 ? 0 : Math.Max(0, (int)(plate.X - plate.Z - more)), top = Math.Max(0, (int)(plate.Y - plate.W - more));
            int right = constants.PlateFx.X == 3 ? width : Math.Min(width, (int)(plate.X + plate.Z + more) + 1), bottom = Math.Min(height, (int)(plate.Y + plate.W + more) + 1);
            gpu.SetTarget(surface, Math.Max(1, right - left), Math.Max(1, bottom - top), left, top);
            gpu.Draw(Pass.Plate);
            gpu.SetTarget(surface, width, height);
        }
        if (waves) DrawWaves(frame.Show!, look, frame, _view, Stage.Of(look, width, height, frame.Show is not { Sung: true }, compact: true), constants, default);
        if (prop > 0)
        {
            gpu.SetTexture(4, frame.Art);
            DrawProp(look, constants, frame.Time, true, 1);
        }
        int at = 0;
        foreach (var phrase in now.Phrases)
        {
            (constants.Tint, constants.LightA, constants.Gradient) = (phrase.Tint, phrase.Fade, phrase.Gradient);
            gpu.SetConstants(constants);
            phrase.Sheet.Paint(gpu, now.Items.AsSpan(at, phrase.Count));
            at += phrase.Count;
        }
        if (post)
        {
            gpu.SetConstants(constants);
            gpu.SetTarget(target, width, height);
            gpu.Clear(target);
            gpu.SetTexture(5, _scene);
            gpu.Draw(Pass.Post);
            gpu.SetTexture(5, null);
        }
        if (edit)
        {
            if (!post) gpu.SetConstants(constants);
            gpu.Draw(Pass.Frame);
        }
        double passed = _shown == null ? 0 : now.Time - _shown.Time;
        Speed = passed is > 0 and < .2 ? Farthest(now, _shown!) / (float)passed : 0;
        (_shown, _coming) = (now, _shown);
    }
}
