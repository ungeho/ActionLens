// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;

namespace ActionLens.Core.Tests;

public class CorrectionTests
{
    private const string Meta = "\"reason\":\"r\",\"verification\":\"unverified\",\"source\":\"s\",\"gameVersion\":\"2026.11.25.0000.0000\"";

    private static string Field(string field, string value) => $"{{\"field\":\"{field}\",\"value\":{value},{Meta}}}";

    private static string Effect(string fields, string key = "primary", string extra = "") =>
        $"{{\"key\":\"{key}\",{extra}\"fields\":[{fields}]}}";

    private static string Action(string effects, uint id = 1, int castType = 2, int effectRange = 5) =>
        $"{{\"actionId\":{id},\"nameJa\":\"a\",\"nameEn\":\"a\",\"expectedRaw\":{{\"castType\":{castType},\"range\":0," +
        $"\"effectRange\":{effectRange},\"xAxisModifier\":0,\"targetArea\":false}},\"effects\":[{effects}]}}";

    private static CorrectionSet Parse(params string[] actions) =>
        CorrectionSet.Parse($"{{\"schemaVersion\":1,\"actions\":[{string.Join(",", actions)}]}}");

    private static ActionAreaInfo Resolve(CorrectionSet set, RawActionData raw, int? level = 100) => new AreaResolver(set).Resolve(raw, level);

    [Fact]
    public void Embedded_HasNoIssues_AndAppliesToCurrentData()
    {
        var set = CorrectionSet.LoadEmbedded();

        Assert.Empty(set.Issues);
        Assert.NotEmpty(set.Actions);
        Assert.All(set.Actions, c => Assert.Contains(
            AreaTestData.Resolve(c.ActionId).CorrectionState,
            new[] { CorrectionState.Applied, CorrectionState.NotApplicable }));
    }

    [Fact]
    public void Flamethrower_IsConeWithUnknownAngle()
    {
        var area = AreaTestData.Resolve(7418);

        Assert.Equal((AreaShape.Cone, EffectOrigin.SelfFront, 12f), (area.Primary.Shape, area.Primary.Origin, area.Primary.Radius));
        Assert.Null(area.Primary.ConeAngle);
        Assert.Contains(AreaField.Radius, area.Primary.UnverifiedFields);
        Assert.Equal(AreaCategory.MissingDimension, area.Category);
        Assert.Equal(AreaShape.Unknown, area.DataOnly.Shape);
        Assert.Equal((1, 12), (area.Raw.CastType, area.Raw.EffectRange));
    }

    [Fact]
    public void LiturgyOfTheBell_UsesBellRadiusInsteadOfPlacementValue()
    {
        var area = AreaTestData.Resolve(25862);

        Assert.Equal((AreaShape.Circle, EffectOrigin.PetOrObject, 20f), (area.Primary.Shape, area.Primary.Origin, area.Primary.Radius));
        Assert.Equal(25863u, area.Primary.RelatedActionId);
        Assert.Equal(1, area.Raw.EffectRange);
    }

    [Fact]
    public void CuringWaltz_HasSecondAreaAroundPartner()
    {
        var area = AreaTestData.Resolve(16015);

        Assert.Equal([EffectOrigin.Self, EffectOrigin.LinkedAlly], area.Effects.Select(e => e.Origin));
        Assert.All(area.Effects, e => Assert.Equal(5f, e.Radius));
    }

    [Fact]
    public void DragonsVoice_HasInnerRadiusFromDescription()
    {
        var area = AreaTestData.Resolve(11420);

        Assert.Equal((8f, 20f), (area.Primary.InnerRadius, area.Primary.OuterRadius));
        Assert.Equal(VerificationStatus.GameDescription, area.Primary.Sources[AreaField.InnerRadius].Verification);
        Assert.False(area.Primary.Sources[AreaField.OuterRadius].Corrected);
    }

    [Theory]
    [InlineData(83, 1, CorrectionState.NotApplicable)]
    [InlineData(84, 2, CorrectionState.Applied)]
    public void ArcaneCrest_AdditionalAreaDependsOnEffectiveLevel(int level, int count, CorrectionState state)
    {
        var area = AreaTestData.Resolve(24404, level);

        Assert.Equal(count, area.Effects.Count);
        Assert.Equal(state, area.CorrectionState);
    }

    [Fact]
    public void Applied_RecordsOriginalAndCorrectedValue()
    {
        var area = Resolve(Parse(Action(Effect(Field("radius", "8")))), AreaTestData.MakeRaw(2, effectRange: 5));

        var applied = Assert.Single(area.Corrections);
        Assert.Equal(("5", "8"), (applied.OriginalValue, applied.CorrectedValue));
        Assert.Equal((5f, 8f), (area.DataOnly.Radius, area.Primary.Radius));
    }

