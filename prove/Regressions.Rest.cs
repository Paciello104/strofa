using System.Globalization;
using System.Text.RegularExpressions;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Blocco 4: che cosa conta la misura, quando il ciclo dorme, che cosa si dice delle modifiche. Le parti con finestre vere sono in Panel.</summary>
static partial class Regressions
{
    /// <summary>Il primo numero dopo una di queste parole, nel riassunto di una misura.</summary>
    static double Number(string text, string after) => Regex.Match(text, $@"(?:{after}) ([\d.]+)") is { Success: true } m ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : double.NaN;

    /// <summary>Una misura con orologio finto: a ogni giro dice quando, se si è disegnato e se poi si riposa.</summary>
    static string Measured(double seconds, params IEnumerable<(double At, bool Drawn, bool Resting)> ticks)
    {
        var path = Path.Combine(Root, $"misura{++_folders}.txt");
        Directory.CreateDirectory(Root);
        var log = new FrameLog(seconds, path);
        double start = Qpc.Now + 6;                       // il riscaldamento è passato
        log.Tick(start, false, true, 60);
        foreach (var (at, drawn, resting) in ticks) log.Tick(start + at, drawn, resting, 60);
        log.Tick(start + seconds + .001, false, true, 60);
        return File.ReadAllText(path);
    }

    static void Resting(Checks checks)
    {
        const string Drawn = "fotogrammi|cicli disegnati", Gaps = "intervalli tra cicli disegnati di seguito", Late = @"in ritardo \(oltre 1,5 intervalli\)";
        Case(checks, "4.1 Misura: cinque ridisegni isolati sono cinque ridisegni, nessun intervallo e nessun ritardo", () =>
        {
            var text = Measured(10, Enumerable.Range(1, 5).Select(i => (i * 1.0, true, true)));
            return Number(text, Drawn) == 5 && Number(text, Gaps) == 0 && Number(text, Late) == 0;
        });
        Case(checks, "4.1 Misura: una pausa voluta di due secondi in mezzo a un'animazione non è un ritardo", () =>
        {
            var before = Enumerable.Range(1, 60).Select(i => (i / 60.0, true, i == 60));
            var text = Measured(10, before.Concat(Enumerable.Range(1, 60).Select(i => (3 + i / 60.0, true, i == 60))));
            return Number(text, Drawn) == 120 && Number(text, Gaps) == 118 && Number(text, Late) == 0;
        });
        Case(checks, "4.1 Misura: un'attesa di 100 ms mentre qualcosa si muove è un ritardo", () =>
            Number(Measured(10, Enumerable.Range(1, 60).Select(i => ((i <= 30 ? 0 : .1) + i / 60.0, true, i == 60))), Late) == 1);
        Case(checks, "4.1 Misura: a riposo il ciclo si sveglia solo se glielo chiede il programma", () =>
        {
            var log = new FrameLog(30, Path.Combine(Root, "riposo.txt"));
            double now = Qpc.Now, first = log.Next(now);
            log.Tick(now + 5.01, false, true, 60);
            return first is > 4.5 and <= 5 && log.Next(now + 5.01) > 29.9;
        });

        double Wait(bool hidden, bool dirty, double next = Rhythm.Forever, bool playing = false, double panel = Rhythm.Forever, bool watched = false, double save = Rhythm.Forever)
            => Rhythm.Wait(.016, next, panel, hidden, dirty, playing, watched, save);
        Case(checks, "4.2 Pannello ridotto a icona con qualcosa da ridisegnare, brano in pausa: si dorme finché non succede qualcosa", () => Wait(true, true) == Rhythm.Forever);
        Case(checks, "4.2 Pannello visibile con qualcosa da ridisegnare: al prossimo fotogramma", () => Wait(false, true) == .016);
        Case(checks, "4.2 Pannello ridotto a icona: overlay e uscita OBS mantengono il loro ritmo", () => Wait(true, true, next: 0, playing: true) == .016 && Wait(true, true, next: .3, playing: true) == .3 && Wait(true, false, next: 9, playing: true) == .5);
        Case(checks, "4.2 Pannello ridotto a icona: un salvataggio in sospeso sveglia comunque il ciclo", () => Wait(true, true, save: .8) == .8);

        Case(checks, "4.3 Un video di sfondo scorre solo quando si vede, con un secondo di anticipo", () =>
        {
            var desk = new Desk("[00:01.000]prima\n[00:03.000]scena\n[00:20.000]seconda\n[00:23.000]scena\n");
            var song = desk.Open();
            song.Change(() => { song.Active.Look.Set(P.Backdrop, 1); song.PatchOf(EditLevel.Scene, 2, 0).Set(P.Backdrop, Params.BackImage); }, true);
            var show = song.Show;
            double start = show.Lyrics.Lines[2].Start;
            return show.Uses(Params.BackImage) && !show.Shows(Params.BackImage, 2) && show.Shows(Params.BackImage, start - 1.2) && show.Shows(Params.BackImage, start + 1);
        });
        Case(checks, "4.4 Stato delle modifiche: nessuna, bozza salvata da sola, fissata con Ctrl+S, bozza dopo averla fissata", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            bool none = desk.Keeper.StateOf(song) == DraftState.None;
            song.Change(() => song.Profile.OffsetMs = 40); song.Save();
            bool draft = desk.Keeper.StateOf(song) == DraftState.Draft && desk.Keeper.StateOf(desk.Restart()) == DraftState.Draft;
            song = desk.Restart(); desk.Keeper.Keep(song, null);
            bool kept = desk.Keeper.StateOf(song) == DraftState.Fixed && desk.Keeper.StateOf(desk.Restart()) == DraftState.Fixed;
            song = desk.Restart(); song.Change(() => song.Profile.OffsetMs = 60); song.Save();
            return none && draft && kept && desk.Keeper.StateOf(song) == DraftState.DraftAfter && desk.Keeper.StateOf(desk.Restart()) == DraftState.DraftAfter;
        });
        Case(checks, "4.4 Stato delle modifiche: ciò che non è su disco non viene detto salvato", () =>
        {
            var desk = new Desk(Two);
            desk.Settings.AutoSave = false;
            var song = desk.Open();
            song.Change(() => song.Profile.OffsetMs = 40);
            bool unsaved = desk.Keeper.StateOf(song) == DraftState.Unsaved;
            desk.Settings.AutoSave = true;
            bool saving = desk.Keeper.StateOf(song) == DraftState.Saving;
            desk.Keeper.Save(song);
            song.Change(() => song.Profile.OffsetMs = 60);
            desk.Block(); desk.Keeper.Save(song);
            bool failed = desk.Keeper.StateOf(song) == DraftState.Unsaved;
            desk.Unblock(); desk.Keeper.Retry(song);
            return unsaved && saving && failed && desk.Keeper.StateOf(song) == DraftState.Draft;
        });
        Case(checks, "4.4 La guida elenca tanti tasti di composizione quante sono le composizioni", () =>
        {
            var folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "LEGGIMI.md"))) folder = Path.GetDirectoryName(folder);
            return folder != null && File.ReadAllText(Path.Combine(folder, "LEGGIMI.md")).Contains($"`1`-`{Params.Of(P.Layout).Options!.Length - 1}`");
        });
    }
}