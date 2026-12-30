using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Render;

/// <param name="Background">Falso per overlay e OBS trasparente: resta solo il testo.</param>
/// <param name="Compact">Finestra piccola: niente movimenti di camera e margini ridotti.</param>
/// <param name="Prop">Vero se l'oggetto del brano (CD, vinile, copertina) va disegnato.</param>
/// <param name="LinearAlpha">Trasparenza codificata per chi fonde in luce lineare, come OBS; il desktop di Windows non lo fa.</param>
readonly record struct RenderOptions(bool Background, bool Compact, bool Prop, bool EditFrame = false, bool LinearAlpha = false);

/// <summary>Ciò che cambia da un fotogramma all'altro.</summary>
/// <param name="Progress">Avanzamento del brano da 0 a 1.</param>
/// <param name="Reduce">Livelli tolti dalla qualità adattiva: 1 meno particelle, 2 niente effetti sull'intera immagine.</param>
/// <param name="Art">Copertina del brano.</param>
/// <param name="Photo">Foto di sottofondo scelta dall'utente. Se manca, al suo posto c'è la copertina.</param>
/// <param name="Sound">Il suono appena passato, che muove le onde. Se manca restano quasi ferme.</param>
/// <param name="Life">Quanto le onde sono sveglie, da 0 a 1: in pausa si abbassano invece di restare congelate.</param>
readonly record struct FrameInput(Show? Show, double Time, Texture? Art, Envelope? Audio, float Progress, Quality Quality, int Reduce = 0, Texture? Photo = null, Sound? Sound = null, float Life = 1, Ambient? Own = null);

/// <summary>Ciò che lo sfondo del desktop ha di diverso dalle altre uscite: non si ferma con il brano, resta quando la musica è finita, lascia posto alle icone.</summary>
/// <param name="Air">Secondi degli effetti, che scorrono anche in pausa. Nelle altre uscite sono quelli del brano.</param>
/// <param name="Spin">Secondi di ciò che gira: in pausa rallenta e si ferma.</param>
/// <param name="Rest">Da 0 a 1, quanto il brano è finito: testo e barra svaniscono, la copertina resta.</param>
/// <param name="Light">Luminosità dello sfondo, rispetto a quella dell'aspetto.</param>
/// <param name="Force">Intensità degli effetti, rispetto a quella dell'aspetto.</param>
/// <param name="Zoom">Dimensione del testo, rispetto a quella dell'aspetto.</param>
/// <param name="Room">Dove stanno copertina, testo e barra: x, y, larghezza e altezza in frazioni dell'immagine.</param>
readonly record struct Ambient(double Air, double Spin, float Rest, float Light, float Force, float Zoom, Vector4 Room);

/// <summary>Disegna uno spettacolo su una superficie. Tiene pronte solo le frasi visibili e la successiva.</summary>
sealed unsafe partial class SceneRenderer(Gpu gpu, TextEngine text) : IDisposable
{
    const double Prepare = 0.8;           // anticipo con cui si costruisce la frase successiva
    const int MostMotes = 550;

    readonly List<(int Scene, SceneSheet Sheet)> _ready = [];
    readonly GpuItem[] _scratch = gpu.Scratch;
    Show? _show;
    int _version;
    ViewSpec _view;
    Texture? _field, _pane, _veil, _scene, _glow;
    SceneSheet? _note, _badge;
    (float Half, int Prop, int Text, bool Stacked) _badgeFor;
    float _bar;                           // ordinata della barra di avanzamento rispetto al centro della copertina, in mezzi lati
    bool _titled;                         // la copertina mostra già titolo e artista
    float _fade = 1;                      // quanto resta dell'overlay, se in pausa deve svanire
    int _fonts;                           // quali font c'erano quando si sono composte le frasi

    /// <summary>Dove è stata disegnata la copertina l'ultima volta, in pixel. Nullo se non c'è: serve a trascinarla nell'anteprima.</summary>
    public (Vector2 Center, Vector2 Half, float Turn)? Cover { get; private set; }

    /// <summary>L'istante del testo mostrato dall'ultimo fotogramma, e quando lo si è disegnato: serve alle prove.</summary>
    internal (double Time, double At) Shown { get; private set; }

