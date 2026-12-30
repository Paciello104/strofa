using System.Reflection;
using Strofa.Lyrics;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>28: il linguaggio di un artista e la storia della ricerca del testo, come li trova una persona nel pannello.</summary>
sealed unsafe partial class Panel
{
    void Language(string audio)
    {
        _app.Settings.Looks = LookChoice.Identity; _app.Settings.Mode = GenerationMode.Adaptive;
        _app.OpenAudio(audio); Step(1.2); _app.TogglePlay(); Step(.3);
        var song = _app.Song!;
        Section("Stile"); Wheel(200); Step();
        string first = song.Artist!.World;
        string menu = "menu " + Studio.Ui.Id("linguaggio");
        _checks.That(!song.Artist.Chosen && song.Show.StyleName == first && Look(menu) != null, $"Personalizza, Stile: dice il linguaggio scelto per l'artista ({first})");
        Shot("p120-linguaggio");
        string other = Direction.Worlds.First(w => w.Name != first).Name;
        Click(menu); FromList(other); Step(.2);
        _checks.That(song.Artist!.Chosen && song.Artist.World == other && song.Show.StyleName == other, $"Sceglierne un altro cambia l'artista intero ({song.Show.StyleName})");
        Shot("p121-linguaggio-scelto");
        Click(menu); FromList("Lascia scegliere a Strofa"); Step(.2);
        _checks.That(!song.Artist!.Chosen && song.Show.StyleName == first, "Lasciando scegliere a Strofa torna quello di prima");

        // La storia di una ricerca: senza rete se ne mette una come la lascia il programma.
        object search = typeof(App).GetField("_search", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app)!;
        search.GetType().GetProperty("Note")!.SetValue(search, new SearchNote { Engine = SearchNote.Current, State = SearchState.Found, At = DateTime.UtcNow, Notes = ["Cercato con titolo, artista e durata", "Trovato con tempi per ogni parola"] });
        Section("Testo"); Unfold("Parole e sincronizzazione"); Unfold("Com'è stato trovato"); Step();
        Look("Com'è stato trovato");
        _checks.That(_studio.Ui.Nodes.Exists(n => n.Name == "Com'è stato trovato" && n.On), "Testo: si può sapere com'è stato trovato, senza vederlo di continuo");
        Shot("p122-ricerca");
    }
}