    [Fact]
    public void NullValue_MakesFieldUnknown()
    {
        var area = Resolve(Parse(Action(Effect(Field("radius", "null")))), AreaTestData.MakeRaw(2, effectRange: 5));

        Assert.Null(area.Primary.Radius);
        Assert.Equal(AreaCategory.MissingDimension, area.Category);
    }

    [Fact]
    public void ChangingShape_DoesNotCarryOverOldDimensions()
    {
        var area = Resolve(Parse(Action(Effect(Field("shape", "\"rectangle\"")))), AreaTestData.MakeRaw(2, effectRange: 5));

        Assert.Null(area.Primary.Radius);
        Assert.Equal([AreaField.Length, AreaField.Width], area.Primary.MissingFields);
    }

    [Fact]
    public void ChangedGameData_MakesCorrectionStale()
    {
        var area = Resolve(Parse(Action(Effect(Field("radius", "8")))), AreaTestData.MakeRaw(2, effectRange: 6));

        Assert.Equal(CorrectionState.Stale, area.CorrectionState);
        Assert.Equal(6f, area.Primary.Radius);
    }

    [Theory]
    [InlineData("width", "4")] // 円に幅は指定できない
    [InlineData("coneAngle", "90")]
    [InlineData("note", "\"movement\"")]
    public void ValueConflictingWithShape_IsRejected(string field, string value)
    {
        var area = Resolve(Parse(Action(Effect(Field(field, value)))), AreaTestData.MakeRaw(2, effectRange: 5));

        Assert.Equal(CorrectionState.Rejected, area.CorrectionState);
        Assert.NotEmpty(area.CorrectionErrors);
        Assert.Equal(area.DataOnly, area.Primary);
    }

    [Fact]
    public void InnerRadiusNotSmallerThanOuter_IsRejected()
    {
        var set = Parse(Action(Effect(Field("innerRadius", "20")), castType: 10, effectRange: 20));

        Assert.Equal(CorrectionState.Rejected, Resolve(set, AreaTestData.MakeRaw(10, effectRange: 20)).CorrectionState);
    }

    [Fact]
    public void DuplicateAction_IsReported_AndNeitherIsUsed()
    {
        var one = Action(Effect(Field("radius", "8")));
        var set = Parse(one, one);

        Assert.Contains("重複", Assert.Single(set.Issues));
        Assert.Null(set.Find(1));
    }

    public static TheoryData<string> InvalidActions => new()
    {
        Action(Effect(Field("radius", "0"))),
        Action(Effect(Field("radius", "-1"))),
        Action(Effect(Field("radius", "101"))),
        Action(Effect(Field("coneAngle", "361"))),
        Action(Effect(Field("radius", "\"8\""))),
        Action(Effect(Field("shape", "\"hexagon\""))),
        Action(Effect(Field("shape", "2"))),
        Action(Effect(Field("relatedActionId", "0"))),
        Action(Effect(Field("radius", "8") + "," + Field("radius", "9"))),
        Action(Effect(Field("radius", "8")) + "," + Effect(Field("radius", "9"))),
        Action(Effect(Field("radius", "8"), extra: "\"maxLevel\":50,") + "," + Effect(Field("radius", "9"), extra: "\"minLevel\":50,")),
        Action(Effect(Field("radius", "8"), extra: "\"minLevel\":60,\"maxLevel\":50,")),
        Action(Effect(Field("radius", "8").Replace("\"r\"", "\" \""))),
        Action(Effect(Field("radius", "8").Replace("\"s\"", "\"\""))),
        Action(Effect(Field("radius", "8").Replace("2026.11.25.0000.0000", "7.5"))),
        Action(string.Empty),
    };

    [Theory]
    [MemberData(nameof(InvalidActions))]
    public void InvalidAction_IsReported_WithoutAffectingOthers(string invalid)
    {
        var set = Parse(invalid, Action(Effect(Field("radius", "8")), id: 2));

        Assert.NotEmpty(set.Issues);
        Assert.Null(set.Find(1));
        Assert.NotNull(set.Find(2));
    }

    [Fact]
    public void NonOverlappingLevels_AreAllowed()
    {
        var set = Parse(Action(Effect(Field("radius", "8"), extra: "\"maxLevel\":49,") + "," + Effect(Field("radius", "9"), extra: "\"minLevel\":50,")));
        var raw = AreaTestData.MakeRaw(2, effectRange: 5);

        Assert.Empty(set.Issues);
        Assert.Equal((8f, 9f), (Resolve(set, raw, 49).Primary.Radius, Resolve(set, raw, 50).Primary.Radius));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":2,\"actions\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"actions\":[],\"typo\":1}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1,\"actions\":[]}")]
    public void MalformedFile_IsReported_AndNotThrown(string json)
    {
        var set = CorrectionSet.Parse(json);

        Assert.Single(set.Issues);
        Assert.Empty(set.Actions);
    }
}
