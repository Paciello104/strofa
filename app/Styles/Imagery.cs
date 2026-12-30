using Strofa.Lyrics;

namespace Strofa.Styles;

/// <summary>Le cose che un testo può nominare e che si possono anche far vedere.</summary>
enum Image { Sea, Rain, Town, Night, Stars, Snow, Fire, Sky, Wood, Peaks, Space, Dusk, Flowers, Wind, Machine, Past }

/// <summary>
/// Di che cosa parla un testo, contando le parole che nominano luoghi e cose. Come per lo stato d'animo è un indizio, non comprensione: «un mare di guai» conta
/// come mare. Per questo una parola detta una volta sola non basta, a meno che non sia nel titolo.
/// </summary>
/// <param name="Weights">Quanto pesa ogni immagine, da 0 a 1, nell'ordine di <see cref="Image"/>.</param>
/// <param name="Words">Quante parole si sono lette: poche o nessuna vuol dire che il testo non dice niente.</param>
sealed record Imagery(float[] Weights, double Words)
{
    public static readonly Imagery None = new(new float[Enum.GetValues<Image>().Length], 0);
    public float this[Image image] => Weights[(int)image];

    static readonly Lexicon Things = new(None.Weights.Length, new (Image Image, string Words)[]
    {
        (Image.Sea, "=mare =mari =onda =onde spiagg ocean scogl =marea =isola =porto =barca =sea =seas =wave =waves beach =shore =tide sailing =harbor =island =coast =mar =ola =olas playa =isla praia =mer =vague =vagues plage =meer =strand welle 海 波 浜 渚 海洋 바다 파도"),
        (Image.Rain, "piov piogg bagnat temporal =rain raining rainy raindrop =storm thunder umbrella lluvia llov chuva chov tormenta =pluie orage =regen gewitter 雨 비가 빗물 빗속"),
        (Image.Town, "=citta =strada =strade =tetti finestr metropol grattaciel =taxi marciapied semafor periferi =city =cities =street =streets =town downtown rooftop =window =windows =train =station subway traffic ciudad =calle =calles cidade =rua =ville =rue =rues =stadt strass 街 駅 都会 城市 도시 거리"),
        (Image.Night, "=notte =notti mezzanott =buio =night =nights midnight =dark darkness =noche =noches =noite =nuit =nuits minuit =nacht 夜 밤"),
        (Image.Stars, "stell[ae] =luna costellaz =cometa =star =stars =moon moonlight starlight constellat estrell =lua estrel etoil =lune sterne =stern =mond 星 月 별 달빛"),
        (Image.Snow, "=neve nevic =gelo ghiacc =inverno =snow snowing snowflake =frost =frozen =ice =winter nieve invierno =hielo =neige =hiver =glace schnee 雪 冬 겨울 눈꽃"),
        (Image.Fire, "=fuoco =fuochi fiamm brucia bruci incend =cenere =brace =fire =fires =flame =flames burning =burn =ashes ember fuego quemar quema =llama =llamas =fogo =feu flamme brul feuer brenn 火 炎 燃 불꽃 불타"),
        (Image.Sky, "=cielo =cieli nuvol =volare =volo =volando =sky =skies cloud =fly flying heaven =nube =nubes volar =ceu nuvem =ciel nuage himmel wolke 空 雲 天空 하늘 구름"),
        (Image.Wood, "=bosco =boschi forest =alberi =albero =foglia =foglie =rami =selva =woods =tree =trees =leaf =leaves jungle bosque arbol =hoja =hojas =foret =arbre =arbres feuille =wald =baum baume 森 木々 숲 나무"),
        (Image.Peaks, "montagn =monte =monti collin =valle =vetta =vette mountain =hill =hills =valley =peak =peaks =river canyon highway montana montanh vallee =berg =berge 山 산을 언덕"),
        (Image.Space, "=spazio galass univers =pianeta =pianeti astronav =orbita =cosmo =space galax planet rocket =orbit gravity cosmic satellite astronaut espacio =espace weltraum 宇宙 銀河 우주"),
        (Image.Dusk, "tramont =alba =sole crepuscol =sera =sere sunset sunrise =sun sunshine =dawn =dusk twilight =evening horizon atardecer =sol amanecer soleil =aube =sonne sonnenunter 夕 朝焼 太陽 노을 태양"),
        (Image.Flowers, "fior[ei] =petali =rosa =rose =giardino primaver flower petal =roses =garden blossom =flor =flores jardin =fleur =fleurs printemps =blume blumen 花 桜 꽃"),
        (Image.Wind, "=vento =brezza =wind =winds =breeze viento =vent 風 风 바람"),
        (Image.Machine, "=neon elettric =digitale macchin =robot =laser =circuito electric =digital machine =wires computer =signal electri 機械 ネオン 电 네온"),
        (Image.Past, "ricord =ieri vecchi ingiallit infanzia nostalg =passato fotografi =foto remember memor[yi] memories yesterday =old childhood photograph =past polaroid recuerd =ayer =viejo =vieja souven =hier enfance erinner =gestern 思い出 昔 懐かし 回忆 추억"),
    }.Select(r => ((int)r.Image, r.Words)));

    public static Imagery Of(LyricSheet lyrics, string title)
    {
        var (score, _, words) = Things.Count(lyrics, title);
        return words < 1 ? None : new(Array.ConvertAll(score, s => s < 2 ? 0 : (float)Math.Clamp(s / words / .04, 0, 1)), words);
    }
}
