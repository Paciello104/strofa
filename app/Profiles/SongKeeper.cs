using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Sync;

namespace Strofa.Profiles;

/// <summary>Che cosa fare delle modifiche non ancora su disco.</summary>
enum Answer { Save, Discard, Cancel }

/// <summary>
/// A che punto sono le modifiche di un brano: nessuna, non ancora su disco (da salvare a mano, o in arrivo da sole), bozza salvata da sola,
/// configurazione fissata con Ctrl+S, bozza nata dopo averla fissata.
/// </summary>
enum DraftState { None, Unsaved, Saving, Draft, Fixed, DraftAfter }

/// <summary>
/// Tiene le modifiche ai brani finché non sono davvero su disco: decide quando scriverle, che cosa resta da parte
/// quando si cambia brano e che cosa succede se la scrittura non riesce.
/// </summary>
sealed class SongKeeper(Store store, Settings settings)
{
    public const double SaveAfter = .8;                   // attesa dopo l'ultima modifica prima di scrivere su disco
    const double FirstRetry = 5, LongestRetry = 300;

    readonly Dictionary<string, SongSession> _drafts = []; // brani usciti di scena con modifiche non salvate
    readonly HashSet<string> _failed = [];
    double _retryAt, _pause = FirstRetry;
    bool _discarded;

    /// <summary>Perché l'ultimo salvataggio non è riuscito. Resta finché ogni modifica non è su disco.</summary>
    public string? Problem { get; private set; }
    /// <summary>Perché l'ultimo testo aperto non si è potuto leggere.</summary>
    public string? Unreadable { get; private set; }
    public SongSession[] Drafts => [.. _drafts.Values];

    public DraftState StateOf(SongSession song) => song.UnsavedSince > 0 ? !settings.AutoSave || _failed.Contains(song.Key) ? DraftState.Unsaved : DraftState.Saving
        : song.Profile.Saved != null ? song.Drifted ? DraftState.DraftAfter : DraftState.Fixed
        : store.HasSong(song.Key) ? DraftState.Draft : DraftState.None;

    // ------------------------------------------------------------ apertura

    /// <summary>
    /// Un brano con il suo profilo e il suo testo, comprese le modifiche che aspettano ancora di essere salvate.
    /// Un file di testo vuoto o sparito non basta: si passa al successivo, senza toccare la scelta scritta nel profilo.
    /// </summary>
    /// <param name="elsewhere">Dove cercare il testo quando il profilo non ne indica uno leggibile, dal più adatto.</param>
    public SongSession Open(Track track, IEnumerable<string?> elsewhere)
    {
        Unreadable = null;
        _drafts.Remove(store.KeyOf(track), out var draft);
        if (draft != null && track.Duration > 1) draft.Profile.Duration = track.Duration;
        if (draft != null && Has(draft.Lyrics)) return Again(track, draft);
        var profile = draft?.Profile ?? store.LoadSong(track, settings);
        foreach (var path in new[] { profile.LyricsPath, store.Previous(profile.LyricsPath) }.Concat(elsewhere))
            if (Read(path) is { } lyrics && Has(lyrics)) return Found(new(store, settings, track, profile, lyrics, null) { LyricsFile = path });
        return Found(new(store, settings, track, profile, new(), null));

        SongSession Found(SongSession song) { if (draft != null) song.Resume(draft); return song; }
    }

    /// <summary>Un brano con un testo già pronto: l'esempio del pannello.</summary>
    public SongSession Open(Track track, LyricSheet lyrics)
        => _drafts.Remove(track.Key, out var draft) ? Again(track, draft) : new(store, settings, track, store.LoadSong(track, settings), lyrics, null);

    SongSession Again(Track track, SongSession draft)
    {
        var song = new SongSession(store, settings, track, draft.Profile, draft.Lyrics, null);
        song.Resume(draft);
        return song;
    }

    static bool Has(LyricSheet lyrics) => lyrics.Lines.Length > 0 || lyrics.Unsynced;

    public LyricSheet? Read(string? path)
    {
        try { return File.Exists(path) ? LyricFile.Load(path) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Unreadable = Store.Explain(error); return null; }
    }

    // ------------------------------------------------------------ salvataggio

    /// <summary>Scrive le modifiche di un brano. Falso se non ci riesce: restano in memoria, e <see cref="Problem"/> dice perché.</summary>
    public bool Save(SongSession song) => Try(song, song.Save);

