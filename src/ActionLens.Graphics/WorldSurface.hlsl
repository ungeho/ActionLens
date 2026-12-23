// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

// 深度から求めた地面の上に、図形を描く。座標は、自分の位置を原点にしたワールド座標(向きはワールドのまま)。
// 自分を原点にするのは、エリアの端の大きな座標で、単精度の誤差を増やさないため。

cbuffer Frame : register(b0)
{
    row_major float4x4 viewProj;
    row_major float4x4 invViewProj;
    float3 eye;
    float lineScale;
    float2 targetSize;
    float2 depthSize;       // 深度テクスチャのうち、描かれている部分のピクセル数
    float2 right;           // 図形の +X の、ワールドでの向き(xz)
    float2 front;           // 図形の +Y の、ワールドでの向き(xz)
    float upBase;           // 描く高さの範囲: 足元から上へ upBase + 距離 * slope まで
    float downBase;         // 下へ downBase + 距離 * slope まで
    float slope;
    float pixelAngle;       // 1ピクセルの角度(画面の中央。端ではこれより小さい)
    float heightCap;        // 高さの範囲の上限
};

static const float HeightFade = 0.3;
static const float SteepNone = 0.35;    // 法線の y がこれ以下(約70度)の面には描かない
static const float SteepFull = 0.5;     // これ以上(60度まで)なら、薄くしない
static const float MaxStretch = 4;      // 浅い角度で見る線を、奥へ引き伸ばす倍率の上限

Texture2D<float> sceneDepth : register(t0);

struct Instance
{
    float2 a : A;
    float2 b : B;
    float2 c : C;
    float4 color : COLOR;
    float width : WIDTH;
};

struct Varying
{
    float4 position : SV_POSITION;
    nointerpolation float2 a : A;
    nointerpolation float2 b : B;
    nointerpolation float2 c : C;
    nointerpolation float4 color : COLOR;
    nointerpolation float width : WIDTH;
};

float2 HeightRange(float distance) { return float2(-min(downBase + distance * slope, heightCap), min(upBase + distance * slope, heightCap)); }

float4 Corner(float2 ground, float height) { return mul(float4(ground.x * right.x + ground.y * front.x, height, ground.x * right.y + ground.y * front.y, 1), viewProj); }

Varying Forward(Instance i, float4 position)
{
    Varying o;
    o.position = position;
    o.a = i.a;
    o.b = i.b;
    o.c = i.c;
    o.color = i.color;
    o.width = i.width;
    return o;
}

// 三角形を上下に伸ばした三角柱。裏の面だけを描くので、カメラが中にあっても、1つのピクセルは1回だけ塗られる。
static const uint Prism[24] = { 3, 5, 4, 0, 1, 2, 3, 4, 1, 3, 1, 0, 4, 5, 2, 4, 2, 1, 5, 3, 0, 5, 0, 2 };

Varying FillVS(Instance i, uint id : SV_VertexID)
{
    uint corner = Prism[id];
    float2 range = HeightRange(max(length(i.a), max(length(i.b), length(i.c))));
    float2 at = corner % 3 == 0 ? i.a : corner % 3 == 1 ? i.b : i.c;
    return Forward(i, Corner(at, corner >= 3 ? range.y : range.x));
}

static const uint Box[36] = { 4, 6, 5, 4, 7, 6, 0, 1, 2, 0, 2, 3, 4, 5, 1, 4, 1, 0, 5, 6, 2, 5, 2, 1, 6, 7, 3, 6, 3, 2, 7, 4, 0, 7, 0, 3 };

float3 ToWorld(float2 ground) { return float3(ground.x * right.x + ground.y * front.x, 0, ground.x * right.y + ground.y * front.y); }

// 線分を囲む箱。線の太さは画面のピクセルで決まるので、遠いほど広く囲む。
Varying LineVS(Instance i, uint id : SV_VertexID)
{
    float2 range = HeightRange(max(length(i.a), length(i.b)) + 1);
    float far = max(length(ToWorld(i.a) - eye), length(ToWorld(i.b) - eye)) + max(range.y, -range.x);
    float margin = (i.width * lineScale * 0.5 + 1) * far * pixelAngle * MaxStretch;
    float2 along = i.b - i.a;
    float size = length(along);
    along = size > 1e-5 ? along / size : float2(1, 0);
    float2 side = float2(-along.y, along.x);
    uint corner = Box[id];
    uint k = corner % 4;
    float2 at = (k == 0 || k == 3 ? i.a - along * margin : i.b + along * margin) + side * (k < 2 ? -margin : margin);
    return Forward(i, Corner(at, corner >= 4 ? range.y : range.x));
}

float3 Unproject(float2 pixel, float2 size, float depth)
{
    float4 h = mul(float4(pixel.x / size.x * 2 - 1, 1 - pixel.y / size.y * 2, depth, 1), invViewProj);
    return h.xyz / h.w;
}

float3 AtTexel(int2 texel)
{
    return Unproject(texel + 0.5, depthSize, max(sceneDepth.Load(int3(texel, 0)), 1e-7));
}

// 前後の隣のうち、近い方との差。物の縁をまたいで、ありえない傾きにならないようにする。画面の端では、ある方だけを使う。
float3 Step(float3 center, int2 texel, int2 step)
{
    float3 before = center - AtTexel(max(texel - step, 0)), after = AtTexel(min(texel + step, int2(depthSize) - 1)) - center;
    bool first = any(texel < step), last = any(texel + step >= int2(depthSize));
    return first || (!last && dot(after, after) <= dot(before, before)) ? after : before;
}

