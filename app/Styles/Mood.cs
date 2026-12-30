using System.Text;
using Strofa.Lyrics;

namespace Strofa.Styles;

/// <summary>Come si sente un brano nell'insieme.</summary>
enum Feeling { Plain, Sad, Tender, Fierce, Bright, Dark, Dreamy }

/// <summary>
/// Lo stato d'animo di un testo, stimato qui sul computer contando parole ricorrenti in otto lingue. È un indizio, non comprensione: ironia, negazioni e
/// immagini le sfuggono. Per questo conta solo il testo intero, mai una parola da sola, e quando gli indizi sono pochi o si contraddicono dice «nessuno».
/// </summary>
/// <param name="Main">Quello che prevale; <see cref="Feeling.Plain"/> se nessuno prevale davvero.</param>
/// <param name="Second">Quello che lo accompagna, se c'è.</param>
/// <param name="Weights">Quanto pesa ognuno, da 0 a 1, nell'ordine di <see cref="Feeling"/>.</param>
sealed record Mood(Feeling Main, Feeling Second, float[] Weights)
{
    public static readonly Mood None = new(Feeling.Plain, Feeling.Plain, new float[7]);
    public float this[Feeling f] => Weights[(int)f];

    /// <summary>Come si dice nel pannello.</summary>
    public static string Name(Feeling f) => f switch { Feeling.Sad => "malinconico", Feeling.Tender => "intimo", Feeling.Fierce => "energico", Feeling.Bright => "luminoso", Feeling.Dark => "oscuro", Feeling.Dreamy => "sognante", _ => "neutro" };

