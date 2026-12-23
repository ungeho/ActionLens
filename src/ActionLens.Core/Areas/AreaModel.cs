// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Areas;

/// <summary>効果範囲の形状。発生位置(<see cref="EffectOrigin"/>)とは独立に扱う。</summary>
public enum AreaShape
{
    /// <summary>データから判別できない。</summary>
    Unknown,
    SingleTarget,
    Circle,
    Rectangle,
    Cone,
    Donut,

    /// <summary>通常の形状では表せない(移動だけのアクションなど)。<see cref="AreaEffect.Note"/> を参照。</summary>
    Special,
}

/// <summary>効果の発生位置。</summary>
public enum EffectOrigin
{
    Unknown,

    /// <summary>自己中心(使用者に追従、または発動時の使用者の位置)。</summary>
    Self,

    /// <summary>対象中心。</summary>
    Target,

    /// <summary>自分から対象の方向。</summary>
    SelfTowardTarget,

    /// <summary>自分の正面(対象を必要としない)。</summary>
    SelfFront,

    /// <summary>自分の後方。</summary>
    SelfBack,

    /// <summary>発動時の自分の足元に設置される。</summary>
    SelfPlaced,

    /// <summary>地面指定位置。</summary>
    Ground,

    /// <summary>ペットや設置物が基準。</summary>
    PetOrObject,

    /// <summary>特定の効果を付与した味方が中心。</summary>
    LinkedAlly,

    /// <summary>複数箇所。</summary>
    Multiple,
}

/// <summary>特殊な形状の補足。</summary>
public enum AreaNote
{
    None,

    /// <summary>移動先を指定するだけで、範囲効果を持たない。</summary>
    Movement,
}

/// <summary>値を持つ項目。補正と出典は項目単位で管理する。</summary>
public enum AreaField
{
    Shape,
    Origin,
    Radius,
    Length,
    Width,
    ConeAngle,
    InnerRadius,
    OuterRadius,
    Note,
    RelatedActionId,
}

/// <summary>値の検証状態。</summary>
public enum VerificationStatus
{
    /// <summary>根拠が推測にとどまる。</summary>
    Unverified,

    /// <summary>外部の実装・資料による。ゲーム内では未確認。</summary>
    ExternalSource,

    /// <summary>ゲームデータ(Action シート)の値による。</summary>
    GameData,

    /// <summary>実際に効果を発生させる別アクションのゲームデータによる。</summary>
    RelatedActionData,

    /// <summary>ゲーム内の説明文に明記されている。</summary>
    GameDescription,

    /// <summary>ゲーム内で実測した。</summary>
    InGame,
}

/// <summary>1つの値の出典。</summary>
/// <param name="Corrected">補正データで与えた値なら true。</param>
public sealed record FieldSource(VerificationStatus Verification, string Source, bool Corrected)
{
    /// <summary>ゲーム側の根拠がなく、確認が必要な値か。</summary>
    public bool NeedsVerification => Verification is VerificationStatus.Unverified or VerificationStatus.ExternalSource;
}

/// <summary>Action シートの生の値。分類後もそのまま保持する。</summary>
public sealed record RawActionData(
    uint ActionId,
    byte CastType,
    sbyte Range,
    byte EffectRange,
    byte XAxisModifier,
    bool TargetArea,
    bool CanTargetSelf,
    bool CanTargetParty,
    bool CanTargetHostile,
    bool IsPvP);

/// <summary>
/// 1つの効果範囲。1つのアクションは複数の効果範囲を持てる。
/// 寸法が null なら「不明」または「この形状では使わない」。どちらかは <see cref="MissingFields"/> で区別する。
/// </summary>
public sealed record AreaEffect
{
    public const string PrimaryKey = "primary";

    public string Key { get; init; } = PrimaryKey;

    public AreaShape Shape { get; init; }

    public EffectOrigin Origin { get; init; }

    /// <summary>円の効果半径、または扇形の半径(m)。射程ではない。</summary>
    public float? Radius { get; init; }

    /// <summary>長方形の長さ(m)。</summary>
    public float? Length { get; init; }

    /// <summary>長方形の全幅(m)。半幅ではない。</summary>
    public float? Width { get; init; }

    /// <summary>扇形の開き角(度)。中心線から片側ではなく全体の角度。</summary>
    public float? ConeAngle { get; init; }

    /// <summary>ドーナツの内側半径(m)。</summary>
    public float? InnerRadius { get; init; }

    /// <summary>ドーナツの外側半径(m)。</summary>
    public float? OuterRadius { get; init; }

    public AreaNote Note { get; init; }

    /// <summary>実際に効果を発生させる別アクションのID。</summary>
    public uint? RelatedActionId { get; init; }

    /// <summary>項目ごとの出典。</summary>
    public IReadOnlyDictionary<AreaField, FieldSource> Sources { get; init; } = new Dictionary<AreaField, FieldSource>();

    public float? GetDimension(AreaField field) => field switch
    {
        AreaField.Radius => Radius,
        AreaField.Length => Length,
        AreaField.Width => Width,
        AreaField.ConeAngle => ConeAngle,
        AreaField.InnerRadius => InnerRadius,
        AreaField.OuterRadius => OuterRadius,
        _ => null,
    };

    /// <summary>その形状に必要な寸法。</summary>
    public static IReadOnlyList<AreaField> RequiredDimensions(AreaShape shape) => shape switch
    {
        AreaShape.Circle => [AreaField.Radius],
        AreaShape.Rectangle => [AreaField.Length, AreaField.Width],
        AreaShape.Cone => [AreaField.Radius, AreaField.ConeAngle],
        AreaShape.Donut => [AreaField.InnerRadius, AreaField.OuterRadius],
        _ => [],
    };

    /// <summary>必要なのに値が分からない項目。</summary>
    public IReadOnlyList<AreaField> MissingFields
    {
        get
        {
            var missing = new List<AreaField>();
            if (Shape == AreaShape.Unknown)
            {
                missing.Add(AreaField.Shape);
            }

            if (Origin == EffectOrigin.Unknown)
            {
                missing.Add(AreaField.Origin);
            }

            missing.AddRange(RequiredDimensions(Shape).Where(f => GetDimension(f) == null));
            return missing;
        }
    }

    /// <summary>値はあるが、根拠が推測や外部資料にとどまる項目。</summary>
    public IReadOnlyList<AreaField> UnverifiedFields =>
        Sources.Where(kv => kv.Value.NeedsVerification).Select(kv => kv.Key).Order().ToList();
}