    public void Render(in FrameInput frame, void* target, int width, int height, in RenderOptions options)
    {
        if (options.Compact) { Compose(frame, width, height, options); Paint(frame, target, options); return; }
        var (show, time) = (frame.Show, frame.Time);
        Shown = (time, Sync.Qpc.Now);
        var look = show?.LookAt(time) ?? Look.Waiting;
        int prop = PropOf(look, options);
        // Copertina, testo e barra si compongono nella loro zona come se fosse tutta l'immagine; sfondo ed effetti la riempiono sempre.
        Vector4 room = frame.Own?.Room ?? new(0, 0, 1, 1);
        float wide = width * room.Z, tall = height * room.W, rest = frame.Own?.Rest ?? 0;
        var view = new ViewSpec(wide, tall, false, 0, 0, !options.Background, frame.Own?.Zoom ?? 1);
        Ready(show, view, prop > 0 && look.Pick(P.PropText) > 0);
        if (rest >= 1) Quiet(); else if (show != null) Update(show, time);

        _moment = Drift(show, look, frame, rest);
        bool effects = frame.Quality.Effects && frame.Reduce < 2, encode = options.LinearAlpha && !options.Background;
        bool alone = show is not { Sung: true };
        var stage = Stage.Of(look, wide, tall, alone);
        Floor = stage.Floor;
        var pose = prop > 0 ? Pose.At(look, show, time) : Pose.Still;
        if (rest > 0) pose = pose.Settled(rest);
        var constants = Constants(frame, look, options, stage, pose, prop, width, height, view, effects);
        if (options.Background && look[P.Arc] > 0) Follow(ref constants, look, frame.Quality);
        if (options.Background && constants.Urban.X > 0) Swing(ref constants, look, frame, (float)width / height);
        prop = constants.PropLook.Y > 0 ? prop : 0;
        PlaceBadge(prop > 0 ? show : null, look, stage, pose, ref constants);
        Cover = prop == 0 ? null : (new(constants.PropBox.X, constants.PropBox.Y), new Vector2(constants.PropSize.X, constants.PropSize.Y) * constants.PropBox.Z, constants.PropLook.X);
        bool post = effects && (constants.FxA != default || constants.FxB.X > 0 || constants.FxB.Y > .003f || (constants.FxB.Z > 0 || constants.Bloom > 0 || constants.Printed.Z > 0) && options.Background) || encode && prop > 0;
        constants.LinearAlpha = encode && !post ? 1 : 0;
        // Lo stesso blocco, ma misurato nella zona di copertina e testo: gli shader la rimettono al suo posto nell'immagine.
        FrameConstants Fore(in FrameConstants all) => all with { Size = new(wide, tall), Area = new(room.Z - 1, room.W - 1, 2 * room.X + room.Z - 1, 1 - 2 * room.Y - room.W) };

        void* surface = target;
        gpu.SetTexture(5, null);
        if (post) surface = Fit(ref _scene, width, height, 1, options.Background ? Format.Deep : Format.Bgra8, constants.Bloom > 0 || constants.Printed.Z > 0).Target; else Drop(ref _scene);

        Bar = null;
        gpu.SetTexture(4, frame.Art);
        var layers = options.Background ? look.Effects : [];
        if (options.Background)
        {
            DrawGround(frame, look, layers, ref constants, surface, width, height);
        }
        else
        {
            gpu.SetTarget(surface, width, height);
            gpu.Clear(surface);
            gpu.SetConstants(constants);
        }
        // Se fa parte dello sfondo la barra sta dietro anche a particelle ed effetti.
        bool behind = Waves.Behind(look);
        // Le figure che nascono dal fondo dello schermo lo occupano tutto, anche se il resto ha una zona sua.
        bool whole = behind && !Waves.Round(look.Pick(P.Wave));
        if (behind && show != null && rest < 1)
            DrawWaves(show, look, frame, whole ? view with { Width = width, Height = height } : view, whole ? Stage.Of(look, width, height, alone) : stage, whole ? constants : Fore(constants), whole ? new(room.X * width, room.Y * height) : default);
        if (options.Background)
        {
            DrawMotes(look, frame, constants);
            DrawLayers(layers, false, frame, constants);
        }
        var fore = Fore(constants);
        if (!behind && show != null && rest < 1) DrawWaves(show, look, frame, view, stage, fore, default);
        if (prop > 0) DrawProp(look, fore, time, false, 1 - rest);

        if (show != null)
            foreach (var (scene, sheet) in _ready)
            {
                if (scene == Show.CardScene && _titled) continue;
                var (from, to) = show.Window(scene);
                if (time < from || time > to) continue;
                // Nell'elenco si vedono più frasi insieme: l'aspetto è quello della scena, e ciò che una frase ha di suo sta nelle sue parole.
                sheet.Plan.Left = 1 - rest;
                DrawText(sheet, scene >= 0 && sheet.Plan.Kind != SceneKind.List ? show.LineLook(scene, time) : look, show.Seed, time, fore);
            }

        if (Array.Exists(layers, l => l.Front && KindOf(l) == EffectPass.Soft))
        {
            DrawSoft(layers, true, frame, constants, width, height);
            gpu.SetTarget(surface, width, height);
            gpu.SetTexture(5, _veil);
            gpu.Draw(Pass.Copy);
            gpu.SetTexture(5, null);
        }
        DrawLayers(layers, true, frame, constants);

        if (post)
        {
            constants.LinearAlpha = encode ? 1 : 0;
            gpu.SetConstants(constants);
            gpu.SetTexture(9, null);
            if (_scene!.Mips)
            {
                var glow = Fit(ref _glow, width, height, 4, Format.Half4, false);
                gpu.SetTarget(glow.Target, glow.Width, glow.Height);
                gpu.Reduce(_scene);
                gpu.SetTexture(5, _scene);
                gpu.Clear(glow.Target);
                gpu.Draw(Pass.Halo);
            }
            else Drop(ref _glow);
            gpu.SetTarget(target, width, height);
            gpu.SetTexture(9, _glow);                            // dopo il cambio di destinazione: finché ci si disegna sopra, Direct3D scarta in silenzio il collegamento
            if (!options.Background) gpu.Clear(target);
            gpu.SetTexture(5, _scene);
            gpu.Draw(Pass.Post);
            gpu.SetTexture(5, null);
        }
        if (_note != null)
        {
            gpu.SetConstants(new FrameConstants { Size = new(width, height), LightA = Vector3.One, Tint = Vector3.One });
            _note.Draw(gpu, Look.Default, 0, time, 0, _scratch);
        }
    }

    /// <summary>Se è cambiato qualcosa da cui dipende la forma delle frasi, quelle già pronte vanno rifatte: anche con altri font disponibili.</summary>
    void Ready(Show? show, in ViewSpec view, bool titled)
    {
        if (show != _show || show?.Version != _version || view != _view || text.Version != _fonts) Forget();
        (_show, _version, _view, _titled, _fonts) = (show, show?.Version ?? 0, view, titled, text.Version);
    }

    // ------------------------------------------------------------ fondo e atmosfera

