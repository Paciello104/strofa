using System.Globalization;
using Strofa.Prove;

// Prove del programma. Ogni comando stampa valori misurati e restituisce 0 solo se tutti i controlli passano.
// Ctrl+Alt+O e Ctrl+Alt+L restano alla Strofa che si sta usando davvero.
Strofa.App.Shortcuts = false;
return args switch
{
    ["genera", var folder] => Do(() => Song.Write(folder)),
    ["logica"] => Logic.Run(),
    ["modifiche"] => Editing.Run(),
    ["configurazioni"] => Keeping.Run(),
    // colori: quelli presi dalla copertina, chi vince sulle scelte a mano, che cosa resta nelle configurazioni salvate
    ["colori"] => Hues.Run(),
    // casuali <brano> [parte]: una composizione nuova a ogni ascolto, e tutto ciò che non deve farla cambiare. 1 generatore e profili, 2 lettori, 3 programma intero
    ["casuali", var audio] => Chance.Run(audio, 0),
    ["casuali", var audio, var part] => Chance.Run(audio, int.Parse(part)),
    // identita: artista, album e brano restano riconoscibili a ogni ascolto; le scelte a mano vincono
    ["identita"] => Identity.Run(),
    // andamento: le parti di un brano e la luce che le segue. tipografia: nessuna parola persa, sovrapposta o spezzata, in ogni composizione e lingua
    ["andamento"] => Course.Run(),
    ["tipografia"] => Lettering.Run(),
    ["andamento", var folder] => Course.Listen(folder),
    // font: la libreria privata, dai file alla configurazione salvata. Il selettore si prova con "pannello ... 11"
    ["font"] => Fonts.Run(),
    // Un controllo per ogni difetto corretto: non serve scheda video, DirectWrite, rete o audio.
    ["regressioni"] => Regressions.Run(0),
    ["regressioni", var block] => Regressions.Run(int.Parse(block)),
    // Ogni pagina del pannello fotografata per intero
    ["album", var audio, var folder, var w, var h, var scale, .. var stops] => Panel.Album(audio, folder, int.Parse(w), int.Parse(h), float.Parse(scale, CultureInfo.InvariantCulture), stops),
    ["pannello", var audio, var folder] => Panel.Run(audio, folder, 0),
    ["pannello", var audio, var folder, var part] => Panel.Run(audio, folder, int.Parse(part)),
    ["suono", var wav] => Sound.Precision(wav),
    ["deriva", var wav, var minutes] => Sound.Drift(wav, double.Parse(minutes, CultureInfo.InvariantCulture)),
    ["segnale", var path, var seconds, var rate] => Do(() => Song.WriteSignals(path, int.Parse(seconds), int.Parse(rate))),
    ["windows"] => Sessions.Run(),
    // ascolto <lettore> <secondi di attesa> <secondi di misura>: aspetta che si prema play e misura la sincronizzazione con il suono vero
    ["ascolto", var player, var wait, var seconds] => Listening.Run(player, double.Parse(wait), double.Parse(seconds)),
    // analisi <brano> <brano muto>: costo della lettura dell'audio, una volta e con dieci cambi rapidi di file
    ["analisi", var song, var quiet] => Analysis.Run(song, quiet),
    // bordi [parte]: che cosa arriva ai bordi dell'immagine con il suono al massimo. 1 testo a schermo, 2 testo nell'overlay, 3 barra a schermo, 4 barra nell'overlay, 5 misure vere, 6 copertina con titolo
    ["bordi"] => Edges.Run(0),
    ["bordi", var part] => Edges.Run(int.Parse(part)),
    ["bordi", var part, var slice] => Edges.Run(int.Parse(part), int.Parse(slice)),
    ["bordi", var part, var slice, var of] => Edges.Run(int.Parse(part), int.Parse(slice), int.Parse(of)),
    ["onde"] => Swell.Run(),
    // forme: le forme della barra audio, i movimenti, il posto lasciato al titolo e i lampi
    ["forme"] => Swell.Shapes(),
    // corsa: dove va la barra audio mentre il cursore della posizione passa da un capo all'altro
    ["corsa"] => Swell.Travel(),
    // mixer <wav> <da> <secondi>: suona davvero un tratto del file e controlla che le onde lo seguano
    ["mixer", var wav, var from, var seconds] => Swell.Mixer(wav, double.Parse(from, CultureInfo.InvariantCulture), double.Parse(seconds, CultureInfo.InvariantCulture)),
    // strumentale <wav>: il programma intero con un lettore esterno finto che suona davvero un brano senza testo
    ["strumentale", var wav] => Swell.Instrumental(wav),
    // dinamica <cartella di brani>: senza suonarli, controlla che la barra sia alta nei tratti forti e bassa in quelli piani
    ["dinamica", var folder] => Swell.Dynamics(folder),
    // livello <lettore> <secondi>: come si muovono le onde con ciò che un lettore vero sta suonando adesso
    ["livello", var player, var seconds] => Swell.Live(player, double.Parse(seconds, CultureInfo.InvariantCulture)),
    // rete <brano di prova> [parte]: schermi in rete locale, solo sull'indirizzo di questo PC. 1 regole e tempi, 2 server, 3 programma intero
    ["rete", var example] => Remote.Run(0, example),
    ["rete", var example, var part] => Remote.Run(int.Parse(part), example),
    // pagine <cartella> [parte]: le pagine vere in Edge senza finestra. 1 associazione e comandi, 2 tempi su 36 eventi, 3 interruzioni della rete, 4 rete instabile, 5 attese lunghe
    ["pagine", var folder] => Remote.Browsers(folder, 0),
    ["pagine", var folder, var part] => Remote.Browsers(folder, int.Parse(part)),
    // assenza <cartella>: il telefono bloccato e senza rete per oltre cinque minuti. Dura sei minuti e mezzo
    ["assenza", var folder] => Remote.Long(folder),
    // confronto <brano di prova> <cartella>: lo stesso istante sul desktop e su una TV
    ["confronto", var audio, var folder] => Remote.Compare(audio, folder),
    // vero <Strofa.exe> <cartella> [Strofa.exe precedente]: il programma pubblicato, dal clic sul pannello alle pagine in Edge, con i consumi
    ["vero", var exe, var folder] => Remote.Published(exe, folder, null),
    ["vero", var exe, var folder, var old] => Remote.Published(exe, folder, old),
    // dalvivo <Strofa.exe> <cartella> <brano> [parte]: il programma vero con un lettore finto, comandato da fuori. 1 avvio, 2 visualizzatore e schermi, 3 accessibilità, 4 sequenze da riguardare
    ["dalvivo", var exe, var folder, var audio] => Live.Check(exe, folder, audio, 0),
    ["dalvivo", var exe, var folder, var audio, "a parte"] => Walls.Beside(exe, folder, audio),
    ["dalvivo", var exe, var folder, var audio, var part] => Live.Check(exe, folder, audio, int.Parse(part)),
    // sfondo sonda <x> <y> <larghezza> <altezza> <secondi>: sul desktop vero, un rettangolo di un colore dietro alle icone, per pochi secondi
    ["sfondo", "sonda", var x, var y, var w, var h, var seconds] => Walls.Probe(int.Parse(x), int.Parse(y), int.Parse(w), int.Parse(h), double.Parse(seconds, CultureInfo.InvariantCulture)),
    // sfondo [parte]: lo sfondo animato, su un desktop finto. 1 regole e immagini, 2 la vita di una scena, 3 schermi e desktop, 4 risparmio, 5 lettore esterno
    // sfondo vero <Strofa.exe> <brano>: il programma pubblicato su un desktop di Windows separato e invisibile, con Esplora risorse finta
    ["sfondo", "vero", var exe, var audio] => Walls.Isolated(exe, audio),
    // sfondo desktop <Strofa.exe>: sul desktop vero, dodici secondi, solo numeri. Nessun clic e nessun tasto
    ["sfondo", "desktop", var exe] => Walls.OnDesktop(exe, "Main"),
    ["sfondo", "desktop", var exe, var where] => Walls.OnDesktop(exe, where),        // Main, Second, All
    // sfondo durata <Strofa.exe> <minuti> <misure.csv>: un brano ogni pochi secondi, con pause e cambi rapidi, sul desktop separato
    ["sfondo", "durata", var exe, var minutes, var log] => Walls.Long(exe, double.Parse(minutes, CultureInfo.InvariantCulture), log),
    // sfondo memoria [brani]: dove va la memoria mentre i brani si susseguono, vista da dentro
    // sfondo riposo <brani>: la memoria nello stesso stato di riposo, ogni 40 brani
    ["sfondo", "riposo", var songs] => Walls.Rests(int.Parse(songs)),
    ["sfondo", "memoria", var songs] => Walls.Memory(int.Parse(songs)),
    ["sfondo"] => Walls.Run(0),
    ["sfondo", var part] => Walls.Run(int.Parse(part)),
    ["video"] => Film.Run(),
    ["filmato", var path] => Do(() => Film.Write(path, 1280, 720)),
    // online "titolo|artista|secondi"... : interroga davvero LRCLIB e stampa solo esito e conteggi, mai il testo
    ["online", .. var songs] => Do(() => Online.Run(songs)),
    ["raccogli", var list, var folder] => Artworks.Gather(list, folder),
    ["incorporata", var file] => Artworks.Inside(file),
    ["somiglianze", var folder] => Artworks.Alikes(folder),
    ["copertine"] => Artworks.Run(0),
    ["copertine", var part] => Artworks.Run(int.Parse(part)),
    ["gpu", var lyrics] => Cost.Run(lyrics),
    ["gpu", "linguaggi", var lyrics] => Cost.Worlds(lyrics),
    // partitura [parte]: i preset con una linea del tempo. 1 riconoscimento, versioni, modifiche e tempo, 2 immagini, 3 costo a 2560x1440
    ["partitura"] => Scores.Run(0),
    ["partitura", var part] => Scores.Run(int.Parse(part)),
    ["partitura", "profili", var folder] => Scores.Real(folder),
    ["partitura", "2", var lyrics] => Scores.Run(2, lyrics),
    // partitura misure <nome> <testo>: come si dispongono le frasi vere con un preset scritto per il brano. Solo numeri
    ["partitura", "misure", var key, var lyrics] => Do(() => Scores.Measure(key, lyrics)),
    ["shader", var path] => Do(() => Strofa.Render.Gpu.WriteShaders(path)),
    // calma: quanto si muovono le scene automatiche, dove si legge, se i comandi si leggono
    ["calma"] => Calm.Run(),
    // censimento [impostazioni]: quali sfondi ed effetti escono ascoltando 48 brani inventati di generi diversi
    // sfondi [parte]: sfondi ed effetti scelti da soli. 1 varietà, 2 coerenza col brano, 3 momenti, scelte a mano e aspetti salvati
    ["sfondi"] => Variety.Run(0),
    ["sfondi", "costo", var slice, var of] => Variety.Weight(int.Parse(slice), int.Parse(of)),
    ["sfondi", "attesa", var one, var two] => Variety.Patient(one, two),
    ["sfondi", var part] => Variety.Run(int.Parse(part)),
    ["censimento"] => Variety.Census(null),
    ["censimento", "elenco"] => Variety.List(6),
    ["censimento", var own] => Variety.Census(own),
    // fluidita: il ciclo vero a 2560x1440, fuori schermo: <brano> <secondi> visualizzatore/sfondo/insieme <impostazioni> <rapporto>
    // peso: CPU, scheda video e memoria di overlay e wallpaper: <brano> <secondi> overlay/overlay-pausa/sfondo/insieme <impostazioni> <misura dell'overlay, o 0>
    ["peso", var song, var time, var mode, var settings, var size] => Weight.Run(song, double.Parse(time, CultureInfo.InvariantCulture), mode, settings, size),
    // leggero <brano> <testo> <parte>: 1-4 i fotogrammi che l'overlay salta sono uguali a quelli che avrebbe disegnato, 5 la finestra vera si ferma, si nasconde e torna
    ["leggero", var song, var lyrics, var part] => Light.Run(song, lyrics, int.Parse(part)),
    // composto: quanto lavora Windows per una nostra finestra trasparente: <secondi> <schermo> <larghezza> <altezza> <volte al secondo>
    ["composto", var time, var screen, var w, var h, var rate] => Weight.Composed(double.Parse(time, CultureInfo.InvariantCulture), int.Parse(screen), int.Parse(w), int.Parse(h), double.Parse(rate, CultureInfo.InvariantCulture)),
    // battito: a che ritmo si aggiorna davvero uno schermo: <secondi> <schermo>
    ["battito", var time, var screen] => Weight.Beats(double.Parse(time, CultureInfo.InvariantCulture), int.Parse(screen)),
    ["picchi"] => Weight.Bursts(),
    // fluido: quanti aggiornamenti perde Windows su uno schermo: <secondi> <schermo>
    ["fluido", var time, var screen] => Weight.Smooth(double.Parse(time, CultureInfo.InvariantCulture), int.Parse(screen)),
    ["carico", var time, var layers] => Weight.Heavy(double.Parse(time, CultureInfo.InvariantCulture), int.Parse(layers)),
    ["fluidita", var song, var time, var mode, var settings, var report] => Flow.Run(song, double.Parse(time), mode, settings, report),
    // tocco <brano di prova>: che cosa cambia nell'immagine ogni regolazione: testo, sfondo o copertina
    ["tocco", var audio] => Reach.Table(audio),
    // inerti <brano di prova> <parte>: i comandi che non cambiano niente devono essere quelli che il pannello spiega. 1 sfondi, 2 copertina, particelle ed effetti, 3 testo, 4 scene, frasi e parole, 5 barra audio
    // impronta <cartella> <copia della cartella dei dati>: la prima volta tiene le immagini, poi dice quali aspetti sono cambiati
    ["impronta", var folder, var profiles] => Reach.Imprint(folder, profiles),
    ["tempi"] => Pacing.Table(""),
    ["tempi", "modi", var audio] => Pacing.Modes(audio),
    ["tempi", "controlli"] => Pacing.Hold(),
    ["tempi", "ingressi"] => Pacing.Gait(),
    ["tempi", "frequenze"] => Pacing.Rates(),
    ["tempi", "schermo"] => Pacing.Delivery(),
    ["tempi", "stima", var folder] => Pacing.Guessing(folder),
    ["tempi", "accavallate", var folder] => Pacing.Crossing(folder),
    ["tempi", var folder] => Pacing.Table(folder),
    ["inerti", var audio, var part] => Reach.Dead(audio, int.Parse(part)),
    ["ritmo", var folder] => Tempo.Try(folder),
    ["ritmo", "forme", var folder] => Tempo.Forms(folder, 0),
    ["ritmo", "forme", var folder, var part] => Tempo.Forms(folder, int.Parse(part)),
    ["ritmo", "mixer", var file, var from] => Tempo.Meter(file, double.Parse(from)),
    ["contrasto"] => Pictures.Contrast(0),
    ["contrasto", "ascolti", var slice, var of] => Variety.Legible(int.Parse(slice), int.Parse(of)),
    ["contrasto", "barra"] => Pictures.Behind(),
    ["contrasto", "barra", var slice, var of] => Pictures.Behind(int.Parse(slice), int.Parse(of)),
    ["contrasto", var part, var slice, var of] => Pictures.Contrast(int.Parse(part), int.Parse(slice), int.Parse(of)),
    ["contrasto", var part] => Pictures.Contrast(int.Parse(part)),
    // provini <testo> <png> <larghezza>x<altezza> <colonne> <riduzione> <opzioni comuni> <celle...>
    ["provini", var lyrics, var png, var size, var columns, var shrink, var common, .. var cells] => Do(() => Pictures.Sheet(
        lyrics, png, int.Parse(size.Split('x')[0]), int.Parse(size.Split('x')[1]), int.Parse(columns), int.Parse(shrink), common, cells)),
    _ => Usage(),
};

static int Do(Action action) { action(); return 0; }

static int Usage()
{
    Console.WriteLine("comandi: genera, logica, modifiche, configurazioni, colori, casuali, sfondi, font, regressioni, identita, andamento, tipografia, bordi, forme, corsa, inerti, tocco, copertine, somiglianze, sfondo, analisi, pannello, suono, deriva, segnale, windows, ascolto, onde, ritmo, mixer, strumentale, dinamica, livello, rete, pagine, assenza, confronto, vero, dalvivo, incorporata, calma, video, filmato, online, raccogli, gpu, gpu linguaggi, fluidita, impronta, shader, contrasto, provini");
    return 2;
}

/// <summary>Conta i controlli e ne stampa l'esito.</summary>
sealed class Checks
{
    int _failed, _total;
    public int Failed => _failed;

    public void That(bool ok, string what)
    {
        _total++;
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "ok    " : "ERRORE")} {what}");
    }

    public int Result()
    {
        Console.WriteLine(_failed == 0 ? $"{_total} controlli superati" : $"{_failed} controlli falliti su {_total}");
        return _failed == 0 ? 0 : 1;
    }
}
