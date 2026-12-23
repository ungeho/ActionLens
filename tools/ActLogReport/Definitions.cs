namespace ActLogReport;

/// <summary>効果の量がログのどの行に出るか。</summary>
enum TechniqueKind { PersonalHot, GroundHot, DirectHeal, Damage }

/// <param name="ActionIds">ログに出うるアクションID。妖精の技は、実行側のIDだけを入れる(命令側は数えない)。</param>
/// <param name="StatusIds">tick を結び付けるステータスID。</param>
/// <param name="OwnBoosts">その技自身が付ける被回復上昇。</param>
/// <param name="Potency">レベルごとの、説明文の値(2026.11.25)。</param>
/// <param name="WindowSeconds">発動から、tick を探す秒数。</param>
/// <param name="HealsSelfByAttack">攻撃の自己回復。ログでは、回復の効果が攻撃対象の行に出る。</param>
/// <param name="JobPotency">値がジョブでも変わる技だけに指定する(ジョブ、レベルの順)。指定があれば Potency より優先する。</param>
sealed record Technique(
    string Key, string Name, TechniqueKind Kind, uint[] ActionIds, uint[] StatusIds, uint[] OwnBoosts,
    Func<int, double?> Potency, double WindowSeconds, Func<int, int, double?>? JobPotency = null, bool HealsSelfByAttack = false);

static class Definitions
{
    public const uint AsylumBoost = 1912, PhysisBoost = 2621;

    public static readonly Technique[] Techniques =
    [
        new("regen", "リジェネ", TechniqueKind.PersonalHot, [137], [158, 1330], [], lv => lv >= 85 ? 250 : 200, 22),
        new("asylum", "アサイラム", TechniqueKind.GroundHot, [3569], [739, 1911], [AsylumBoost], _ => 100, 34),
        new("cure", "ケアル", TechniqueKind.DirectHeal, [120], [], [], lv => lv >= 85 ? 500 : 450, 0),
        new("tetra", "テトラグラマトン", TechniqueKind.DirectHeal, [3570], [], [], _ => 700, 0),
        new("physis2", "ピュシスII", TechniqueKind.PersonalHot, [24302], [2620], [PhysisBoost], _ => 130, 20),
        new("kerachole", "ケーラコレ", TechniqueKind.PersonalHot, [24298], [2938], [], lv => lv >= 78 ? 100 : null, 20),
        new("druochole", "ドルオコレ", TechniqueKind.DirectHeal, [24296], [], [], _ => 600, 0),
        new("ixochole", "イックソコレ", TechniqueKind.DirectHeal, [24299], [], [], _ => 400, 0),
        new("soil", "野戦治療の陣", TechniqueKind.GroundHot, [188], [298, 1944, 2637], [], lv => lv >= 78 ? 100 : null, 25),
        new("whisper", "光の囁き", TechniqueKind.PersonalHot, [803], [315], [], _ => 80, 26),
        new("blessing", "フェイブレッシング", TechniqueKind.DirectHeal, [16544], [], [], _ => 320, 0),
        new("indom", "不撓不屈の策", TechniqueKind.DirectHeal, [3583], [], [], _ => 400, 0),
        new("lustrate", "生命活性法", TechniqueKind.DirectHeal, [189], [], [], _ => 600, 0),
        new("seraphism", "セラフィズム", TechniqueKind.PersonalHot, [37014], [3884, 3885], [], _ => 100, 32),
        new("clemency", "クレメンシー", TechniqueKind.DirectHeal, [3541], [], [], _ => 1000, 0),
        new("secondwind", "内丹", TechniqueKind.DirectHeal, [7541], [], [], _ => null, 0, SecondWind),
        new("vercure", "ヴァルケアル", TechniqueKind.DirectHeal, [7514], [], [], _ => 350, 0),
        new("salted", "ソルトアース", TechniqueKind.Damage, [3639], [749, 3036], [], _ => 50, 22),
        new("doton", "土遁の術", TechniqueKind.Damage, [2270, 18880], [501, 3187], [], lv => lv == 100 ? 80 : null, 25),
        new("aurora", "オーロラ", TechniqueKind.PersonalHot, [16151], [1835, 2065], [], _ => 300, 22),
        // 速度の計測で、同じ装備の「速度の効かない直接効果」の基準にする。比だけを使うので、レベルで変わる威力は持たない。
        new("brutalshell", "ブルータルシェル(自己回復)", TechniqueKind.DirectHeal, [16139], [], [], _ => null, 0, HealsSelfByAttack: true),
        new("hardslash", "ハードスラッシュ", TechniqueKind.Damage, [3617], [], [], _ => null, 0),
        new("flamethrower", "フレイムスロアー", TechniqueKind.Damage, [7418], [1205, 1455], [], _ => 120, 13),
    ];

