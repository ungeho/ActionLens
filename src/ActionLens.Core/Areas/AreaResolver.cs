// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Areas;

/// <summary>分類結果の区分。集計に使う。1つのアクションは1つの区分にだけ入る。</summary>
public enum AreaCategory
{
    /// <summary>形状・発生位置・必要な寸法がすべて分かっている。</summary>
    Classified,

    /// <summary>形状と発生位置は分かるが、必要な寸法の一部が不明。</summary>
    MissingDimension,

    /// <summary>通常の形状では表せない。</summary>
    Special,

    /// <summary>形状または発生位置が不明。</summary>
    Unclassified,
}

/// <summary>補正データの適用状況。</summary>
public enum CorrectionState
{
    /// <summary>補正データがない。</summary>
    None,

    Applied,

    /// <summary>補正データはあるが、現在の有効レベルでは対象外、または未解決事項だけを記録している。</summary>
    NotApplicable,

    /// <summary>補正作成時とゲームデータが違うので適用しなかった。</summary>
    Stale,

    /// <summary>適用すると矛盾するので適用しなかった。</summary>
    Rejected,
}

/// <summary>適用した補正1件。元の値と補正後の値の両方を残す。</summary>
public sealed record AppliedCorrection(string EffectKey, FieldCorrection Correction, string? OriginalValue, string? CorrectedValue);

/// <summary>アクション1件の範囲情報。元データ・補正前の分類・補正後の分類を区別して持つ。</summary>
public sealed record ActionAreaInfo(
    RawActionData Raw,
    AreaEffect DataOnly,
    IReadOnlyList<AreaEffect> Effects,
    CorrectionState CorrectionState,
    IReadOnlyList<AppliedCorrection> Corrections,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> CorrectionErrors)
{
    public AreaEffect Primary => Effects[0];

    public AreaCategory Category
    {
        get
        {
            if (Effects.Any(e => e.Shape == AreaShape.Unknown || e.Origin == EffectOrigin.Unknown))
            {
                return AreaCategory.Unclassified;
            }

            if (Effects.Any(e => e.Shape == AreaShape.Special))
            {
                return AreaCategory.Special;
            }

            return Effects.Any(e => e.MissingFields.Count > 0) ? AreaCategory.MissingDimension : AreaCategory.Classified;
        }
    }
}

/// <summary>ゲームデータの分類結果に補正データを重ねる。</summary>
public sealed class AreaResolver(CorrectionSet corrections)
{
    /// <param name="raw">Action シートの値。</param>
    /// <param name="level">有効レベル(レベルシンク後)。レベル条件付きの補正に使う。</param>
    public ActionAreaInfo Resolve(RawActionData raw, int? level)
    {
        var dataOnly = AreaClassifier.Classify(raw);
        var correction = corrections.Find(raw.ActionId);
        if (correction == null)
        {
            return new(raw, dataOnly, [dataOnly], CorrectionState.None, [], [], []);
        }

        if (!correction.ExpectedRaw.Matches(raw))
        {
            return new(raw, dataOnly, [dataOnly], CorrectionState.Stale, [], correction.Unresolved, []);
        }

        var applicable = correction.Effects.Where(e => e.AppliesAt(level)).ToList();
        if (applicable.Count == 0)
        {
            return new(raw, dataOnly, [dataOnly], CorrectionState.NotApplicable, [], correction.Unresolved, []);
        }

        var applied = new List<AppliedCorrection>();
        var primary = dataOnly;
        var additional = new List<AreaEffect>();
        foreach (var effect in applicable)
        {
            if (effect.Key == AreaEffect.PrimaryKey)
            {
                primary = Apply(dataOnly, effect, applied);
            }
            else
            {
                additional.Add(Apply(new AreaEffect { Key = effect.Key }, effect, applied));
            }
        }

        IReadOnlyList<AreaEffect> effects = [primary, .. additional];
        var errors = effects.SelectMany(e => AreaValidator.Validate(e).Select(message => $"{e.Key}: {message}")).ToList();
        return errors.Count > 0
            ? new(raw, dataOnly, [dataOnly], CorrectionState.Rejected, [], correction.Unresolved, errors)
            : new(raw, dataOnly, effects, CorrectionState.Applied, applied, correction.Unresolved, []);
    }

    private static AreaEffect Apply(AreaEffect original, EffectCorrection correction, List<AppliedCorrection> applied)
    {
        var result = original;
        var shape = correction.Fields.FirstOrDefault(f => f.Field == AreaField.Shape);
        if (shape != null && CorrectionSet.TryReadValue(shape, out var newShape, out _) && (newShape as AreaShape? ?? AreaShape.Unknown) != original.Shape)
        {
            // 形状が変わると寸法の意味も変わる。元の形状の寸法は引き継がない。
            result = new AreaEffect
            {
                Key = original.Key,
                Origin = original.Origin,
                Sources = original.Sources.Where(kv => kv.Key == AreaField.Origin).ToDictionary(),
            };
        }

        var sources = new Dictionary<AreaField, FieldSource>(result.Sources);
        foreach (var field in correction.Fields)
        {
            CorrectionSet.TryReadValue(field, out var value, out _);
            result = field.Field switch
            {
                AreaField.Shape => result with { Shape = value as AreaShape? ?? AreaShape.Unknown },
                AreaField.Origin => result with { Origin = value as EffectOrigin? ?? EffectOrigin.Unknown },
                AreaField.Note => result with { Note = value as AreaNote? ?? AreaNote.None },
                AreaField.RelatedActionId => result with { RelatedActionId = value as uint? },
                AreaField.Radius => result with { Radius = value as float? },
                AreaField.Length => result with { Length = value as float? },
                AreaField.Width => result with { Width = value as float? },
                AreaField.ConeAngle => result with { ConeAngle = value as float? },
                AreaField.InnerRadius => result with { InnerRadius = value as float? },
                AreaField.OuterRadius => result with { OuterRadius = value as float? },
                _ => result,
            };

            if (value == null)
            {
                sources.Remove(field.Field);
            }
            else
            {
                sources[field.Field] = new FieldSource(field.Verification, field.Source, true);
            }

            applied.Add(new AppliedCorrection(original.Key, field, Describe(original, field.Field), Describe(result, field.Field)));
        }

        return result with { Sources = sources };
    }

    private static string? Describe(AreaEffect effect, AreaField field) => field switch
    {
        AreaField.Shape => effect.Shape.ToString(),
        AreaField.Origin => effect.Origin.ToString(),
        AreaField.Note => effect.Note.ToString(),
        AreaField.RelatedActionId => effect.RelatedActionId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => effect.GetDimension(field)?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
    };
}