    /// <summary>
    /// Fondo, vetro e livelli morbidi si disegnano piccoli, ognuno alla misura che gli basta; l'ultimo passaggio li compone a piena risoluzione,
    /// limita la luminosità e aggiunge ciò che deve essere nitido. Ciò che è spento non si disegna e non occupa memoria.
    /// </summary>
    void DrawGround(in FrameInput frame, Look look, Effect[] layers, ref FrameConstants constants, void* surface, int width, int height)
    {
        int kind = look.Pick(P.Backdrop), scale = frame.Quality.FieldScale, half = Math.Max(1, scale / 2);
        bool photo = kind is Params.BackImage or Params.BackCover, land = kind is 10 or 11 or >= 14;
        var wall = Wall(frame, look);
        var glass = Array.Find(layers, l => KindOf(l) == EffectPass.Glass);
        // Una foto nitida si disegna a piena risoluzione; una sfocata, i cui particolari sono larghi molti punti, non ci guadagnerebbe nulla.
        if (photo) scale = wall != null && MathF.Pow(2, look[P.BackBlur] * Math.Max(0, constants.Photo.Z - 2)) * width / wall.Width < 5 ? scale > 6 ? 2 : 1 : half;
        else if (land) scale = half;
        var field = Fit(ref _field, width, height, scale, Format.Half4, glass != null);
        constants.Air = new(glass != null ? 1 + Effects.Find(glass.Kind)!.Index : 0, scale, look[P.PhotoForce], MathF.Log2(Math.Max(field.Width, field.Height)));

        for (int slot = 3; slot <= 8; slot++) if (slot is not (4 or 5)) gpu.SetTexture(slot, null);
        gpu.SetConstants(constants);
        gpu.SetTexture(6, photo ? wall : null);
        gpu.SetTarget(field.Target, field.Width, field.Height);
        gpu.Clear(field.Target);                                 // l'alfa qui è luce, non trasparenza: sotto non deve restare nulla
        gpu.Draw(photo ? Pass.Photo : land ? Pass.Land : Pass.Field);
        gpu.SetTexture(6, null);

        var storm = Array.Find(layers, l => l.Kind == "storm");
        if (storm != null) constants.Bolt = Effects.Bolt(storm, Air(frame) * frame.Quality.Pace, frame.Show?.Seed ?? 0, frame.Quality.Flashes && !storm.Front);
        bool veil = DrawSoft(layers, false, frame, constants, width, height);
        if (glass != null)
        {
            SetLayer(ref constants, glass, frame, 0);
            constants.LayerA.X = Effects.Find(glass.Kind)!.Index;
            gpu.SetConstants(constants);
            var pane = Fit(ref _pane, width, height, half, Format.Half4, false);
            gpu.SetTarget(pane.Target, pane.Width, pane.Height);
            gpu.Clear(pane.Target);
            gpu.Draw(Pass.Pane);
        }
        else Drop(ref _pane);
        if (!veil && !Array.Exists(layers, l => KindOf(l) == EffectPass.Soft)) Drop(ref _veil);

        // Il fondo ha un tetto di luminosità: perché raggi e bagliori si vedano, è lui che si abbassa.
        var back = constants;
        back.LayerA.X = 0;
        foreach (var l in layers) if (!l.Front && Effects.Find(l.Kind) is { Pass: EffectPass.Soft, Category: Effects.Light }) back.LayerA.X = Math.Max(back.LayerA.X, Math.Min(1, l.Amount * Force(frame)) * l.Opacity * .45f);
        gpu.SetConstants(back);
        gpu.SetTarget(surface, width, height);
        if (glass != null) gpu.Reduce(field);
        gpu.SetTexture(3, field);
        gpu.SetTexture(7, veil ? _veil : null);
        gpu.SetTexture(8, _pane);
        gpu.Draw(Pass.Back);
    }

    /// <summary>A che punto è il brano: dal testo la parte, dal suono se in questo momento si suona più piano o più forte del solito.</summary>
    static (Moment Now, float Flow, float Surge) Drift(Show? show, Look look, in FrameInput frame, float rest)
    {
        float arc = look[P.Arc] * (1 - rest);
        if (show == null || arc <= 0) return (Moment.Still, 0, 0);
        return (Moment.Still.Mix(show.Arc.At(frame.Time), arc), (frame.Sound?.Flow ?? 0) * arc * frame.Life, (frame.Sound?.Surge ?? 0) * arc * frame.Life);
    }
    (Moment Now, float Flow, float Surge) _moment = (Moment.Still, 0, 0);
    /// <summary>Quanto si notano particelle e foschia in questo punto del brano.</summary>
    float Airy => Math.Clamp(.80f + .20f * _moment.Now.Light + .30f * _moment.Now.Open + .15f * _moment.Now.Tension + .12f * _moment.Flow, .4f, 1.5f);

    /// <summary>
    /// La scena segue l'andamento del brano: si accende nell'introduzione, si stringe nella salita, si apre nel ritornello, si allontana nel ponte e si spegne nel finale.
    /// Sono tutti cambiamenti di secondi; solo un ingresso improvviso, quando c'è davvero, si vede subito.
    /// </summary>
    void Follow(ref FrameConstants constants, Look look, in Quality quality)
    {
        var (now, flow, surge) = _moment;
        if (quality.Pace < 1) surge = 0;                         // movimento ridotto: resta solo la luce lenta
        constants.BackLight *= now.Light * (1 + .10f * flow) * (1 + .14f * surge);
        constants.Vignette = Math.Clamp(constants.Vignette * (1 - .30f * now.Open + .22f * now.Tension - .15f * surge) + .12f * now.Haze * look[P.Vignette], 0, 1);
        constants.BackScale *= 1 + (quality.Pace < 1 ? 0 : .06f * now.Tension + .025f * now.Haze + .03f * surge);
        constants.BackBlur = Math.Min(1, constants.BackBlur + .08f * now.Haze);
        // Nel ritornello la foto torna ai suoi colori, nel ponte la stampa prende tutto.
        constants.Printed.Y = Math.Clamp(constants.Printed.Y * (1 - .35f * now.Open) + (1 - constants.Printed.Y) * .8f * now.Haze, 0, 1);
        if (constants.Bloom > 0) constants.Bloom = Math.Min(1, constants.Bloom * (1 + .35f * now.Open + .3f * surge));
    }

    /// <summary>
    /// Le luci della città a tempo. La griglia ritmica viene dalla partitura, il volume da ciò che si sente davvero: in silenzio o in pausa resta tutto fermo.
    /// Si accende qualche finestra, mai l'immagine intera.
    /// </summary>
    static void Swing(ref FrameConstants constants, Look look, in FrameInput frame, float shape)
    {
        float force = look[P.Rhythm] * (1 - (frame.Own?.Rest ?? 0)) * frame.Life, level = 0;
        if (force > 0 && frame.Sound is { } sound)
        {
            // Un decimo di secondo: segue la musica senza tremare.
            var heard = frame.Quality.Flashes ? sound.Recent : sound.Calm;
            for (int i = 0; i < 6; i++) level += heard[i].W / 6;
        }
        var score = frame.Show?.Score;
        var pulse = score?.Pulse(frame.Time) ?? default;
        // In uno schermo stretto la camera si sposta di meno e guarda più verso la casa, che altrimenti resterebbe fuori.
        float wide = Math.Min(1, shape * 9 / 16);
        constants.Rhythm = new(pulse.X * force * Math.Min(1, level * 2.5f), level * force, pulse.Y, (score?.PanAt(frame.Time) ?? 0) * wide - .36f * (1 - wide));
    }

