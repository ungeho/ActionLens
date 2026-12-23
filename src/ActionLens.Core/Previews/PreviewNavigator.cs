// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Previews;

/// <summary>プレビューの縮尺・中心と、印のドラッグの状態。</summary>
/// <remarks>
/// 自動の縮尺は対象の位置から決まるので、毎フレーム求め直すと、動かしている印がカーソルから離れる。
/// ドラッグの間は、縮尺・中心・図の大きさを固定する。離した後も、内容が図に収まっているかぎり変えない。
/// </remarks>
public sealed class PreviewNavigator
{
    private PreviewViewport? view;
    private (float? Span, bool IncludeRange) settings;
    private Vector2 grab;
    private Vector2 pressed;
    private bool moved;

    /// <summary>動かしている印。</summary>
    public PreviewAnchor Dragging { get; private set; }

    /// <summary>最後に使った縮尺と中心。</summary>
    public PreviewViewport? Current => view;

    /// <summary>技や位置を変えたとき。次の <see cref="View"/> で縮尺を決め直す。</summary>
    public void Reset()
    {
        view = null;
        Dragging = PreviewAnchor.None;
    }

    /// <summary>このフレームの縮尺と中心。ドラッグの間は <paramref name="size"/> を使わない。</summary>
    public PreviewViewport View(ActionPreview preview, Vector2 origin, Vector2 size, float? span, bool includeRange)
    {
        if (view != null && Dragging != PreviewAnchor.None)
        {
            return view = view with { Origin = origin };
        }

        var held = settings == (span, includeRange) ? view : null;
        settings = (span, includeRange);
        if (held != null)
        {
            held = held with { Origin = origin, Size = size };

            // 縮尺を固定しているときは、はみ出しても中心を変えない。
            if (span != null || held.Contains(preview, includeRange))
            {
                return view = held;
            }
        }

        return view = PreviewViewport.Fit(preview, origin, size, span, includeRange);
    }

    /// <summary>ボタンを押した位置に印があれば、つかむ。</summary>
    /// <param name="radius">つかめる距離(ピクセル)。</param>
    public void Press(ActionPreview preview, Vector2 mouse, float radius)
    {
        if (view is not { } v)
        {
            return;
        }

        var nearest = preview.Anchors.Select(a => (Anchor: a, At: v.ToScreen(preview.Scene.At(a))))
            .Where(a => Vector2.Distance(a.At, mouse) <= radius).OrderBy(a => Vector2.Distance(a.At, mouse)).FirstOrDefault();
        Dragging = nearest.Anchor;

        // 印の中心からずれた所をつかんでも、押しただけでは動かさず、ずれを保ったまま動かす。
        grab = nearest.At - mouse;
        pressed = mouse;
        moved = false;
    }

    /// <summary>カーソルに合わせて印を動かした後の位置。印は図の外に出さない。</summary>
    public PreviewScene Move(PreviewScene scene, Vector2 mouse)
    {
        moved |= mouse != pressed;
        return view is { } v && moved && Dragging != PreviewAnchor.None
            ? scene.With(Dragging, v.ToGround(Vector2.Clamp(mouse + grab, v.Origin, v.Origin + v.Size)))
            : scene;
    }

    public void Release() => Dragging = PreviewAnchor.None;
}