    // Radici: una parola conta se comincia così. Con «=» davanti deve essere proprio quella. Le voci in giapponese, cinese e coreano si cercano ovunque nella riga.
    static readonly (Feeling Feeling, string Words)[] Roots =
    [
        (Feeling.Sad, """
            lacrim piang pianto trist malincon nostalg solitud =solo =sola rimpian addio mancav =manchi =manca =perso =persa =perdo dolor soffr ferit abbandon cener vuoto =spento =spenta
            tear =tears cry cried crying =sad sadness sorrow lonel =alone goodbye farewell =miss missing =lost losing hurt hurting pain =painful broken regret =gone grief mourn ache aching =blue empty heartbreak =fade fading
            lagrim llor trist soledad =solo =sola adios extran perdid dolor sufr rot[oa] vacio olvid saudad chor sozinh sofr
            larme pleur tristess solitud =seul =seule adieu regret perdu douleur souffr brise
            tranen wein traurig einsam allein abschied verlor schmerz vermiss leer
            涙 泣 悲し 寂し 淋し 孤独 さよなら さようなら 別れ 失 切な 痛 哭 眼泪 淚 寂寞 傷 伤 눈물 슬픈 슬프 외로 이별 그리워
            """),
        (Feeling.Tender, """
            =amo =ami =amore =amor cuore =baci =bacio baciam abbracc carezz tenerezz =dolce dolcezz innamor =insieme vicino =pelle sospir
            =love =loved =lover =loving =heart =hearts kiss =hold holding =darling =honey =sweet sweeter tender gentle caress embrac =together =baby =forever =yours beside whisper
            =amor =quiero besos =beso =besar corazon abraz carici =juntos dulc =querer enamor coracao beij carinh
            =amour =coeur bais embrass doux douce tendr caress ensembl
            =liebe herz kuss kuss =zusammen zartlich umarm
            愛 恋 好き 大好き 抱き キス 君と あなたと 爱 喜欢 拥抱 吻 사랑 좋아 안아 입맞
            """),
        (Feeling.Fierce, """
            rabbia =odio =guerra combatt lott =sangue spacc distrugg brucia bruci fuoco =forte =corri correre urla =grido gridar =rivolta potere =armi pugn
            =fight fighting =war =wars warrior =blood =burn burning =fire =rage anger =hate =kill killer =destroy =break =smash =scream screaming =power =run running =riot =gun =guns =hell =bang =crash =hustle =money =beat =drift
            guerra pelea luch sangre quem fuego rabia =odio grit romp poder dinero
            guerre =sang brul =feu =rage haine crier casser pouvoir
            krieg kampf =blut brenn feuer =wut hass schrei macht
            戦 闘 血 燃え 炎 叫 怒 壊 殺 走れ 战 火焰 싸워 불타 피 소리쳐
            """),
        (Feeling.Bright, """
            =sole sorris =rido ridere feste =festa ball[oai] danz estat =felice felici gioia =luce liber[oai] =vola volare allegr =cantare
            =sun sunshine sunny smile smiling laugh happy happiness =joy =dance dancing =party summer shine shining =bright =free freedom =fly flying celebrat =tonight =alive =golden =paradise
            =sol sonr ri[sr]a fiest bail verano feliz alegr =luz libre vuel sorri =festa danc verao
            soleil sourir =rire =fete dans[eoa] =ete heureu joie lumier libre =vole
            sonne lach lachel party tanz sommer glucklich freud =frei licht
            太陽 笑 踊 夏 光 輝 自由 飛 嬉し 楽し 幸せ 阳光 快乐 跳舞 태양 웃 춤 행복 빛나
            """),
        (Feeling.Dark, """
            =buio =ombra =ombre =notte fantasm =morte =morto =morire diavol demon inferno =nero =nera paura incub mostr =tomba veleno =sepolt oscur
            =dark darkness =shadow =shadows =ghost =ghosts =death =dead =die =dying devil demon =evil =hell =black =fear =nightmare monster =grave =poison =blood =haunt haunted =creature terror =beast =scared =bones midnight
            oscur sombra fantasm muert diablo demon infiern =negr miedo pesadill monstr tumba venen medo morte escur
            =noir =noire ombre fantom =mort diable demon enfer peur cauchemar monstre tombe poison
            dunkel schatten geist =tod =tot teufel damon holle angst albtraum monster grab
            闇 影 幽霊 死 悪魔 地獄 怖 黒 怪物 墓 黑暗 恶魔 地狱 鬼 어둠 그림자 죽 악마 지옥 두려
            """),
        (Feeling.Dreamy, """
            sogn stell[ae] =luna =cielo =nuvol =mare =onde =oceano infinit univers eterni =vento silenzi =neve galass fluttu
            dream dreaming =star =stars =moon moonlight =sky =skies cloud =clouds =ocean =sea =waves infinite universe eternal =wind silence =snow galaxy floating =float =drifting =heaven =space =angel =angels
            suen sonar estrell =luna =cielo =nube =nubes =mar =olas infinit univers viento silenci sonh estrel nuvem ceu
            reve etoil =lune =ciel nuage =mer =vagues infini univers vent silence
            traum stern =mond himmel wolke =meer unendlich =wind stille schnee
            夢 星 月 空 雲 海 風 宇宙 永遠 雪 静か 梦 星星 月亮 天空 꿈 별 달빛 하늘 구름 바다
            """),
    ];

    static readonly Lexicon Words = new(7, Roots.Select(r => ((int)r.Feeling, r.Words)));

    /// <param name="title">Titolo del brano: conta quanto tre frasi, perché chi lo ha scritto l'ha scelto per dire di che cosa parla.</param>
    public static Mood Of(LyricSheet lyrics, string title)
    {
        var (score, roots, words) = Words.Count(lyrics, title);
        if (words < 1) return None;

        var weights = Array.ConvertAll(score, s => (float)Math.Clamp(s / words / .10, 0, 1));
        var order = Enumerable.Range(1, 6).OrderByDescending(i => weights[i]).ToArray();
        bool Sure(int i) => weights[i] >= .16f && roots[i] >= 2;
        // Due stati d'animo quasi alla pari non sono un errore: il primo comanda, il secondo sfuma.
        var main = Sure(order[0]) ? (Feeling)order[0] : Feeling.Plain;
        return new(main, main != Feeling.Plain && Sure(order[1]) && weights[order[1]] > .55f * weights[order[0]] ? (Feeling)order[1] : Feeling.Plain, weights);
    }
}
