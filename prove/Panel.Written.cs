using Strofa.Lyrics;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>29: il preset scritto per un brano, come lo trova una persona: si annuncia, si spegne, si regola e si ripristina.</summary>
sealed unsafe partial class Panel
{
    void Written()
    {
        var score = Score.Find("neon-memories")!;
        // Un file senza musica, che del brano ha solo titolo, artista e durata; le parole sono inventate.
        string file = Path.Combine(_folder, $"{score.Song.Artists[0]} - {score.Song.Titles[0]}.wav");
        Song.WriteSignals(file, (int)Math.Round(score.Song.Duration), 16000);
        File.WriteAllText(Path.ChangeExtension(file, ".lrc"), Lrc.Write(Scores.Words(score)));
        _app.Settings.Looks = LookChoice.Identity; _app.Settings.Mode = GenerationMode.Adaptive;
        _app.OpenAudio(file); Step(1.2);
        var song = _app.Song!;
        _checks.That(song.Active.Score == score.Key && song.Show.Score == score, "Aprendo il brano il preset si attiva da solo");
        _checks.That(Has("Usa la mia"), "Lo si annuncia, con il modo di tornare alla propria versione");
        Shot("p130-annuncio");
        Click("Usa la mia"); Step(.2);
        _checks.That(song.Active.Score == null, "«Usa la mia» torna alla propria versione");
        string name = $"Preset «{score.Name}»";
        Section("Stile"); Click(name); Step(.2);
        _checks.That(song.Active.Score == score.Key && score.Intact(song.Active), "Personalizza, Stile: l'interruttore lo riaccende");
        _checks.That(!Has("Ripristina il preset"), "Finché non lo si tocca non c'è nulla da ripristinare");
        _app.Player.Seek(66); Step(.5); Shot("p131-preset");
        Section("Sfondo");
        float before = song.Show.LookAt(66)[P.Skyline];
        Slide("Palazzi e finestre accese", .1f);
        float after = song.Show.LookAt(66)[P.Skyline];
        _checks.That(after < before * .5f && song.Show.LookAt(120)[P.Skyline] < after, $"Sfondo: il cursore abbassa tutta la curva delle finestre ({before:0.00} -> {after:0.00}) e la regia resta");
        Shot("p132-regolato");
        Section("Stile"); Click("Ripristina il preset"); Step(.2);
        _checks.That(score.Intact(song.Active) && song.Show.LookAt(66)[P.Skyline] == before, "«Ripristina il preset» lo riporta com'era");
        Key(0x5A); // senza Ctrl non deve succedere nulla
        _checks.That(score.Intact(song.Active), "Una lettera premuta da sola non cambia il preset");
        Click(name); Step(.2);
        _checks.That(song.Active.Score == null && Exists(name), "Spento: torna la propria versione e l'interruttore resta al suo posto");
        Click(name); Step(.2);
        Unfold("Versioni di questo brano"); Step();
        _checks.That(song.Profile.Variants.Count == 2 && _studio.Ui.Nodes.Exists(n => n.Role == Role.Radio && n.Name == score.Name && n.On), "Tra le versioni si riconosce, accanto alla propria");
        Shot("p133-versioni");
        // Saltare nel brano, fermarlo e riprenderlo: la scena torna nel punto giusto.
        _app.Player.Seek(212.6); Step(.3); double at = _app.TimeAt(Sync.Qpc.Now);
        _checks.That(at is > 212 and < 214 && song.Show.LookAt(at)[P.Skyline] > .5f, $"Saltando al ritornello finale la città è subito accesa ({song.Show.LookAt(at)[P.Skyline]:0.00})");
        _app.Player.Seek(206); Step(.3); at = _app.TimeAt(Sync.Qpc.Now);
        _checks.That(song.Show.LookAt(at)[P.Skyline] < .15f, "Tornando indietro alla sospensione è subito spenta");
    }
}