// そのピクセルに見えている点。粗い位置で、深度の1つ分だけずれうる。
bool Visible(float2 pixel, out int2 texel, out float depth, out float3 center)
{
    texel = min(int2(pixel / targetSize * depthSize), int2(depthSize) - 1);
    depth = sceneDepth.Load(int3(texel, 0));
    center = Unproject(texel + 0.5, depthSize, max(depth, 1e-7));
    return depth > 1e-7;    // 逆 Z なので、0 は無限遠(空)
}

// その点の近くの、1ピクセル(深度が粗ければ、その1つ分)の大きさの上限(m)。関係のない図形を、重い計算の前に捨てるのに使う。
float Slack(float3 at) { return length(at - eye) * pixelAngle * max(1, targetSize.y / depthSize.y) * MaxStretch; }

// 面の位置を正確に求める。戻り値は、描いてよい濃さ。
float Surface(float2 pixel, int2 texel, float depth, float3 center, out float3 hit)
{
    float3 normal = cross(Step(center, texel, int2(0, 1)), Step(center, texel, int2(1, 0)));
    normal /= max(length(normal), 1e-20);
    if (dot(normal, eye - center) < 0)
    {
        normal = -normal;
    }

    // 深度の解像度が画面より低くても線が階段状にならないよう、面の傾きに沿ってピクセルの位置まで動かす。
    float3 ray = Unproject(pixel, targetSize, depth) - eye;
    float facing = dot(ray, normal);
    float t = abs(facing) > 1e-6 ? dot(center - eye, normal) / facing : 1;
    hit = t > 0.8 && t < 1.25 ? eye + ray * t : center;

    float2 range = HeightRange(length(hit.xz));
    return saturate((normal.y - SteepNone) / (SteepFull - SteepNone)) * saturate((range.y - hit.y) / HeightFade) * saturate((hit.y - range.x) / HeightFade);
}

float2 ToGround(float3 world) { return float2(dot(world.xz, right), dot(world.xz, front)); }

// 辺からの距離(m)。左側が正。
float Side(float2 a, float2 b, float2 p) { return ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x)) / max(length(b - a), 1e-10); }

float Inside(Varying i, float2 p) { return min(Side(i.a, i.b, p), min(Side(i.b, i.c, p), Side(i.c, i.a, p))); }

// 線分の最も近い点からの差。
float2 Away(Varying i, float2 p)
{
    float2 along = i.b - i.a;
    return p - i.a - along * saturate(dot(p - i.a, along) / max(dot(along, along), 1e-10));
}

float4 FillPS(Varying i) : SV_Target
{
    int2 texel;
    float depth;
    float3 center, hit;
    if (!Visible(i.position.xy, texel, depth, center) || Inside(i, ToGround(center)) < -Slack(center))
    {
        discard;
    }

    float weight = Surface(i.position.xy, texel, depth, center, hit);
    if (weight <= 0 || Inside(i, ToGround(hit)) < -1e-5)
    {
        discard;
    }

    float alpha = i.color.a * weight;
    return float4(i.color.rgb * alpha, alpha);
}

float4 LinePS(Varying i) : SV_Target
{
    int2 texel;
    float depth;
    float3 center, hit;
    if (!Visible(i.position.xy, texel, depth, center) || length(Away(i, ToGround(center))) > Slack(center) * (i.width * lineScale * 0.5 + 2))
    {
        discard;
    }

    float weight = Surface(i.position.xy, texel, depth, center, hit);
    if (weight <= 0)
    {
        discard;
    }

    float2 away = Away(i, ToGround(hit));
    float distance = length(away);

    // 太さをピクセルで一定にするため、1ピクセルが地面の何 m かを、線に直角な向きで求める。
    float base = length(hit - eye) * pixelAngle;
    float metres = base;
    if (distance > 1e-6)
    {
        float2 w = (away.x * right + away.y * front) / distance;
        float3 ray = Unproject(i.position.xy, targetSize, depth) - eye;
        float3 rayX = Unproject(i.position.xy + float2(1, 0), targetSize, depth) - eye;
        float3 rayY = Unproject(i.position.xy + float2(0, 1), targetSize, depth) - eye;
        float height = hit.y - eye.y;
        bool grazing = abs(ray.y) < 1e-6 || rayX.y * ray.y <= 0 || rayY.y * ray.y <= 0;
        if (!grazing)
        {
            float2 at = ray.xz * (height / ray.y);
            float2 stepX = rayX.xz * (height / rayX.y) - at, stepY = rayY.xz * (height / rayY.y) - at;
            metres = length(float2(dot(stepX, w), dot(stepY, w)));
        }

        metres = clamp(metres, base * 0.25, base * MaxStretch);
    }

    float alpha = saturate(i.width * lineScale * 0.5 + 0.5 - distance / metres) * weight * i.color.a;
    if (alpha <= 0)
    {
        discard;
    }

    return float4(i.color.rgb * alpha, alpha);
}

// 仕上げ: ゲームの UI がある所を抜き、ImGui が期待する「色とアルファが別々」の形にする。
Texture2D<float4> drawn : register(t0);
Texture2D<float4> gameImage : register(t1);

float4 ScreenVS(uint id : SV_VertexID) : SV_POSITION { return float4(id == 1 ? 3 : -1, id == 2 ? -3 : 1, 0, 1); }

float4 ScreenPS(float4 position : SV_POSITION) : SV_Target
{
    float4 color = drawn.Load(int3(position.xy, 0));
    float width, height;
    gameImage.GetDimensions(width, height);
    float ui = gameImage.Load(int3(position.xy / targetSize * float2(width, height), 0)).a;
    float alpha = color.a * (1 - saturate(ui));
    if (alpha < 0.002)
    {
        discard;
    }

    return float4(color.rgb / color.a, alpha);
}