    /// <summary>内丹の回復力。Lv94 から、近接と遠隔物理の一部のジョブだけ 800 になる(2026.11.25 の説明文の条件分岐)。</summary>
    static double? SecondWind(int job, int level) =>
        level >= 94 && job is (2 or 4 or 20 or 22 or 23 or 29 or 30 or 31 or 34 or 38 or 39 or 41) ? 800 : 500;

    /// <summary>説明文に継続回復の意味があるステータス(2026.11.25 の Status シートから抽出)。重なりの検出に使う。</summary>
    public static readonly HashSet<uint> HotStatuses =
    [
        138, 150, 158, 184, 237, 274, 276, 279, 315, 415, 479, 495, 526, 648, 690, 835, 836, 897, 956, 989, 1008, 1014,
        1180, 1197, 1223, 1230, 1247, 1263, 1330, 1431, 1586, 1687, 1835, 1868, 1874, 1879, 1888, 1920, 2030, 2036, 2038,
        2042, 2065, 2070, 2108, 2495, 2598, 2617, 2620, 2641, 2676, 2681, 2695, 2705, 2792, 2862, 2938, 3037, 3099, 3189,
        3230, 3300, 3367, 3492, 3637, 3683, 3752, 3753, 3854, 3880, 3885, 3891, 3894, 3900, 3904, 3952, 3957, 3986, 3987,
        4191, 4232, 4246, 4270, 4573, 4587, 4841, 5355, 5394,
    ];

    /// <summary>説明文が回復量の増減に触れるステータス(同上)。増減の向きや大きさは判定しない。</summary>
    public static readonly HashSet<uint> HealModifiers =
    [
        35, 36, 72, 87, 102, 159, 172, 181, 187, 191, 238, 282, 317, 323, 373, 422, 498, 540, 541, 623, 629, 677, 693, 697,
        726, 791, 907, 933, 955, 1011, 1046, 1063, 1099, 1114, 1192, 1202, 1207, 1306, 1329, 1635, 1638, 1728, 1828, 1872,
        1875, 1892, 1912, 1978, 2072, 2093, 2170, 2171, 2178, 2484, 2498, 2520, 2610, 2611, 2621, 2622, 2627, 2707, 2710,
        2718, 2896, 2928, 2929, 3090, 3091, 3104, 3171, 3240, 3241, 3261, 3785, 3888, 3898, 3943, 3965, 3984, 4111, 4117,
        4168, 4169, 4226, 4249, 4250, 4280, 4402, 4482,
    ];

    static readonly Dictionary<int, string> Jobs = new()
    {
        [1] = "剣術士", [2] = "格闘士", [3] = "斧術士", [4] = "槍術士", [5] = "弓術士", [6] = "幻術士", [7] = "呪術士",
        [19] = "ナイト", [20] = "モンク", [21] = "戦士", [22] = "竜騎士", [23] = "吟遊詩人", [24] = "白魔道士", [25] = "黒魔道士",
        [26] = "巴術士", [27] = "召喚士", [28] = "学者", [29] = "双剣士", [30] = "忍者", [31] = "機工士", [32] = "暗黒騎士",
        [33] = "占星術師", [34] = "侍", [35] = "赤魔道士", [36] = "青魔道士", [37] = "ガンブレイカー", [38] = "踊り子",
        [39] = "リーパー", [40] = "賢者", [41] = "ヴァイパー", [42] = "ピクトマンサー", [43] = "魔獣使い",
    };

    public static string JobName(int job) => Jobs.GetValueOrDefault(job, $"ジョブ{job}");

    /// <summary>ロールボーナスの5区分。対象外のジョブは null。</summary>
    public static string? RoleOf(int job) => job switch
    {
        1 or 3 or 19 or 21 or 32 or 37 => "タンク",
        6 or 24 or 28 or 33 or 40 => "ヒーラー",
        2 or 4 or 20 or 22 or 29 or 30 or 34 or 39 or 41 => "近接",
        5 or 23 or 31 or 38 => "遠隔物理",
        7 or 25 or 26 or 27 or 35 or 42 => "遠隔魔法",
        _ => null,
    };
}
