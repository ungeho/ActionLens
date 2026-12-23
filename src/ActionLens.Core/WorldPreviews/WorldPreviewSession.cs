// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.WorldPreviews;

/// <summary>ワールド上の表示を始められない、または消した理由。</summary>
public enum WorldPreviewStop
{
    None,

    /// <summary>利用者が消した。</summary>
    User,
    NoCharacter,
    AreaChange,
    Combat,
    Duty,
    Pvp,
    Cutscene,
    GroupPose,
    Unconscious,

    /// <summary>街、フィールド、宿屋、ハウジング、兵舎のどれでもない場所。</summary>
    Place,

    /// <summary>画面への変換が Dalamud の結果と合わない。</summary>
    Projection,

    /// <summary>実験的な描画方式を始められない、または続けられない。</summary>
    Renderer,
    Error,
}

/// <summary>ワールド上の表示の描き方。</summary>
public enum WorldBackend
{
    /// <summary>足元の高さの平らな面として、ImGui で画面に重ねる。既定。</summary>
    Overlay,

    /// <summary>実験的。D3D11 で、見えている地面に沿って描く。</summary>
    Surface,
}

/// <summary>その時点の状況。</summary>
/// <param name="Territory">エリアの ID。変わったら、読み込みの状態を見逃していても消す。</param>
public readonly record struct WorldPreviewState(
    bool HasCharacter, bool IsChangingArea, bool InCombat, bool InDuty, bool InPvp, bool InCutscene, bool InGroupPose, bool IsUnconscious,
    uint Territory, bool IsPlaceAllowed)
{
    /// <summary>表示できない理由。表示できるなら <see cref="WorldPreviewStop.None"/>。</summary>
    public WorldPreviewStop Block =>
        !HasCharacter ? WorldPreviewStop.NoCharacter
        : IsChangingArea ? WorldPreviewStop.AreaChange
        : InCombat ? WorldPreviewStop.Combat
        : InPvp ? WorldPreviewStop.Pvp
        : InDuty ? WorldPreviewStop.Duty
        : InCutscene ? WorldPreviewStop.Cutscene
        : InGroupPose ? WorldPreviewStop.GroupPose
        : IsUnconscious ? WorldPreviewStop.Unconscious
        : !IsPlaceAllowed ? WorldPreviewStop.Place
        : WorldPreviewStop.None;

    /// <summary>表示を許す場所か。知らない種類の場所は許さない。</summary>
    /// <param name="intendedUse">TerritoryType シートの TerritoryIntendedUse。</param>
    /// <param name="contentFinderCondition">TerritoryType シートの ContentFinderCondition。コンテンツなら 0 以外。</param>
    /// <remarks>
    /// ContentFinderCondition が 0 のコンテンツもある(ディープダンジョンや PvP の一部)ので、許す種類を並べる。
    /// 0 = 街、1 = フィールド、2 = 宿屋、13 = ハウジングエリア、14 = ハウジングの屋内、30 = 兵舎。
    /// </remarks>
    public static bool IsAllowedPlace(uint intendedUse, uint contentFinderCondition) =>
        contentFinderCondition == 0 && intendedUse is 0 or 1 or 2 or 13 or 14 or 30;
}

/// <summary>ワールド上の表示の、開始と終了。</summary>
/// <remarks>
/// 初期状態は無効で、保存もしない。条件を外れたら「一時停止」ではなく終了し、条件が戻っても、利用者が操作するまで再開しない。
/// </remarks>
public sealed class WorldPreviewSession
{
    private uint territory;

    public bool IsOn { get; private set; }

    /// <summary>最後に消した理由。</summary>
    public WorldPreviewStop LastStop { get; private set; }

    /// <summary>利用者の操作で始める。</summary>
    /// <returns>始められない理由。始めたなら <see cref="WorldPreviewStop.None"/>。</returns>
    public WorldPreviewStop Start(in WorldPreviewState state)
    {
        var block = state.Block;
        IsOn = block == WorldPreviewStop.None;
        LastStop = block;
        territory = state.Territory;
        return block;
    }

    public void Stop(WorldPreviewStop reason)
    {
        if (IsOn)
        {
            IsOn = false;
            LastStop = reason;
        }
    }

    /// <summary>毎フレーム、描く前に呼ぶ。</summary>
    /// <returns>このフレームに描いてよいか。</returns>
    public bool Update(in WorldPreviewState state)
    {
        if (IsOn)
        {
            var block = state.Block;
            if (block == WorldPreviewStop.None && state.Territory != territory)
            {
                block = WorldPreviewStop.AreaChange;
            }

            if (block != WorldPreviewStop.None)
            {
                Stop(block);
            }
        }

        return IsOn;
    }
}