    /// <summary>Salva la configurazione completa. Se non riesce, il prossimo salvataggio la completa.</summary>
    public bool Keep(SongSession song, WindowPlace? overlay) => Try(song, () => song.Keep(overlay));

    bool Try(SongSession song, Action save)
    {
        if (_discarded) return true;
        try { save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _failed.Add(song.Key);
            (Problem, _retryAt, _pause) = (Store.Explain(error), Qpc.Now + _pause, Math.Min(_pause * 2, LongestRetry));
            return false;
        }
        _failed.Remove(song.Key);
        if (_drafts.GetValueOrDefault(song.Key) == song) _drafts.Remove(song.Key);
        if (_failed.Count == 0) (Problem, _pause) = (null, FirstRetry);
        return true;
    }

    /// <summary>Quando scrivere da sé le modifiche di un brano. Dopo un errore si riprova sempre più di rado, mai a ogni fotogramma.</summary>
    public double Due(SongSession song) => !settings.AutoSave || song.UnsavedSince == 0 ? double.MaxValue : Math.Max(song.UnsavedSince + SaveAfter, _failed.Contains(song.Key) ? _retryAt : 0);

    /// <summary>Salva da sé ciò che è ora di salvare e dice quando ripassare.</summary>
    public double Attend(double now, SongSession? heard, SongSession? shown)
    {
        double next = Math.Min(Tend(heard), shown == heard ? double.MaxValue : Tend(shown));
        if (_drafts.Count > 0) foreach (var draft in Drafts) next = Math.Min(next, Tend(draft));
        return next;

        double Tend(SongSession? song)
        {
            if (song == null) return double.MaxValue;
            if (Due(song) <= now) Save(song);
            return Due(song);
        }
    }

    /// <summary>Un brano esce di scena: le sue modifiche vanno su disco oppure, se non si può o non si vuole, restano da parte.</summary>
    public void Leave(SongSession song)
    {
        if (song.UnsavedSince > 0 && (!settings.AutoSave || !Save(song))) _drafts[song.Key] = song;
    }

    /// <summary>
    /// Del brano in ascolto si è saputa ora la durata, che fa parte della sua chiave. Ciò che si era già modificato passa alla chiave definitiva,
    /// se lì non c'è ancora nulla: non devono nascere due profili per un ascolto solo.
    /// </summary>
    public void Complete(SongSession early, Track track)
    {
        string from = early.Key, to = store.KeyOf(track);
        if (from == to || store.HasSong(to) || _drafts.ContainsKey(to)) { Leave(early); return; }
        try { store.MoveSong(from, to); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Leave(early); return; }
        early.Profile.Key = to;
        if (early.UnsavedSince > 0) _drafts[to] = early;
    }

    /// <summary>La configurazione viene eliminata o sostituita: ciò che si stava modificando prima va al sicuro. Falso se non ci si riesce.</summary>
    public bool Release(string key, params IEnumerable<SongSession?> open)
    {
        foreach (var song in Waiting(open)) if (song.Key == key && !Save(song)) return false;
        return true;
    }

    /// <summary>I brani con modifiche non ancora su disco, tra quelli aperti e quelli messi da parte.</summary>
    public SongSession[] Waiting(params IEnumerable<SongSession?> open) => [.. open.OfType<SongSession>().Concat(_drafts.Values).Distinct().Where(s => s.UnsavedSince > 0)];

    /// <summary>Riprova adesso, su richiesta.</summary>
    public bool Retry(params IEnumerable<SongSession?> open)
    {
        foreach (var song in Waiting(open)) if (_failed.Contains(song.Key)) Save(song);
        return Problem == null;
    }

    /// <summary>Prima di uscire. Vero se si può chiudere: tutto è su disco, oppure chi usa il programma ha scelto di scartare.</summary>
    /// <param name="ask">Domanda da fare quando il salvataggio automatico è spento; riceve quanti brani aspettano.</param>
    /// <param name="failed">Domanda da fare quando la scrittura non riesce; <see cref="Answer.Save"/> significa riprovare.</param>
    public bool Close(IEnumerable<SongSession?> open, Func<int, Answer> ask, Func<string, Answer> failed)
    {
        var waiting = Waiting(open);
        if (waiting.Length == 0) return true;
        var answer = settings.AutoSave ? Answer.Save : ask(waiting.Length);
        while (answer == Answer.Save)
        {
            foreach (var song in waiting) Save(song);
            waiting = Waiting(open);
            if (waiting.Length == 0) return true;
            answer = failed(Problem ?? "");
        }
        return _discarded = answer == Answer.Discard;
    }
}