    /// <summary>I secondi di ciò che si muove da sé: quelli del brano, tranne che nello sfondo del desktop. Una partitura li può rallentare.</summary>
    static double Air(in FrameInput frame) => frame.Own?.Air ?? frame.Time - (frame.Show?.Lost(frame.Time) ?? 0);
    static float Force(in FrameInput frame) => frame.Own?.Force ?? 1;

    static EffectPass KindOf(Effect layer) => Effects.Find(layer.Kind)!.Pass;

    /// <summary>I livelli morbidi dietro o davanti al testo, uno sull'altro in una superficie piccola. Falso se non ce ne sono.</summary>
    bool DrawSoft(Effect[] layers, bool front, in FrameInput frame, FrameConstants constants, int width, int height)
    {
        bool any = false;
        foreach (var layer in layers)
        {
            if (layer.Front != front || Effects.Find(layer.Kind) is not { Pass: EffectPass.Soft } kind) continue;
            if (!any)
            {
                int scale = frame.Quality.FieldScale;
                bool fine = Array.Exists(layers, l => Effects.Find(l.Kind)!.Fine);
                var veil = Fit(ref _veil, width, height, fine ? Math.Max(1, scale / 2) : scale, Format.Half4, false);
                gpu.SetTexture(7, null);
                gpu.SetTarget(veil.Target, veil.Width, veil.Height);
                gpu.Clear(veil.Target);
                any = true;
            }
            SetLayer(ref constants, layer, frame, 0);
            constants.LayerA.X = kind.Index;
            gpu.SetConstants(constants);
            gpu.Draw(Pass.Soft);
        }
        return any;
    }

    void SetLayer(ref FrameConstants constants, Effect layer, in FrameInput frame, float extra)
    {
        constants.LayerA = new(0, layer.Amount * Force(frame), layer.Opacity * Math.Min(1, Force(frame) * 2) * (_moment.Now == Moment.Still ? 1 : Math.Min(1.3f, Airy)), layer.Depth);
        constants.LayerB = new((float)Air(frame) * layer.Speed * frame.Quality.Pace, layer.Angle * MathF.PI / 180, layer.Size, layer.Density + extra);
        constants.LayerC = Effects.Tone(layer);
    }

