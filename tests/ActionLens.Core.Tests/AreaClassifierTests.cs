// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;

namespace ActionLens.Core.Tests;

public class AreaClassifierTests
{
    [Theory]
    [InlineData(25859, AreaShape.SingleTarget, EffectOrigin.Target, null)] // グレアガ
    [InlineData(17, AreaShape.SingleTarget, EffectOrigin.Self, null)] // センチネル
    [InlineData(25860, AreaShape.Circle, EffectOrigin.Self, 8f)] // ホーリガ
    [InlineData(139, AreaShape.Circle, EffectOrigin.Self, 8f)] // ホーリー
    [InlineData(16535, AreaShape.Circle, EffectOrigin.Target, 5f)] // ハート・オブ・ミゼリ
    [InlineData(2890, AreaShape.Circle, EffectOrigin.Target, 5f)] // リコシェット(Range -1)
    [InlineData(3569, AreaShape.Circle, EffectOrigin.Ground, 15f)] // アサイラム
    [InlineData(3573, AreaShape.Circle, EffectOrigin.SelfPlaced, 3f)] // 黒魔紋
    [InlineData(16499, AreaShape.Cone, EffectOrigin.SelfTowardTarget, 12f)] // バイオブラスト
    [InlineData(11402, AreaShape.Cone, EffectOrigin.SelfFront, 8f)] // 火炎放射
    public void Classify_RepresentativeActions(uint id, AreaShape shape, EffectOrigin origin, float? radius)
    {
        var effect = AreaClassifier.Classify(AreaTestData.Raw(id));

        Assert.Equal((shape, origin, radius), (effect.Shape, effect.Origin, effect.Radius));
    }

    [Fact]
    public void Classify_Rectangle_KeepsLengthFullWidthAndRangeSeparate()
    {
        var raw = AreaTestData.Raw(86); // ドゥームスパイク

        var effect = AreaClassifier.Classify(raw);

        Assert.Equal(AreaShape.Rectangle, effect.Shape);
        Assert.Equal(10f, effect.Length);
        Assert.Equal(4, raw.XAxisModifier);
        Assert.Equal(4f, effect.Width); // 乗除せず、そのまま全幅の候補とする
        Assert.Null(effect.Radius);
        Assert.Equal([AreaField.Width], effect.UnverifiedFields); // 全幅という解釈は外部資料による
    }

    [Fact]
    public void Classify_Cone_LeavesAngleUnknown()
    {
        var effect = AreaClassifier.Classify(AreaTestData.Raw(106)); // クイックノック

        Assert.Null(effect.ConeAngle);
        Assert.Equal([AreaField.ConeAngle], effect.MissingFields);
    }

    [Fact]
    public void Classify_Donut_LeavesInnerRadiusUnknown()
    {
        var effect = AreaClassifier.Classify(AreaTestData.Raw(11420)); // 雷電の咆哮

        Assert.Equal(AreaShape.Donut, effect.Shape);
        Assert.Equal(20f, effect.OuterRadius);
        Assert.Equal([AreaField.InnerRadius], effect.MissingFields);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(200)]
    public void Classify_UnsupportedCastType_IsUnknown(byte castType)
    {
        var effect = AreaClassifier.Classify(AreaTestData.MakeRaw(castType, effectRange: 5, x: 4));

        Assert.Equal(AreaShape.Unknown, effect.Shape);
        Assert.Equal(EffectOrigin.Unknown, effect.Origin);
        Assert.Empty(effect.Sources);
    }

    [Fact]
    public void Classify_SingleTargetWithEffectRange_IsNotTreatedAsSingleTarget()
    {
        Assert.Equal(AreaShape.Unknown, AreaClassifier.Classify(AreaTestData.Raw(7418)).Shape);
    }

    [Fact]
    public void Classify_ZeroDimensions_AreMissingNotZero()
    {
        var circle = AreaClassifier.Classify(AreaTestData.MakeRaw(2));
        var rectangle = AreaClassifier.Classify(AreaTestData.MakeRaw(4, range: 10, effectRange: 10));

        Assert.Null(circle.Radius);
        Assert.Equal([AreaField.Radius], circle.MissingFields);
        Assert.Equal([AreaField.Width], rectangle.MissingFields);
    }

    /// <summary>全戦闘ジョブの出力済みデータと、現在のコードの結果が一致することを確認する。</summary>
    [Fact]
    public void Dataset_MatchesCurrentClassification()
    {
        var resolver = new AreaResolver(CorrectionSet.LoadEmbedded());
        Assert.True(AreaTestData.Dataset.Count > 1000);

        Assert.All(AreaTestData.Dataset, kv =>
        {
            var area = resolver.Resolve(AreaTestData.Raw(kv.Key), 100);
            var actual = JsonSerializer.SerializeToElement(area.Effects.Select(EffectDiagnostic.From), ActionDiagnostics.JsonOptions);
            Assert.True(JsonElement.DeepEquals(kv.Value.GetProperty("effects"), actual), $"{kv.Key} の結果が変わった");
            Assert.Equal(kv.Value.GetProperty("category").GetString(), JsonNamingPolicy.CamelCase.ConvertName(area.Category.ToString()));
        });
    }
}