    /// <summary>I livelli fatti di particelle, dietro o davanti al testo.</summary>
    void DrawLayers(Effect[] layers, bool front, in FrameInput frame, FrameConstants constants)
    {
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i].Front != front || Effects.Find(layers[i].Kind) is not { Pass: EffectPass.Motes } kind) continue;
            int count = (int)MathF.Ceiling(kind.Count * layers[i].Density * Share(frame) * Math.Min(1, Force(frame) * 2));
            if (count == 0) continue;
            SetLayer(ref constants, layers[i], frame, 0);
            (constants.LayerA.X, constants.LayerB.W) = (kind.Index, i + 1);
            gpu.SetConstants(constants);
            gpu.Draw(Pass.Dust, count);
        }
    }

    /// <summary>Le particelle proprie dello stile.</summary>
    void DrawMotes(Look look, in FrameInput frame, FrameConstants constants)
    {
        int kind = look.Pick(P.Motes);
        float density = kind switch { 0 => 0, 3 => 1.8f, 4 => 1.2f, 5 => .28f, 6 => .8f, 7 => .16f, 8 => .22f, 9 => .10f, _ => 1 };
        int count = (int)(MostMotes * density * look[P.MotesAmount] * Share(frame) * Force(frame));
        if (count == 0) return;
        constants.LayerA = new(kind, look[P.MotesLight] * (frame.Own?.Light ?? 1), 1, .5f);
        constants.LayerB = new((float)Air(frame) * look[P.MotesSpeed], 0, look[P.MotesSize], 0);
        gpu.SetConstants(constants);
        gpu.Draw(Pass.Dust, count);
    }

    static float Share(in FrameInput frame) => frame.Quality.Motes * (frame.Reduce > 0 ? .4f : 1);

    /// <summary>Superficie di lavoro ridotta di un certo fattore; si ricrea solo quando cambia misura o formato.</summary>
    Texture Fit(ref Texture? texture, int width, int height, int scale, Format format, bool mips)
    {
        (width, height) = (Math.Max(1, width / scale), Math.Max(1, height / scale));
        if (texture != null && texture.Width == width && texture.Height == height && texture.Format == format && texture.Mips == mips) return texture;
        texture?.Dispose();
        return texture = gpu.CreateTexture(width, height, format, mips: mips);
    }

    static void Drop(ref Texture? texture) { texture?.Dispose(); texture = null; }

    // ------------------------------------------------------------ testo e copertina

    void DrawText(SceneSheet sheet, Look look, ulong seed, double time, FrameConstants constants)
    {
        // Le scritte hanno colori loro: luce emessa e sfumatura seguono la frase, mai la scena.
        (_, constants.Tint, constants.LightA) = look.Ink(sheet.Plan.View.Clear); constants.Gradient = look[P.Gradient];
        constants.Tilt = new Vector2(look[P.TiltX], look[P.TiltY]) * (MathF.PI / 180);
        float beat = constants.Audio.X, reflection = look[P.Reflection];
        if (reflection > 0 && sheet.Plan.Kind is not (SceneKind.Echo or SceneKind.List))
        {
            constants.Mirror = sheet.Plan.Bottom + (.018f + look[P.MoveY]) * constants.Size.Y;
            constants.MirrorAlpha = reflection * .55f;
            gpu.SetConstants(constants);
            sheet.Draw(gpu, look, seed, time, beat, _scratch);
            constants.Mirror = 0;
        }
        gpu.SetConstants(constants);
        sheet.Draw(gpu, look, seed, time, beat, _scratch);
    }

    /// <summary>Dove sta la barra audio in questo istante, e quanto si vede.</summary>
    (Spot Spot, Waves Waves, Plan? Card, float Opacity) Swell(Show show, Look look, in FrameInput frame, in ViewSpec view, in Stage stage, Vector2 origin)
    {
        float name = 0;
        var card = PlanOf(show, Show.CardScene);
        if (view.Compact && card != null) foreach (var item in card.Items) name = Math.Max(name, Math.Max(item.Right - card.Center.X, card.Center.X - item.Left));
        var spot = new Spot(show, look, view, stage, _titled, _titled ? _bar : 0, name, frame.Time, Cover is { } c ? (c.Center + origin, c.Half) : null);
        var waves = spot.With(look);
        return (spot, waves, card, waves.Opacity * (frame.Sound?.Presence ?? 1) * float.Lerp(.45f, 1, frame.Life) * (1 - (frame.Own?.Rest ?? 0)) * (view.Compact ? _fade : 1));
    }

    /// <summary>La barra audio, dietro alla copertina e al testo.</summary>
    /// <param name="origin">Dove comincia la zona di copertina e testo, se la barra invece occupa tutta l'immagine.</param>
    void DrawWaves(Show show, Look look, in FrameInput frame, in ViewSpec view, in Stage stage, FrameConstants constants, Vector2 origin)
    {
        var (spot, waves, card, opacity) = Swell(show, look, frame, view, stage, origin);
        if (opacity <= 0) return;
        int kind = look.Pick(P.Wave);
        bool behind = Waves.Behind(look) && !view.Compact, flashes = frame.Quality.Flashes;
        constants.WaveBox = new(waves.Center, waves.Half.X, waves.Half.Y);
        constants.WaveFx = new(kind, opacity, waves.Edge, look[P.WaveForce]);
        // Dietro alle parole la luce ha un tetto, che si alza quando nessuno canta. Con la protezione dai lampi lo hanno tutte le figure grandi.
        bool paper = constants.Paper > 0;
        float most = behind || kind >= Waves.Hills && !flashes ? paper ? behind ? .27f : .20f : flashes ? .35f : .24f : 0;
        // Ingrandita o accesa oltre il normale occupa più schermo: con la protezione la sua luce scende un poco.
        float beyond = flashes || most == 0 ? 0 : Math.Clamp(Math.Max(look[P.WaveSize], Math.Max(look[P.WaveForce], look[P.WaveLight])) * 2 - 2, 0, 1);
        most = float.Lerp(most, paper ? .42f : .15f, beyond);
        if (behind) most = float.Lerp(most, Legible(look, paper), Sung(show, frame.Time, view.Rows));
        constants.WaveMore = new(look.Pick(P.WaveMove), look[P.WaveLight], most, waves.Square);
        constants.Urban.X = look.Pick(P.WaveTint);
        (constants.LayerB, constants.LayerC) = (default, default);
        if (!behind && Waves.Steady(look, view.Compact, show.Lyrics.Lines.Length > 0))
        {
            // In primo piano insieme al testo: piena dove sta da sola, con lo stesso tetto alla luce soltanto dove passa dietro alla zona delle parole.
            (constants.LayerB.Z, constants.LayerB.W) = (view.Compact ? -1 : Legible(look, paper), Sung(show, frame.Time, view.Rows));
            // La zona è la colonna del testo per tutta l'altezza: le parole possono arrivare quasi ai bordi, e lì il tetto deve essere già pieno.
            float edge = view.Height * .06f, across = view.Width * stage.Share / 2 + edge;
            Vector2 from = new(view.Compact ? view.Inset : stage.Text.X - across, -edge), to = new(view.Compact ? view.Width : stage.Text.X + across, stage.Floor < view.Height ? stage.Floor : view.Height + edge);
            Vector2 middle = ((from + to) / 2 - waves.Center) / waves.Half, half = (to - from) / 2 / waves.Half;
            constants.LayerC = new(middle, half.X, half.Y);
        }
        constants.WaveHole = view.Compact ? default : Hole(show, look, card, frame.Time, waves, origin);
        // I disegni che scorrono corrono con il suono: senza suono restano dove sono.
        constants.LayerB.X = (float)(frame.Sound?.Phase ?? Air(frame)) * frame.Quality.Pace * (!flashes && kind is 1 or 2 or Waves.Horizon ? .45f : 1);
        if (!view.Compact) (Bar, _spot) = ((waves.Center, waves.Half), spot);
        if (frame.Sound is { } sound)
        {
            var heard = flashes ? sound.Recent : sound.Calm;
            // Grande e con la protezione: tra il colpo e la calma la differenza si riduce, perché si vede già di più.
            for (int i = 0; i < Sound.Count; i++) constants.Heard[i] = Vector4.Lerp(heard[i], sound.Even, beyond * .45f) * frame.Life;
            constants.LayerA = new(flashes ? 0 : 1, sound.Even.X * frame.Life, sound.Even.Y * frame.Life, sound.Even.Z * frame.Life);
            constants.LayerB.Y = sound.Struck(!flashes) % 512;
            (constants.HitsA, constants.HitsB) = (new(Ago(0), Ago(1), Ago(2), Ago(3)), new(Ago(4), Ago(5), Ago(6), Ago(7)));
            float Ago(int hit) => sound.Ago(hit, !flashes);
        }
        gpu.SetConstants(constants);
        gpu.Draw(Pass.Wave);
    }

    /// <summary>
    /// Quanta luce può avere ciò che sta dietro alle parole perché si leggano: 4,5 a 1 con il colore del testo e 3 a 1 con l'accento, che è solo delle parole grandi,
    /// con un piccolo margine. Sui fondi chiari è invece la luce che deve restare.
    /// </summary>
    static float Legible(Look look, bool paper)
    {
        static float Light(Vector3 c) => .2126f * MathF.Pow(c.X, 2.2f) + .7152f * MathF.Pow(c.Y, 2.2f) + .0722f * MathF.Pow(c.Z, 2.2f);
        float text = Light(look.Color(P.Text)) + .05f, accent = Light(look.Color(P.Accent)) + .05f;
        return paper ? Math.Clamp(Math.Max(text * 5, accent * 3.5f) - .05f, .42f, .85f) : Math.Clamp(Math.Min(text / 4.8f, accent / 3.2f) - .05f, .012f, .085f);
    }

    /// <summary>Quanto si sta cantando: 0 in mezzo a una parte senza voce, 1 mentre c'è testo.</summary>
    static float Sung(Show show, double time, int rows)
    {
        var (from, to) = show.Silence(time, rows);
        return time <= from ? 1 : 1 - (float)Math.Clamp(Math.Min((time - from) / 1.2, (to - time) / .8), 0, 1);
    }

    /// <summary>Titolo e artista, sotto la copertina o nel cartello iniziale: attorno a quelle righe la barra si apre, dovunque sia. In frazioni del suo riquadro.</summary>
    Vector4 Hole(Show show, Look look, Plan? card, double time, in Waves waves, Vector2 origin)
    {
        var plan = _titled ? _badge?.Plan : card;
        if (plan == null || plan.Items.Length == 0) return default;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue, open = 1;
        foreach (var item in plan.Items) (left, top, right, bottom) = (Math.Min(left, item.Left), Math.Min(top, item.Top), Math.Max(right, item.Right), Math.Max(bottom, item.Bottom));
        // Anche l'avanzamento, che sta sotto alle righe, deve restare libero.
        if (_titled && look.Pick(P.PropBar) == 1) (right, bottom) = (Math.Max(right, Cover?.Half.X ?? right), Math.Max(bottom, (_bar + .06f) * _badgeFor.Half));
        // Le righe sotto la copertina sono scritte rispetto al suo centro, il cartello rispetto allo schermo.
        Vector2 middle = new((left + right) / 2, (top + bottom) / 2), half = new((right - left) / 2, (bottom - top) / 2);
        if (_titled)
        {
            var (sin, cos) = MathF.SinCos(plan.Turn);
            middle = plan.Center + new Vector2(middle.X * cos - middle.Y * sin, middle.X * sin + middle.Y * cos) * plan.Zoom;
            half = new Vector2(half.X * Math.Abs(cos) + half.Y * Math.Abs(sin), half.X * Math.Abs(sin) + half.Y * Math.Abs(cos)) * plan.Zoom;
            open = plan.Opacity;
        }
        else
        {
            var (from, to) = show.Window(Show.CardScene, _view.Rows, _view.Compact);
            open = (float)Math.Clamp(Math.Min((time - from) / .6, (to - time) / .8), 0, 1);
        }
        if (open <= 0) return default;
        return new((middle + origin - waves.Center) / waves.Half, half.X * open / waves.Half.X, half.Y * open / waves.Half.Y);
    }

    /// <summary>Le righe con titolo e artista sotto la copertina, in pixel. Nullo se non ci sono.</summary>
    internal (float Left, float Top, float Right, float Bottom)? Badge
    {
        get
        {
            if (!_titled || _badge?.Plan is not { Items.Length: > 0 } plan) return null;
            return (plan.Center.X + plan.Items.Min(i => i.Left), plan.Center.Y + plan.Items.Min(i => i.Top), plan.Center.X + plan.Items.Max(i => i.Right), plan.Center.Y + plan.Items.Max(i => i.Bottom));
        }
    }

    /// <summary>Altezza della scena nell'ultimo fotogramma, senza la striscia della barra audio: le posizioni della copertina sono frazioni di questa.</summary>
    public float Floor { get; private set; }
    /// <summary>Dove è stata disegnata la barra audio nell'ultimo fotogramma, in pixel. Nullo se non si vede.</summary>
    public (Vector2 Center, Vector2 Half)? Bar { get; private set; }
    Spot _spot;

    /// <summary>Tutto ciò da cui dipende il posto della barra in un fotogramma: serve a sapere dove andrebbe con altri valori, senza ridisegnare.</summary>
    readonly record struct Spot(Show Show, Look Look, ViewSpec View, Stage Stage, bool Titled, float Foot, float Name, double Time, (Vector2 Center, Vector2 Half)? Cover)
    {
        public Waves With(Look look) => Waves.At(Show, look, View, Stage, Titled, Foot, Name, Time, Cover);
    }

    /// <summary>I valori delle due posizioni che portano il centro della barra il più vicino possibile a un punto: serve a trascinarla.</summary>
    public (float X, float Y) Reach(Vector2 target)
    {
        if (Bar == null) return default;
        var spot = _spot;
        return (Find(P.WaveX, c => c.X - target.X), Find(P.WaveY, c => c.Y - target.Y));

        float Find(P id, Func<Vector2, float> past)
        {
            // La posizione cresce sempre con il cursore, quindi basta dimezzare l'intervallo.
            float low = Params.Of(id).Min, high = Params.Of(id).Max;
            for (int i = 0; i < 12; i++)
            {
                var patch = new Patch();
                patch.Set(id, (low + high) / 2);
                if (past(spot.With(spot.Look.With(patch)).Center) > 0) high = (low + high) / 2; else low = (low + high) / 2;
            }
            return (low + high) / 2;
        }
    }

    /// <param name="ahead">Quanto si vede la barra di avanzamento: a brano finito non serve più.</param>
    void DrawProp(Look look, FrameConstants constants, double time, bool compact, float ahead)
    {
        if (look[P.PropMirror] > 0 && !compact)
        {
            var mirrored = constants;
            (mirrored.PropLight.W, mirrored.PropLight.X, mirrored.PropLook.W) = (1, 0, 0);
            gpu.SetConstants(mirrored);
            gpu.Draw(Pass.Prop);
        }
        float bar = constants.PropLook.W;
        constants.PropLook.W = 0;
        gpu.SetConstants(constants);
        gpu.Draw(Pass.Prop);
        if (bar > 0 && ahead > 0)
        {
            constants.PropLook.Y *= ahead;
            // La barra resta dritta come le scritte, anche se la copertina è inclinata.
            (constants.PropLook.W, constants.PropFx.X, constants.PropFx.Y) = (bar, 9, 0);
            gpu.SetConstants(constants);
            gpu.Draw(Pass.Prop);
        }
        if (_titled) _badge?.Draw(gpu, look, 0, time, 0, _scratch);
    }

    internal static int PropOf(Look look, in RenderOptions options)
    {
        if (!options.Prop) return 0;
        if (!options.Compact) return look.Pick(P.Prop);
        return look.Pick(P.OverProp) == 0 ? 0 : look.Pick(P.Prop) is > 0 and var kind ? kind : Params.Sleeve;
    }

    /// <summary>Contenuto dell'overlay. Un brano a elenco, lì, diventa un karaoke di tre frasi.</summary>
    static int Rows(Show? show, Look look, in RenderOptions options) => !options.Compact ? 0 : look.Pick(P.OverLayout) is > 0 and var rows ? rows : show?.Lists == true ? 2 : 0;

    /// <summary>Immagine dietro la scena: la foto scelta, se lo sfondo è una foto e c'è, altrimenti la copertina.</summary>
    static Texture? Wall(in FrameInput frame, Look look) => look.Pick(P.Backdrop) == Params.BackImage ? frame.Photo ?? frame.Art : frame.Art;

    /// <summary>Prepara titolo, artista e barra sotto la copertina, e centra l'insieme sul posto scelto.</summary>
    void PlaceBadge(Show? show, Look look, Stage stage, Pose pose, ref FrameConstants constants)
    {
        int prop = look.Pick(P.Prop), rows = look.Pick(P.PropText);
        bool bar = look.Pick(P.PropBar) == 1;
        if (show == null || rows == 0 && !bar) { _badge?.Dispose(); _badge = null; _badgeFor = default; return; }
        var extent = Stage.Extent(prop);
        if (_badgeFor != (stage.Half, prop, rows, stage.Stacked))
        {
            _badge?.Dispose();
            var plan = Composer.Badge(rows > 0 ? show.Title : "", rows > 1 ? show.Artist : "", extent * stage.Half, stage.Stacked, look, text);
            _badge = plan.Items.Length == 0 ? null : new SceneSheet(gpu, text, plan);
            (_badgeFor, _bar) = ((stage.Half, prop, rows, stage.Stacked), plan.Bottom / Math.Max(1, stage.Half));
        }
        constants.PropLook.W = bar ? _bar : 0;
        var (sin, cos) = MathF.SinCos(constants.PropLook.X);
        float lift = (_bar - extent.Y) / 2 * stage.Half * pose.Zoom;
        (constants.PropBox.X, constants.PropBox.Y) = (constants.PropBox.X + sin * lift, constants.PropBox.Y - cos * lift);
        if (_badge == null) return;
        _badge.Plan.Center = new(constants.PropBox.X, constants.PropBox.Y);
        (_badge.Plan.Turn, _badge.Plan.Zoom, _badge.Plan.Opacity) = (constants.PropLook.X, pose.Zoom, constants.PropLook.Y);
    }

    static FrameConstants Constants(in FrameInput frame, Look look, in RenderOptions options, in Stage stage, in Pose pose, int prop, int width, int height, in ViewSpec view, bool effects)
    {
        ulong seed = frame.Show?.Seed ?? 0;
        float time = (float)Air(frame), react = look[P.Beat] * (frame.Own is { } own ? frame.Life * (1 - own.Rest) : 1), shortSide = Math.Min(width, height);
        var audio = frame.Audio?.At(frame.Time) ?? new Vector4(0, 0, 0, .5f);
        audio = new(audio.X * react, audio.Y * react, audio.Z * react, audio.W);
        var camera = options.Compact ? default : Motion.Camera(Air(frame), seed) * look[P.Camera];
        float half = options.Compact ? height * .40f : stage.Half * pose.Zoom * (1 + .03f * audio.Y);
        // Velocità di rotazione diversa per oggetto: un vinile fa 33 giri al minuto, un cristallo è quasi fermo.
        float spin = (float)(frame.Own?.Spin ?? frame.Time) * look[P.PropSpin] * prop switch { 1 or 3 => 1.9f, 2 => 3.49f, 4 => 2.6f, 6 => .55f, _ => .8f };
        var (ground, extent) = (look.Color(P.Base), Stage.Extent(prop));
        return new FrameConstants
        {
            // La grana e i riflessi non rallentano con la regia: rinfrescata piano, la grana si vedrebbe andare a scatti.
            Size = new(width, height), Time = (float)(Air(frame) + (frame.Show?.Lost(frame.Time) ?? 0)), Seed = seed % 997 * .1f,
            Base = ground, LightA = look.Color(P.LightA) * Math.Min(1, 1 - look[P.BackMix]), LightB = look.Color(P.LightB) * Math.Min(1, 1 + look[P.BackMix]), Dust = look.Color(P.Spark), Tint = look.Color(P.Spark),
            Grain = look[P.Grain] * .15f, Vignette = look[P.Vignette], DustScale = shortSide / 1080f, Camera = camera,
            Shadow = options.Compact ? look[P.OverShadow] : options.Background ? look[P.Shadow] : Math.Max(.45f, look[P.Shadow]),
            Backdrop = look.Pick(P.Backdrop), BackLight = look[P.BackLight] * (frame.Own?.Light ?? 1), BackTime = time * look[P.BackSpeed], BackScale = look[P.BackScale], BackBlur = look[P.BackBlur],
            Paper = options.Background && Look.Luma(ground) > .5f ? 1 : 0,
            Bloom = effects && options.Background ? look[P.Bloom] : 0, PhotoLight = look[P.PhotoLight], Gradient = look[P.Gradient],
            Audio = audio,
            FxA = effects ? new(look[P.Aberration], look[P.Scanlines], look[P.Glitch], look[P.Liquid]) : default,
            FxB = effects ? new(look[P.EdgeBlur], frame.Quality.Flashes ? look[P.Flash] * MathF.Pow(audio.X, 3) * .30f : 0, look[P.Flare], options.Background ? 1 : 0) : default,
            PropBox = options.Compact ? new(height * .52f, height * .5f, half, spin)
                : new(stage.Prop.X + (pose.Shift.X - camera.X * 1.4f) * view.Width, stage.Prop.Y + (pose.Shift.Y - camera.Y * 1.4f) * view.Height, half, spin),
            PropFx = new(prop, look[P.PropTilt] * MathF.PI / 180 + pose.Yaw, look[P.PropShine], frame.Progress),
            PropLook = new(look[P.PropTurn] * MathF.PI / 180, look[P.PropOpacity] * pose.Opacity, look[P.PropRound], 0),
            PropLight = new(look[P.PropShadow], look[P.PropGlow], look[P.PropMirror], 0),
            PropSize = new(extent.X, extent.Y, look.Pick(P.Palette), 0),
            Urban = new(options.Background && look.Pick(P.Backdrop) == Params.BackCity && look[P.Skyline] > 0 ? look[P.Skyline] : -look[P.Duo], look[P.Lamp], options.Background && frame.Art != null ? look[P.Phantom] : 0, look[P.Dusk]),
            Printed = new(look.Pick(P.Print), look[P.PrintMix], effects && options.Background ? look[P.Halation] : 0, look[P.Relief]),
            Picture = Describe(frame.Art), Photo = Describe(options.Background ? Wall(frame, look) : null) with { W = look.Pick(P.PhotoMove) },
        };

        static Vector4 Describe(Texture? image) => image == null ? new(1, 0, 0, 0) : new((float)image.Width / image.Height, 1, MathF.Log2(Math.Max(image.Width, image.Height)), 0);
    }
    /// <summary>Costruisce le frasi che stanno per servire e libera quelle uscite di scena.</summary>
    void Update(Show show, double time)
    {
        for (int i = _ready.Count - 1; i >= 0; i--)
            if (!Needed(show, _ready[i].Scene, time)) { _ready[i].Sheet.Dispose(); _ready.RemoveAt(i); }

        double soon = time + Composer.Lead + Prepare;
        int last = show.Lyrics.IndexAt(soon), echo = LyricSheet.IndexAt(show.Lyrics.Second, soon);
        // Un elenco con una pausa davanti compare prima dell'attacco della sua frase: si guarda anche quella dopo. Dopo un salto in mezzo a frasi brevissime
        // quella che si canta può essere più indietro di due: si parte sempre da lei e dalla precedente.
        for (int scene = Math.Max(0, Math.Min(last - 2, show.Lyrics.IndexAt(time) - 1)); scene <= Math.Min(last + 1, show.Lyrics.Lines.Length - 1); scene++) Ensure(show, scene, time);
        for (int i = Math.Max(0, echo - 1); i <= echo; i++) Ensure(show, Show.EchoScene(i), time);
        Ensure(show, Show.CardScene, time);
    }

    void Ensure(Show show, int scene, double time)
    {
        if (!Needed(show, scene, time)) return;
        foreach (var (existing, _) in _ready) if (existing == scene) return;
        _ready.Add((scene, new SceneSheet(gpu, text, show.Compose(scene, _view, text))));
    }

    bool Needed(Show show, int scene, double time)
    {
        if (scene == Show.CardScene && _titled) return false;
        var (from, to) = show.Window(scene, _view.Rows, _view.Compact);
        return to > from && time >= from - Prepare && time <= to;
    }

    /// <summary>La frase già composta per questa superficie, se è pronta: serve all'editor per sapere dove sono le parole.</summary>
    /// <param name="show">Lo spettacolo a cui deve appartenere: appena il testo cambia, le frasi pronte sono ancora quelle di prima.</param>
    public Plan? PlanOf(Show show, int scene)
    {
        if (show != _show) return null;
        foreach (var (existing, sheet) in _ready) if (existing == scene) return sheet.Plan;
        return null;
    }

    /// <summary>Istante del brano in cui servirà un altro fotogramma: quello attuale se qualcosa si sta muovendo.</summary>
    public static double NextActivity(Show? show, double time, in RenderOptions options)
    {
        if (options.Background) return time;
        if (show == null) return double.MaxValue;
        if (PropOf(show.Base, options) > 0) return time;
        int rows = Rows(show, show.Base, options);
        if (Waves.Steady(show.Base, options.Compact, show.Lyrics.Lines.Length > 0)) return time;
        double next = Waves.In(show.Base, options.Compact, show.Lyrics.Lines.Length > 0) ? show.Silence(time, rows).From : double.MaxValue;
        if (next <= time) return time;
        var (cardFrom, cardTo) = show.Window(Show.CardScene, 0, options.Compact);
        bool fixedCard = cardTo == double.MaxValue;
        if (cardTo > cardFrom && time <= (fixedCard ? cardFrom + 3 : cardTo)) return Math.Max(time, cardFrom);

        var second = show.Lyrics.Second;
        int line = show.Lyrics.IndexAt(time + Composer.Lead), echo = LyricSheet.IndexAt(second, time + Composer.Lead);
        for (int i = Math.Max(0, line - 2); i <= line; i++) if (time <= show.Window(i, rows).To) return time;
        if (line + 1 < show.Lyrics.Lines.Length) next = Math.Min(next, show.Window(line + 1, rows).From);
        if (echo >= 0 && time <= show.Window(Show.EchoScene(echo)).To) return time;
        return echo + 1 < second.Length ? Math.Min(next, show.Window(Show.EchoScene(echo + 1)).From) : next;
    }

    /// <summary>Righe di servizio in alto a sinistra: diagnostica e brevi avvisi.</summary>
    public void SetNote(string? note, int height)
    {
        _note?.Dispose();
        _note = null;
        if (string.IsNullOrEmpty(note)) return;
        var font = new FontSpec("Bahnschrift", 400, false, 4);
        float size = MathF.Max(13, height * .016f), y = size;
        var items = new List<PlanItem>();
        foreach (var line in note.Split('\n'))
        {
            if (line.Length > 0) items.Add(new PlanItem { Text = line, Font = font, Box = text.Measure(line, font), Size = size, X = size * 1.2f, Y = y, Order = items.Count });
            y += size * 1.4f;
        }
        _note = new SceneSheet(gpu, text, new Plan { Kind = SceneKind.Note, View = new(0, 0, true), Items = [.. items] });
    }

    /// <summary>Libera le frasi pronte: a brano finito non servono più.</summary>
    void Quiet()
    {
        foreach (var (_, sheet) in _ready) sheet.Dispose();
        _ready.Clear();
        _backs.Clear();
    }

    public void Forget()
    {
        Quiet();
        _badge?.Dispose();
        _badge = null;
        _badgeFor = default;
        Drop(ref _field); Drop(ref _pane); Drop(ref _veil); Drop(ref _scene); Drop(ref _glow);
    }

    public void Dispose()
    {
        Forget();
        _note?.Dispose();
    }
}
