using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural pixel-art ground explosion VFX adapted from Sprite Fusion's explosion effect
/// for Darkzone's top-down 2D 32-PPU pixel-art renderer.
/// </summary>
public class ExplosionVFX : MonoBehaviour
{
    public struct RippleParams
    {
        public Vector2 position;
        public float r0;
        public float r1;
        public float duration;
        public float amplitude;
        public float width;
    }

    public struct SpawnOptions
    {
        public Vector2 position;
        public float size;
        public float worldScale;
        public float fire;
        public float earth;
        public int chunks;
        public float scorch;
        public float shockwave;
        public Color32 surfaceColor;
        public int seed;
        public int backSortingOrder;
        public int frontSortingOrder;
        public string sortingLayerName;
        public Action<float> onShake;
        public Action<RippleParams> onRipple;

        public static SpawnOptions Default => new SpawnOptions
        {
            size = 1f,
            worldScale = 1f,
            fire = 0.3f,
            earth = 1.6f,
            chunks = 26,
            scorch = 22f,
            shockwave = 80f,
            surfaceColor = ColStoneBody,
            seed = 0,
            backSortingOrder = -5,
            frontSortingOrder = 35,
            sortingLayerName = "Default"
        };
    }

    public static readonly Color32 DefaultSurfaceColor = new Color32(74, 63, 105, 255); // #4a3f69

    private const int BufW = 256;
    private const int BufH = 256;
    private const int Ox = -128;
    private const int Oy = -192;
    private const float PixelsPerUnit = 32f;
    private const float Px = 2f;
    private const float Gravity = 1900f;
    private const float Tau = Mathf.PI * 2f;
    private const float FixedStep = 1f / 60f;
    private const float ScorchFadeDuration = 0.5f;
    private const float MaxSimDuration = 14f;

    private static readonly int[] Bayer =
    {
        0, 8, 2, 10,
        12, 4, 14, 6,
        3, 11, 1, 9,
        15, 7, 13, 5
    };

    private static readonly Color32 ColWhite = Hex32(0xffffff);
    private static readonly Color32 ColOutline = Hex32(0x1a1422);
    private static readonly Color32 ColSoot = Hex32(0x0d0a12);
    private static readonly Color32 ColSoot2 = Hex32(0x17121d);
    private static readonly Color32 ColWarm = new Color32(255, 176, 96, 255);
    private static readonly Color32 ColStoneBody = new Color32(74, 63, 105, 255); // #4a3f69

    private static readonly Color32 PalHot = Hex32(0xfff3a6);
    private static readonly Color32 PalYellow = Hex32(0xffe26b);
    private static readonly Color32 PalGold = Hex32(0xffc23d);
    private static readonly Color32 PalOrange = Hex32(0xff8a2a);
    private static readonly Color32 PalDeepOrange = Hex32(0xf2561d);
    private static readonly Color32 PalRed = Hex32(0xc9281f);

    private static readonly Color32[] FireRamp =
    {
        ColWhite,
        PalHot,
        PalYellow,
        PalGold,
        PalOrange,
        PalDeepOrange,
        PalRed,
        Hex32(0x8a1f17),
        Hex32(0x4a1712)
    };

    private static readonly Color32[] HeatRamp =
    {
        ColWhite,
        PalHot,
        PalYellow,
        PalGold,
        PalOrange,
        PalDeepOrange,
        PalRed,
        Hex32(0x8a1f17),
        Hex32(0x4f1a13),
        Hex32(0x2a120e)
    };

    private static readonly Color32[] SmokeRamp =
    {
        Hex32(0x7b6f72),
        Hex32(0x5d5660),
        Hex32(0x433d48),
        Hex32(0x2b2630),
        Hex32(0x1a171e)
    };

    private struct StonePalette
    {
        public Color32 light;
        public Color32 body;
        public Color32 shade;
        public Color32 dust;
    }

    private enum ParticleType
    {
        Spark = 0,
        Ember = 1,
        Smoke = 2,
        Fire = 3,
        Brand = 4,
        Dust = 5,
        Grit = 6
    }

    private const int FlagSmokes = 1;
    private const int FlagBig = 2;
    private const int FlagBack = 4;

    private struct Particle
    {
        public ParticleType k;
        public float x;
        public float y;
        public float vx;
        public float vy;
        public float life;
        public float max;
        public Color32 col;
        public float size;
        public float seed;
        public float delay;
        public int flag;
    }

    private struct RockBit
    {
        public float x;
        public float y;
        public float vx;
        public float vy;
        public float life;
        public float a;
        public float va;
        public int s;
        public bool rest;
    }

    private struct FlashFx
    {
        public float x;
        public float y;
        public float r;
        public float life;
        public float max;
    }

    private struct RingFx
    {
        public float x;
        public float y;
        public float r0;
        public float r1;
        public float life;
        public float max;
        public float thick;
        public Color32 color;
    }

    private struct LightFx
    {
        public float x;
        public float y;
        public float r;
        public Color32 color;
        public float k;
        public float life;
        public float max;
    }

    private struct BlazeFx
    {
        public float x;
        public float y;
        public float life;
        public float max;
        public float acc;
        public float power;
    }

    private sealed class PxBuffer
    {
        public readonly int w;
        public readonly int h;
        public readonly int ox;
        public readonly int oy;
        public readonly Color32[] data;

        public PxBuffer(int width, int height, int offsetX, int offsetY)
        {
            w = width;
            h = height;
            ox = offsetX;
            oy = offsetY;
            data = new Color32[width * height];
        }

        public void Clear()
        {
            Array.Clear(data, 0, data.Length);
        }

        public int At(int x, int y)
        {
            int bx = x - ox;
            int by = y - oy;
            if (bx < 0 || by < 0 || bx >= w || by >= h) return -1;
            return ((h - 1) - by) * w + bx;
        }

        public void Set(int x, int y, Color32 c)
        {
            int i = At(x, y);
            if (i >= 0)
                data[i] = c;
        }

        public void Blend(int x, int y, Color32 c, float a)
        {
            int i = At(x, y);
            if (i < 0) return;

            Color32 d = data[i];
            float oa = a + (d.a / 255f) * (1f - a);
            if (oa <= 0f) return;

            float k = a / oa;
            float j = 1f - k;
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * k + d.r * j), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * k + d.g * j), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * k + d.b * j), 0, 255);
            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(oa * 255f), 0, 255);
            data[i] = new Color32(r, g, b, alpha);
        }

        public void Add(int x, int y, Color32 c, float k)
        {
            int i = At(x, y);
            if (i < 0) return;

            Color32 d = data[i];
            int r = Mathf.Min(255, d.r + Mathf.RoundToInt(c.r * k));
            int g = Mathf.Min(255, d.g + Mathf.RoundToInt(c.g * k));
            int b = Mathf.Min(255, d.b + Mathf.RoundToInt(c.b * k));
            if (r == 0 && g == 0 && b == 0) return;

            data[i] = new Color32((byte)r, (byte)g, (byte)b, 255);
        }

        public void Disc(float cx, float cy, float r, Color32 c)
        {
            if (r <= 0.5f)
            {
                Set(Mathf.RoundToInt(cx), Mathf.RoundToInt(cy), c);
                return;
            }

            float r2 = r * r;
            int y0 = Mathf.FloorToInt(cy - r);
            int y1 = Mathf.CeilToInt(cy + r);
            int x0 = Mathf.FloorToInt(cx - r);
            int x1 = Mathf.CeilToInt(cx + r);

            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    if (dx * dx + dy * dy <= r2)
                        Set(x, y, c);
                }
            }
        }

        public void AlphaDisc(float cx, float cy, float r, Color32 c, float a)
        {
            if (a <= 0.01f) return;

            float r2 = r * r;
            int y0 = Mathf.FloorToInt(cy - r);
            int y1 = Mathf.CeilToInt(cy + r);
            int x0 = Mathf.FloorToInt(cx - r);
            int x1 = Mathf.CeilToInt(cx + r);

            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    if (dx * dx + dy * dy <= r2)
                        Blend(x, y, c, a);
                }
            }
        }

        public void Ring(float cx, float cy, float r, float thick, Color32 c, float alpha = 1f)
        {
            float ro = r + thick * 0.5f;
            float ri = Mathf.Max(0f, r - thick * 0.5f);
            float ro2 = ro * ro;
            float ri2 = ri * ri;

            int y0 = Mathf.FloorToInt(cy - ro);
            int y1 = Mathf.CeilToInt(cy + ro);
            int x0 = Mathf.FloorToInt(cx - ro);
            int x1 = Mathf.CeilToInt(cx + ro);

            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    float d2 = dx * dx + dy * dy;
                    if (d2 <= ro2 && d2 >= ri2 && (alpha >= 1f || alpha > SampleBayer(x, y)))
                        Set(x, y, c);
                }
            }
        }

        public void Line(float x0f, float y0f, float x1f, float y1f, Color32 c)
        {
            int x0 = Mathf.RoundToInt(x0f);
            int y0 = Mathf.RoundToInt(y0f);
            int x1 = Mathf.RoundToInt(x1f);
            int y1 = Mathf.RoundToInt(y1f);

            int dx = Mathf.Abs(x1 - x0);
            int dy = -Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;

            for (int n = 0; n < 4096; n++)
            {
                Set(x0, y0, c);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }
                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        public void Glow(float cx, float cy, float r, Color32 c, float k)
        {
            if (r < 1f || k <= 0.01f) return;

            int x0 = Mathf.Max(ox, Mathf.FloorToInt(cx - r));
            int x1 = Mathf.Min(ox + w - 1, Mathf.CeilToInt(cx + r));
            int y0 = Mathf.Max(oy, Mathf.FloorToInt(cy - r));
            int y1 = Mathf.Min(oy + h - 1, Mathf.CeilToInt(cy + r));

            for (int y = y0; y <= y1; y++)
            {
                float dy = (y + 0.5f - cy) / r;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - cx) / r;
                    float d = dx * dx + dy * dy;
                    if (d >= 1f) continue;

                    float f = 1f - Mathf.Sqrt(d);
                    Add(x, y, c, f * f * k);
                }
            }
        }
    }

    private sealed class Rng
    {
        private uint s;

        public Rng(uint seed = 1u)
        {
            s = seed == 0u ? 1u : seed;
        }

        public float Next()
        {
            unchecked
            {
                s += 0x6d2b79f5u;
                uint t = s;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296f;
            }
        }

        public float Range(float a, float b) => a + (b - a) * Next();

        public int Int(int a, int b)
        {
            int v = Mathf.FloorToInt(Range(a, b + 1));
            return v > b ? b : v;
        }

        public float Sign() => Next() < 0.5f ? -1f : 1f;
        public bool Chance(float p) => Next() < p;
        public T Pick<T>(T[] items) => items[Mathf.Min(items.Length - 1, Mathf.FloorToInt(Next() * items.Length))];
    }

    // Shared static pool & cached material
    private static readonly Stack<ExplosionVFX> Pool = new Stack<ExplosionVFX>(8);
    private static Transform poolRoot;
    private static Material sharedAdditiveMaterial;
    private static int seedCounter = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Pool.Clear();
        poolRoot = null;
        sharedAdditiveMaterial = null;
        seedCounter = 1;
    }

    // Per-instance renderers & textures
    private Texture2D backColorTex;
    private Sprite backColorSprite;
    private SpriteRenderer backColorRenderer;
    private PxBuffer backColorBuf;

    private Texture2D backLightTex;
    private Sprite backLightSprite;
    private SpriteRenderer backLightRenderer;
    private PxBuffer backLightBuf;

    private Texture2D frontColorTex;
    private Sprite frontColorSprite;
    private SpriteRenderer frontColorRenderer;
    private PxBuffer frontColorBuf;

    private Texture2D frontLightTex;
    private Sprite frontLightSprite;
    private SpriteRenderer frontLightRenderer;
    private PxBuffer frontLightBuf;

    // Simulation state
    private SpawnOptions opts;
    private Rng rng;
    private StonePalette stonePal;
    private readonly Color32[] ringCols = new Color32[5];

    private readonly List<Particle> particles = new List<Particle>(256);
    private readonly List<RockBit> rocks = new List<RockBit>(48);
    private readonly List<FlashFx> flashes = new List<FlashFx>(4);
    private readonly List<RingFx> rings = new List<RingFx>(8);
    private readonly List<LightFx> lights = new List<LightFx>(8);
    private readonly List<BlazeFx> blazes = new List<BlazeFx>(16);

    private float simTime;
    private float accumulator;
    private float rad;
    private float power;
    private float ringRx;
    private float scorchRx;
    private float coolDur;
    private float ringThick;
    private float worldScale;
    private float scorchFadeElapsed;
    private bool fadingScorch;
    private bool isPlaying;

    /// <summary>
    /// Spawns (or reuses from pool) a procedural explosion VFX at the given world position.
    /// </summary>
    public static ExplosionVFX Spawn(SpawnOptions options)
    {
        EnsureSharedAssets();

        ExplosionVFX vfx = null;
        while (Pool.Count > 0 && vfx == null)
        {
            vfx = Pool.Pop();
        }

        if (vfx == null)
        {
            GameObject go = new GameObject("ExplosionVFX");
            vfx = go.AddComponent<ExplosionVFX>();
            vfx.InitializeInstance();
        }

        vfx.gameObject.SetActive(true);
        vfx.Play(options);
        return vfx;
    }

    private void InitializeInstance()
    {
        // Align TS (gx = 0, gy = 0) ground center directly onto options.position
        Vector2 groundPivot = new Vector2(
            (-Ox) / (float)BufW,
            ((BufH - 1) + Oy + 0.5f) / (float)BufH);

        CreateBufferLayer("BackColor", null, out backColorTex, out backColorSprite, out backColorRenderer, out backColorBuf, groundPivot);
        CreateBufferLayer("BackLight", sharedAdditiveMaterial, out backLightTex, out backLightSprite, out backLightRenderer, out backLightBuf, groundPivot);
        CreateBufferLayer("FrontColor", null, out frontColorTex, out frontColorSprite, out frontColorRenderer, out frontColorBuf, groundPivot);
        CreateBufferLayer("FrontLight", sharedAdditiveMaterial, out frontLightTex, out frontLightSprite, out frontLightRenderer, out frontLightBuf, groundPivot);
    }

    private void CreateBufferLayer(
        string childName,
        Material mat,
        out Texture2D tex,
        out Sprite sprite,
        out SpriteRenderer sr,
        out PxBuffer buf,
        Vector2 pivot)
    {
        tex = new Texture2D(BufW, BufH, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };

        sprite = Sprite.Create(tex, new Rect(0f, 0f, BufW, BufH), pivot, PixelsPerUnit);
        sprite.hideFlags = HideFlags.DontSave;

        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        sr = child.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (mat != null)
            sr.sharedMaterial = mat;
        sr.enabled = false;

        buf = new PxBuffer(BufW, BufH, Ox, Oy);
    }

    private void Play(SpawnOptions options)
    {
        opts = options;
        if (string.IsNullOrEmpty(opts.sortingLayerName)) opts.sortingLayerName = "Default";
        if (opts.seed == 0) opts.seed = unchecked((int)((uint)(++seedCounter) * 747796405u + 2891336453u));
        if (opts.surfaceColor.a == 0) opts.surfaceColor = ColStoneBody;

        float S = Mathf.Clamp(opts.size > 0f ? opts.size : 1f, 0.25f, 1.25f);
        worldScale = opts.worldScale > 0.01f ? opts.worldScale : 1f;

        rad = 36f * S;
        power = 0.9f * Mathf.Pow(S, 0.8f);
        float earth = opts.earth;
        ringRx = opts.shockwave * S;
        scorchRx = opts.scorch * S;
        coolDur = 1.2f + rad / 28f;
        ringThick = 2f + rad / 18f;

        rng = new Rng((uint)opts.seed);
        stonePal = MakeStone(opts.surfaceColor);

        ringCols[0] = ColWhite;
        ringCols[1] = PalHot;
        ringCols[2] = PalOrange;
        ringCols[3] = stonePal.light;
        ringCols[4] = stonePal.body;

        particles.Clear();
        rocks.Clear();
        flashes.Clear();
        rings.Clear();
        lights.Clear();
        blazes.Clear();

        simTime = 0f;
        accumulator = 0f;
        scorchFadeElapsed = 0f;
        fadingScorch = false;
        isPlaying = true;

        transform.SetParent(null, false);
        transform.position = new Vector3(opts.position.x, opts.position.y, 0f);
        transform.rotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        // Exact Sprite Fusion explosion() spawn sequence at (X=0, G=0, Y=0)
        float X = 0f;
        float G = 0f;
        float Y = 0f;

        FxExplosion(X, Mathf.Min(Y, G - rad * 0.3f), rad, power, opts.fire);

        opts.onShake?.Invoke(0.6f * Mathf.Min(1.3f, Mathf.Sqrt(S)));
        opts.onRipple?.Invoke(new RippleParams
        {
            position = opts.position,
            r0 = rad * 0.5f,
            r1 = rad * 6.5f,
            duration = 0.5f + rad / 180f,
            amplitude = 0.14f,
            width = rad * 0.6f
        });

        int groundSmokeCount = Mathf.RoundToInt(rad * 0.5f);
        for (int i = 0; i < groundSmokeCount; i++)
        {
            float s = rng.Sign();
            SpawnParticle(
                ParticleType.Smoke,
                X + s * rng.Range(0f, rad * 0.6f),
                G - rng.Range(2f, 10f + rad * 0.08f),
                s * rng.Range(3f, 9.5f) * rad,
                -rng.Range(4f, 30f),
                rng.Range(1.1f, 2.2f) + rad / 80f,
                stonePal.dust,
                rng.Range(4f, 7f) + rad / 12f,
                rng.Range(0f, 0.06f),
                FlagBig);
        }

        float rockCountLimit = opts.chunks * Mathf.Min(1.5f, S);
        for (int i = 0; i < rockCountLimit; i++)
        {
            rocks.Add(new RockBit
            {
                x = X + rng.Range(-0.4f, 0.4f) * rad,
                y = G - 6f,
                vx = rng.Range(-9f, 9f) * rad * 0.4f,
                vy = -rng.Range(7f, 16f) * rad * 1.5f,
                life = rng.Range(1.8f, 2.6f) + rad / 60f,
                a = rng.Range(0f, Tau),
                va = rng.Range(-16f, 16f),
                s = rng.Int(1, 3),
                rest = false
            });
        }

        Color32[] gritCols = { stonePal.light, stonePal.body, stonePal.body, stonePal.shade };
        int gritCount = Mathf.RoundToInt(earth * rad * 2.6f);
        for (int i = 0; i < gritCount; i++)
        {
            float u = rng.Range(-1f, 1f);
            float a = -Mathf.PI * 0.5f + u * 0.5f;
            float sp = rng.Range(6f, 19f) * rad * (1f - 0.45f * Mathf.Abs(u));
            SpawnParticle(
                ParticleType.Grit,
                X + u * 0.25f * rad,
                G - 2f,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp,
                rng.Range(1.2f, 2.2f),
                rng.Pick(gritCols),
                rng.Chance(0.45f) ? 2f : 1f);
        }

        int plumeCount = Mathf.RoundToInt(earth * 12f);
        float sqrtS = Mathf.Sqrt(S);
        for (int i = 0; i < plumeCount; i++)
        {
            SpawnParticle(
                ParticleType.Smoke,
                X + rng.Range(-0.3f, 0.3f) * rad,
                G - rng.Range(4f, rad * 0.6f),
                rng.Range(-30f, 30f),
                -rng.Range(120f, 380f) * sqrtS * earth * 0.6f,
                rng.Range(1.6f, 2.8f),
                stonePal.dust,
                rng.Range(5f, 9f) * sqrtS + rad / 14f,
                rng.Range(0f, 0.15f),
                FlagBig);
        }

        ApplySortingAndScale();
        RenderFrame();
    }

    private void Update()
    {
        if (!isPlaying) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        accumulator += Mathf.Min(dt, 0.1f);
        bool stepped = false;
        while (accumulator >= FixedStep)
        {
            accumulator -= FixedStep;
            StepSimulation(FixedStep);
            stepped = true;
        }

        if (stepped)
        {
            RenderFrame();
        }

        if (fadingScorch && scorchFadeElapsed >= ScorchFadeDuration)
        {
            ReturnToPool();
        }
    }

    private void StepSimulation(float dt)
    {
        simTime += dt;

        // Step rocks (Bits)
        for (int i = rocks.Count - 1; i >= 0; i--)
        {
            RockBit b = rocks[i];
            b.life -= dt;
            if (b.life <= 0f)
            {
                rocks.RemoveAt(i);
                continue;
            }

            if (b.rest)
            {
                rocks[i] = b;
                continue;
            }

            b.vy += Gravity * dt;
            b.vx -= b.vx * 0.25f * dt;
            b.vy -= b.vy * 0.25f * dt;
            b.x += b.vx * dt;
            b.y += b.vy * dt;
            b.a += b.va * dt;

            const float floor = 0f;
            if (b.y >= floor && b.vy > 0f)
            {
                float sp = b.vy;
                b.y = floor - 0.01f;
                if (sp > 200f)
                {
                    SpawnDust(b.x, b.y, 3, 0.6f, stonePal.body);
                }

                if (sp > 140f)
                {
                    b.vy = -sp * 0.32f;
                    b.vx *= 0.7f;
                    b.va *= 0.6f;
                }
                else
                {
                    b.rest = true;
                    b.vx = 0f;
                    b.vy = 0f;
                }
            }

            rocks[i] = b;
        }

        // Step Fx (flashes, rings, lights, blazes)
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            FlashFx f = flashes[i];
            f.life -= dt;
            if (f.life <= 0f) flashes.RemoveAt(i);
            else flashes[i] = f;
        }

        for (int i = rings.Count - 1; i >= 0; i--)
        {
            RingFx r = rings[i];
            r.life -= dt;
            if (r.life <= 0f) rings.RemoveAt(i);
            else rings[i] = r;
        }

        for (int i = lights.Count - 1; i >= 0; i--)
        {
            LightFx l = lights[i];
            l.life -= dt;
            if (l.life <= 0f) lights.RemoveAt(i);
            else lights[i] = l;
        }

        for (int i = blazes.Count - 1; i >= 0; i--)
        {
            BlazeFx b = blazes[i];
            b.life -= dt;
            if (b.life <= 0f)
            {
                blazes.RemoveAt(i);
                continue;
            }

            float k = b.life / b.max;
            float intensity = b.power * (k > 0.7f ? 1f : 0.35f + (k / 0.7f) * 0.65f);
            for (b.acc += dt * (6f + 16f * intensity); b.acc > 1f; b.acc -= 1f)
            {
                float s = rng.Range(1.2f, 2.8f) * intensity;
                SpawnParticle(
                    ParticleType.Fire,
                    b.x + rng.Range(-3f, 3f),
                    b.y - s * 0.6f,
                    rng.Range(-12f, 12f),
                    rng.Range(-60f, -25f),
                    rng.Range(0.28f, 0.6f),
                    default,
                    s,
                    0f,
                    FlagBack | (rng.Chance(0.3f) ? FlagSmokes : 0));

                if (rng.Chance(0.06f))
                {
                    SpawnParticle(
                        ParticleType.Ember,
                        b.x,
                        b.y - 3f,
                        rng.Range(-30f, 30f),
                        rng.Range(-90f, -30f),
                        rng.Range(0.6f, 1.4f),
                        PalOrange,
                        1f,
                        0f,
                        FlagBack);
                }
            }

            blazes[i] = b;
        }

        // Step Particles
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle p = particles[i];
            if (p.delay > 0f)
            {
                p.delay -= dt;
                particles[i] = p;
                continue;
            }

            p.life -= dt;
            if (p.life <= 0f)
            {
                if (p.k == ParticleType.Fire && (p.flag & FlagSmokes) != 0)
                {
                    bool big = (p.flag & FlagBig) != 0;
                    SpawnParticle(
                        ParticleType.Smoke,
                        p.x,
                        p.y,
                        p.vx * 0.6f,
                        p.vy * 0.6f - 12f,
                        big ? rng.Range(1.3f, 2.3f) : rng.Range(0.8f, 1.4f),
                        default,
                        p.size * (big ? 0.85f : 0.7f),
                        0f,
                        big ? FlagBig : 0);
                }

                particles.RemoveAt(i);
                continue;
            }

            const float g = 0f;
            switch (p.k)
            {
                case ParticleType.Spark:
                {
                    p.vy += Gravity * 0.45f * dt;
                    p.vx -= p.vx * 2.2f * dt;
                    p.vy -= p.vy * 2.2f * dt;
                    float ny = p.y + p.vy * dt;
                    p.x += p.vx * dt;
                    if (p.vy > 0f && p.y <= g && ny >= g)
                    {
                        p.vy = -p.vy * 0.45f;
                        p.vx *= 0.7f;
                        p.y = g - 0.5f;
                    }
                    else
                    {
                        p.y = ny;
                    }
                    break;
                }
                case ParticleType.Ember:
                {
                    p.vy += (-60f + Mathf.Sin(simTime * 3f + p.seed) * 40f) * dt;
                    p.vx += Mathf.Cos(simTime * 2.3f + p.seed) * 90f * dt;
                    p.vx -= p.vx * 1.6f * dt;
                    p.vy -= p.vy * 1.6f * dt;
                    p.x += p.vx * dt;
                    p.y += p.vy * dt;
                    break;
                }
                case ParticleType.Smoke:
                {
                    bool big = (p.flag & FlagBig) != 0;
                    p.vy -= (big ? 46f : 32f) * dt;
                    p.vx += Mathf.Sin(simTime * 1.3f + p.seed) * 16f * dt;
                    p.vx -= p.vx * 1.6f * dt;
                    p.vy -= p.vy * 1.2f * dt;
                    p.x += p.vx * dt;
                    p.y += p.vy * dt;
                    break;
                }
                case ParticleType.Fire:
                {
                    p.vy -= 190f * dt;
                    p.vx += Mathf.Sin(simTime * 17f + p.seed) * 60f * dt;
                    p.vx -= p.vx * 5f * dt;
                    p.vy -= p.vy * 3.2f * dt;
                    p.x += p.vx * dt;
                    p.y += p.vy * dt;
                    break;
                }
                case ParticleType.Dust:
                {
                    p.vx -= p.vx * 4f * dt;
                    p.vy -= p.vy * 4f * dt + 10f * dt;
                    p.x += p.vx * dt;
                    p.y += p.vy * dt;
                    break;
                }
                case ParticleType.Grit:
                {
                    p.vy += Gravity * dt;
                    p.vx -= p.vx * 0.8f * dt;
                    float ny = p.y + p.vy * dt;
                    p.x += p.vx * dt;
                    if (p.vy > 0f && p.y <= g && ny >= g)
                    {
                        p.y = g - 0.5f;
                        if (p.vy > 260f && rng.Chance(0.4f))
                        {
                            p.vy = -p.vy * 0.25f;
                            p.vx = p.vx * 0.5f + rng.Range(-20f, 20f);
                        }
                        else
                        {
                            p.vx = 0f;
                            p.vy = 0f;
                            p.life = Mathf.Min(p.life, 0.5f);
                        }
                    }
                    else
                    {
                        p.y = ny;
                    }
                    break;
                }
                case ParticleType.Brand:
                {
                    p.vy += Gravity * 0.8f * dt;
                    p.vx -= p.vx * 0.9f * dt;
                    if (rng.Chance(0.9f))
                    {
                        SpawnParticle(
                            ParticleType.Fire,
                            p.x,
                            p.y,
                            p.vx * 0.1f + rng.Range(-15f, 15f),
                            p.vy * 0.1f - 20f,
                            rng.Range(0.16f, 0.32f),
                            default,
                            rng.Range(0.9f, 1.7f) * (0.5f + (p.life / p.max) * 0.6f),
                            0f,
                            rng.Chance(0.4f) ? FlagSmokes : 0);
                    }

                    float ny = p.y + p.vy * dt;
                    p.x += p.vx * dt;
                    if (p.vy > 0f && p.y <= g && ny >= g)
                    {
                        blazes.Add(new BlazeFx
                        {
                            x = p.x,
                            y = g - 0.5f,
                            life = rng.Range(2.2f, 4.5f),
                            max = 0f, // set right below
                            acc = rng.Next(),
                            power = rng.Range(0.55f, 0.85f)
                        });
                        int idx = blazes.Count - 1;
                        BlazeFx added = blazes[idx];
                        added.max = added.life;
                        blazes[idx] = added;

                        particles.RemoveAt(i);
                        continue;
                    }
                    else
                    {
                        p.y = ny;
                    }
                    break;
                }
            }

            particles[i] = p;
        }

        bool fxBusy = flashes.Count + rings.Count + lights.Count + blazes.Count > 0;
        bool simDone = (simTime > 1f && particles.Count == 0 && !fxBusy && rocks.Count == 0) || simTime > MaxSimDuration;
        if (simDone)
        {
            fadingScorch = true;
        }

        if (fadingScorch)
        {
            scorchFadeElapsed += dt;
        }
    }

    private void RenderFrame()
    {
        backColorBuf.Clear();
        backLightBuf.Clear();
        frontColorBuf.Clear();
        frontLightBuf.Clear();

        const float gx = 0f;
        const float gy = 0f;
        float scorchAlpha = fadingScorch ? Mathf.Clamp01(1f - scorchFadeElapsed / ScorchFadeDuration) : 1f;

        // Back layer
        DrawScorch(backColorBuf, backLightBuf, gx, gy, simTime, scorchRx, coolDur, scorchAlpha);
        DrawParticles(backColorBuf, backLightBuf, true);
        DrawFxBack(backColorBuf, backLightBuf);
        DrawFloorRing(backColorBuf, gx, gy, simTime / 0.5f, ringRx, ringThick, ringCols, true);

        // Front layer
        DrawFloorRing(frontColorBuf, gx, gy, simTime / 0.5f, ringRx, ringThick, ringCols, false);
        for (int i = 0; i < rocks.Count; i++)
        {
            DrawRock(frontColorBuf, rocks[i], stonePal);
        }
        DrawParticles(frontColorBuf, frontLightBuf, false);
        DrawFxFront(frontColorBuf, frontLightBuf);

        // Upload textures
        backColorTex.SetPixels32(backColorBuf.data);
        backColorTex.Apply(false);

        backLightTex.SetPixels32(backLightBuf.data);
        backLightTex.Apply(false);

        frontColorTex.SetPixels32(frontColorBuf.data);
        frontColorTex.Apply(false);

        frontLightTex.SetPixels32(frontLightBuf.data);
        frontLightTex.Apply(false);
    }

    private void FxExplosion(float x, float y, float r, float pwr, float fire)
    {
        float ar = r / Px;

        flashes.Add(new FlashFx { x = x, y = y, r = ar * 1.05f, life = 0.06f, max = 0.06f });
        AddRing(x, y, r * 0.45f, r * 2.7f, 0.34f, 3f, PalYellow);
        AddRing(x, y, r * 0.3f, r * 1.6f, 0.22f, 1.8f, PalOrange);
        AddLight(x, y, r * 3.4f, ColWarm, 0.6f * pwr, 0.7f);
        AddLight(x, y, r * 1.6f, ColWhite, 0.6f, 0.08f);

        for (int i = 0; i < 5; i++)
        {
            SpawnParticle(
                ParticleType.Fire,
                x + rng.Range(-5f, 5f),
                y + rng.Range(-5f, 5f),
                rng.Range(-40f, 40f),
                rng.Range(-80f, -20f),
                rng.Range(0.18f, 0.3f),
                default,
                rng.Range(ar * 0.4f, ar * 0.55f));
        }

        int fireBurstCount = Mathf.RoundToInt(28f * pwr * fire);
        for (int i = 0; i < fireBurstCount; i++)
        {
            float a = rng.Range(0f, Tau);
            float d = rng.Range(0f, r * 0.55f);
            float sp = rng.Range(80f, 420f) * pwr;
            SpawnParticle(
                ParticleType.Fire,
                x + Mathf.Cos(a) * d,
                y + Mathf.Sin(a) * d,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp * 0.8f - 80f,
                rng.Range(0.55f, 1.15f),
                default,
                rng.Range(ar * 0.22f, ar * 0.46f),
                0f,
                rng.Chance(0.45f) ? (FlagSmokes | FlagBig) : 0);
        }

        Color32 darkCoreSmoke = new Color32(34, 29, 38, 255);
        for (int i = 0; i < 5; i++)
        {
            float a = rng.Range(0f, Tau);
            float d = rng.Range(r * 0.1f, r * 0.5f);
            SpawnParticle(
                ParticleType.Smoke,
                x + Mathf.Cos(a) * d,
                y + Mathf.Sin(a) * d,
                Mathf.Cos(a) * 60f,
                Mathf.Sin(a) * 40f - 60f,
                rng.Range(0.9f, 1.5f),
                darkCoreSmoke,
                rng.Range(ar * 0.15f, ar * 0.26f),
                rng.Range(0.06f, 0.2f),
                FlagBig);
        }

        int columnFireCount = Mathf.RoundToInt(5f * fire);
        for (int i = 0; i < columnFireCount; i++)
        {
            SpawnParticle(
                ParticleType.Fire,
                x + rng.Range(-r * 0.25f, r * 0.25f),
                y,
                rng.Range(-25f, 25f),
                rng.Range(-360f, -200f),
                rng.Range(0.8f, 1.3f),
                default,
                rng.Range(ar * 0.24f, ar * 0.36f),
                rng.Range(0f, 0.1f),
                rng.Chance(0.6f) ? (FlagSmokes | FlagBig) : 0);
        }

        int smokeCloudCount = Mathf.RoundToInt(10f * pwr);
        for (int i = 0; i < smokeCloudCount; i++)
        {
            float a = rng.Range(0f, Tau);
            float d = rng.Range(0f, r * 0.7f);
            float sp = rng.Range(30f, 200f);
            SpawnParticle(
                ParticleType.Smoke,
                x + Mathf.Cos(a) * d,
                y + Mathf.Sin(a) * d,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp * 0.6f - 70f,
                rng.Range(1.8f, 3f),
                default,
                rng.Range(ar * 0.26f, ar * 0.44f),
                rng.Range(0.12f, 0.45f),
                FlagBig);
        }

        int sparkCount = Mathf.RoundToInt(80f * pwr);
        for (int i = 0; i < sparkCount; i++)
        {
            float a = rng.Range(0f, Tau);
            float sp = rng.Range(320f, 1200f) * pwr;
            SpawnParticle(
                ParticleType.Spark,
                x,
                y,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp - 140f,
                rng.Range(0.18f, 0.7f));
        }

        int emberCount = Mathf.RoundToInt(40f * pwr * fire);
        for (int i = 0; i < emberCount; i++)
        {
            float a = rng.Range(0f, Tau);
            float sp = rng.Range(60f, 360f);
            SpawnParticle(
                ParticleType.Ember,
                x + Mathf.Cos(a) * r * 0.4f,
                y + Mathf.Sin(a) * r * 0.4f,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp - 150f,
                rng.Range(1.2f, 3.2f),
                PalOrange);
        }

        int brandCount = Mathf.RoundToInt(rng.Range(9f, 14f) * Mathf.Max(0f, pwr - 0.55f) * fire);
        for (int i = 0; i < brandCount; i++)
        {
            float a = -Mathf.PI * 0.5f + rng.Range(-1.35f, 1.35f);
            float sp = rng.Range(380f, 820f);
            SpawnParticle(
                ParticleType.Brand,
                x,
                y,
                Mathf.Cos(a) * sp,
                Mathf.Sin(a) * sp,
                rng.Range(0.7f, 1.5f));
        }

        ParticlesImpulse(x, y, r * 2.6f, 720f * pwr);
    }

    private void ParticlesImpulse(float x, float y, float r, float force)
    {
        for (int i = 0; i < particles.Count; i++)
        {
            Particle p = particles[i];
            if (p.k == ParticleType.Fire) continue;
            float dx = p.x - x;
            float dy = p.y - y;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d <= 0.0001f) d = 1f;
            if (d > r) continue;

            float f = force * (1f - d / r) * (p.k == ParticleType.Smoke || p.k == ParticleType.Dust ? 0.35f : 1f);
            p.vx += (dx / d) * f;
            p.vy += (dy / d) * f - f * 0.3f;
            particles[i] = p;
        }
    }

    private void SpawnDust(float x, float y, int n, float spread, Color32 color)
    {
        Color32 dc = Mix(color, new Color32(150, 140, 150, 255), 0.35f);
        for (int i = 0; i < n; i++)
        {
            SpawnParticle(
                ParticleType.Dust,
                x + rng.Range(-3f, 3f),
                y - 1f,
                rng.Sign() * rng.Range(20f, 110f) * spread,
                -rng.Range(5f, 45f),
                rng.Range(0.3f, 0.65f),
                dc,
                rng.Range(1.3f, 2.8f));
        }
    }

    private void SpawnParticle(
        ParticleType k,
        float x,
        float y,
        float vx,
        float vy,
        float life,
        Color32 col = default,
        float size = 1f,
        float delay = 0f,
        int flag = 0)
    {
        particles.Add(new Particle
        {
            k = k,
            x = x,
            y = y,
            vx = vx,
            vy = vy,
            life = life,
            max = life,
            col = col,
            size = size,
            seed = rng.Next() * 100f,
            delay = delay,
            flag = flag
        });
    }

    private void AddLight(float x, float y, float r, Color32 color, float k, float life)
    {
        lights.Add(new LightFx { x = x, y = y, r = r, color = color, k = k, life = life, max = life });
    }

    private void AddRing(float x, float y, float r0, float r1, float life, float thick, Color32 color)
    {
        rings.Add(new RingFx { x = x, y = y, r0 = r0, r1 = r1, life = life, max = life, thick = thick, color = color });
    }

    private void DrawParticles(PxBuffer buf, PxBuffer light, bool back)
    {
        if (back)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                if (p.delay <= 0f && (p.k == ParticleType.Smoke || p.k == ParticleType.Dust))
                    DrawParticle(p, buf, light);
            }
        }

        for (int i = 0; i < particles.Count; i++)
        {
            Particle p = particles[i];
            if (p.delay <= 0f && p.k != ParticleType.Smoke && p.k != ParticleType.Dust && ((p.flag & FlagBack) != 0) == back)
                DrawParticle(p, buf, light);
        }
    }

    private void DrawParticle(in Particle p, PxBuffer buf, PxBuffer light)
    {
        float k = p.life / p.max;
        float ax = p.x / Px;
        float ay = p.y / Px;
        int px = Mathf.FloorToInt(ax);
        int py = Mathf.FloorToInt(ay);

        switch (p.k)
        {
            case ParticleType.Smoke:
            {
                float age = 1f - k;
                bool big = (p.flag & FlagBig) != 0;
                float r = p.size * (0.65f + Mathf.Min(1f, age * 2.5f) * 0.45f + age * (big ? 0.5f : 0.4f));
                float a = Mathf.Min(1f, age * 12f) * Mathf.Min(1f, k * 2.4f) * (big ? 0.7f : 0.58f);
                Color32 c = p.col.a != 0 ? Mix(p.col, SampleRamp(SmokeRamp, age), age) : SampleRamp(SmokeRamp, age * 1.05f);
                buf.AlphaDisc(ax, ay, r, c, a * 0.45f);
                buf.AlphaDisc(ax + r * 0.05f, ay + r * 0.06f, r * 0.74f, c, a * 0.62f);
                if (age < 0.5f)
                    buf.AlphaDisc(ax - r * 0.22f, ay - r * 0.3f, r * 0.5f, Mix(c, ColWhite, 0.12f), a * 0.4f * (1f - age * 2f));
                break;
            }
            case ParticleType.Dust:
            {
                buf.AlphaDisc(ax, ay, p.size * (0.6f + (1f - k) * 0.9f), p.col, Mathf.Pow(k, 1.3f) * 0.7f);
                break;
            }
            case ParticleType.Grit:
            {
                if (k > 0.25f || SampleBayer(px, py) < k * 4f)
                {
                    buf.Set(px, py, p.col);
                    if (p.size >= 2f)
                    {
                        buf.Set(px + 1, py, p.col);
                        buf.Set(px, py + 1, ScaleColor(p.col, 0.8f));
                        buf.Set(px + 1, py + 1, ScaleColor(p.col, 0.7f));
                    }
                }
                break;
            }
            case ParticleType.Fire:
            {
                float age = 1f - k;
                float seedFrac = p.seed - Mathf.Floor(p.seed);
                float heat = Mathf.Min(0.999f, Mathf.Pow(age, 0.62f) + seedFrac * 0.1f);
                int idx = Mathf.Min(FireRamp.Length - 2, Mathf.FloorToInt(heat * (FireRamp.Length - 1)));
                float r = p.size * (0.55f + 0.45f * Mathf.Min(1f, age * 7f)) * (1f - age * 0.55f);
                Color32 c = FireRamp[idx];

                if (idx >= FireRamp.Length - 2)
                {
                    buf.AlphaDisc(ax, ay, r, c, Mathf.Min(1f, k * 3f) * 0.85f);
                }
                else
                {
                    buf.Disc(ax, ay, r, FireRamp[Mathf.Min(FireRamp.Length - 1, idx + 2)]);
                    buf.Disc(ax - r * 0.16f, ay - r * 0.22f, r * 0.78f, c);
                    if (r > 1.6f)
                        buf.Disc(ax, ay - r * 0.9f, r * 0.42f, c);
                    if (idx <= 3 && r > 1.8f)
                        buf.Disc(ax - r * 0.28f, ay - r * 0.34f, r * 0.36f, FireRamp[Mathf.Max(0, idx - 1)]);
                    if (idx < 6)
                        light.Glow(ax, ay, r * 2.4f + 2f, c, 0.18f * k);
                }
                break;
            }
            case ParticleType.Brand:
            {
                buf.Disc(ax, ay, 1.6f, PalDeepOrange);
                buf.Set(px, py, Mathf.Sin(simTime * 40f + p.seed) > 0f ? PalHot : PalYellow);
                buf.Set(px + 1, py, PalYellow);
                light.Glow(ax, ay, 7f, PalOrange, 0.45f);
                break;
            }
            case ParticleType.Spark:
            {
                Color32 hot = k > 0.6f ? PalHot : (k > 0.3f ? PalYellow : PalOrange);
                float sp = Mathf.Sqrt(p.vx * p.vx + p.vy * p.vy);
                if (sp <= 0.0001f) sp = 1f;
                float ux = p.vx / sp;
                float uy = p.vy / sp;
                float len = Mathf.Min(9f, 1f + sp * 0.011f);
                buf.Line(ax - ux * len, ay - uy * len, ax - ux * len * 0.4f, ay - uy * len * 0.4f, k > 0.5f ? hot : PalDeepOrange);
                buf.Line(ax - ux * len * 0.45f, ay - uy * len * 0.45f, ax, ay, hot);
                light.Glow(ax, ay, 3f, hot, 0.45f * k);
                break;
            }
            case ParticleType.Ember:
            {
                Color32 c = k > 0.5f
                    ? (Mathf.Sin(simTime * 22f + p.seed * 3f) > -0.2f ? PalYellow : PalOrange)
                    : (k > 0.2f ? PalOrange : PalRed);
                buf.Set(px, py, c);
                light.Glow(ax, ay, 3f, c, 0.3f * k);
                break;
            }
        }
    }

    private void DrawFxBack(PxBuffer buf, PxBuffer light)
    {
        for (int i = 0; i < blazes.Count; i++)
        {
            BlazeFx b = blazes[i];
            float k = b.life / b.max;
            float ax = b.x / Px;
            float ay = b.y / Px;
            Color32 c = k > 0.4f
                ? (Mathf.Sin(b.life * 31f + b.x) > 0f ? PalYellow : PalOrange)
                : PalRed;
            buf.Set(Mathf.FloorToInt(ax), Mathf.FloorToInt(ay), c);
            light.Glow(ax, ay, 6f + 5f * k * b.power, PalOrange, 0.3f * k * b.power);
        }
    }

    private void DrawFxFront(PxBuffer buf, PxBuffer light)
    {
        for (int i = 0; i < flashes.Count; i++)
        {
            FlashFx f = flashes[i];
            float k = f.life / f.max;
            float ax = f.x / Px;
            float ay = f.y / Px;
            float r = f.r * (0.8f + 0.2f * k);
            buf.Disc(ax, ay, r + 1.2f, PalDeepOrange);
            buf.Disc(ax, ay, r, k > 0.45f ? PalHot : PalYellow);
            buf.Disc(ax, ay, r * 0.6f, k > 0.45f ? ColWhite : PalHot);
        }

        for (int i = 0; i < rings.Count; i++)
        {
            RingFx r = rings[i];
            float k = r.life / r.max;
            float e = 1f - k * k * k;
            buf.Ring(
                r.x / Px,
                r.y / Px,
                (r.r0 + (r.r1 - r.r0) * e) / Px,
                Mathf.Max(1f, r.thick * k + 0.4f),
                r.color,
                Mathf.Min(1f, k * 1.6f));
        }

        for (int i = 0; i < lights.Count; i++)
        {
            LightFx l = lights[i];
            float k = l.life / l.max;
            light.Glow(l.x / Px, l.y / Px, (l.r / Px) * (0.55f + 0.45f * k), l.color, l.k * k * k);
        }
    }

    private static void DrawScorch(PxBuffer buf, PxBuffer light, float cx, float cy, float t, float rx0, float cool, float fadeAlpha)
    {
        if (fadeAlpha <= 0f) return;

        float rx = rx0 * Mathf.Min(1f, t / 0.08f);
        if (rx <= 0.01f) return;

        const float ry = 4f;
        int yStart = Mathf.FloorToInt(cy);
        int yEnd = Mathf.FloorToInt(cy + 2f);
        int xStart = Mathf.FloorToInt(cx - rx);
        int xEnd = Mathf.CeilToInt(cx + rx);

        for (int y = yStart; y <= yEnd; y++)
        {
            for (int x = xStart; x <= xEnd; x++)
            {
                float dx = (x + 0.5f - cx) / rx;
                float dy = (y + 0.5f - cy) / ry;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 1f) continue;

                if (fadeAlpha < 1f && fadeAlpha <= SampleBayer(x, y)) continue;

                float k = Hash(x * 31 + y);
                float temp = Mathf.Pow(Clamp01(1f - t / cool), 1.4f) * (1.25f - d) - k * 0.35f;
                if (temp > 0.06f)
                {
                    int idx = Mathf.Min(HeatRamp.Length - 1, Mathf.FloorToInt((1f - Mathf.Min(1f, temp)) * (HeatRamp.Length - 1)));
                    Color32 c = HeatRamp[idx];
                    buf.Set(x, y, c);
                    if ((x & 3) == 0)
                        light.Glow(x + 0.5f, y, 6f, c, 0.18f * temp * fadeAlpha);
                }
                else if (d < 0.95f - k * 0.3f || SampleBayer(x, y) < 1f - d)
                {
                    buf.Set(x, y, d < 0.5f ? ColSoot : ColSoot2);
                }
            }
        }
    }

    private static void DrawFloorRing(PxBuffer buf, float x, float gy, float k, float rx, float thick, Color32[] cols, bool back)
    {
        if (k >= 1f || k < 0f) return;

        float r = rx * OutCubic(k);
        Color32 col = cols[Mathf.Min(cols.Length - 1, Mathf.FloorToInt(k * cols.Length))];
        float ry = r * 0.16f;
        float t = Mathf.Max(1f, thick * (1f - k));
        float a = 1.15f - k;

        int n = Mathf.CeilToInt(Mathf.Max(r, ry) * Tau * 1.3f);
        float ryScale = ry / Mathf.Max(1f, r);

        for (int j = 0; j < n; j++)
        {
            float ang = (j / (float)n) * Tau;
            float sa = Mathf.Sin(ang);
            if (back ? (sa >= 0f) : (sa < 0f)) continue;

            float ca = Mathf.Cos(ang);
            for (float off = -t * 0.5f; off <= t * 0.5f; off += 0.5f)
            {
                Dot(buf, x + ca * (r + off), gy + 0.5f + sa * (ry + off * ryScale), col, a);
            }
        }
    }

    private static void DrawRock(PxBuffer buf, in RockBit b, in StonePalette st)
    {
        float x = b.x / Px;
        float y = b.y / Px;
        float r = 0.6f + b.s * 0.75f;
        float fade = Mathf.Min(1f, b.life / 0.5f);
        float lx = Mathf.Cos(b.a) * r * 0.4f;
        float ly = Mathf.Sin(b.a) * r * 0.4f;

        int pyStart = Mathf.FloorToInt(y - r - 1f);
        int pyEnd = Mathf.CeilToInt(y + r + 1f);
        int pxStart = Mathf.FloorToInt(x - r - 1f);
        int pxEnd = Mathf.CeilToInt(x + r + 1f);

        for (int py = pyStart; py <= pyEnd; py++)
        {
            for (int px = pxStart; px <= pxEnd; px++)
            {
                float dx = px + 0.5f - x;
                float dy = py + 0.5f - y;
                float d = Mathf.Sqrt((dx * 1.15f) * (dx * 1.15f) + dy * dy);
                if (d > r + 0.9f || (fade < 1f && fade <= SampleBayer(px, py))) continue;

                float lit = dx * lx + dy * ly;
                Color32 col = d > r
                    ? ColOutline
                    : (lit < -0.4f ? st.light : (lit > 0.6f ? st.shade : st.body));
                buf.Set(px, py, col);
            }
        }
    }

    private void ApplySortingAndScale()
    {
        Vector3 scaleVec = new Vector3(worldScale, worldScale, 1f);

        backColorRenderer.sortingLayerName = opts.sortingLayerName;
        backColorRenderer.sortingOrder = opts.backSortingOrder;
        backColorRenderer.transform.localScale = scaleVec;
        backColorRenderer.enabled = true;

        backLightRenderer.sortingLayerName = opts.sortingLayerName;
        backLightRenderer.sortingOrder = opts.backSortingOrder + 1;
        backLightRenderer.transform.localScale = scaleVec;
        backLightRenderer.enabled = true;

        frontColorRenderer.sortingLayerName = opts.sortingLayerName;
        frontColorRenderer.sortingOrder = opts.frontSortingOrder;
        frontColorRenderer.transform.localScale = scaleVec;
        frontColorRenderer.enabled = true;

        frontLightRenderer.sortingLayerName = opts.sortingLayerName;
        frontLightRenderer.sortingOrder = opts.frontSortingOrder + 1;
        frontLightRenderer.transform.localScale = scaleVec;
        frontLightRenderer.enabled = true;
    }

    private void ReturnToPool()
    {
        isPlaying = false;
        backColorRenderer.enabled = false;
        backLightRenderer.enabled = false;
        frontColorRenderer.enabled = false;
        frontLightRenderer.enabled = false;

        if (poolRoot == null)
        {
            GameObject root = new GameObject("ExplosionVFX_Pool");
            poolRoot = root.transform;
        }

        transform.SetParent(poolRoot, false);
        gameObject.SetActive(false);
        Pool.Push(this);
    }

    private void OnDestroy()
    {
        DestroyTexAndSprite(backColorTex, backColorSprite);
        DestroyTexAndSprite(backLightTex, backLightSprite);
        DestroyTexAndSprite(frontColorTex, frontColorSprite);
        DestroyTexAndSprite(frontLightTex, frontLightSprite);
    }

    private static void DestroyTexAndSprite(Texture2D tex, Sprite sprite)
    {
        if (sprite != null) Destroy(sprite);
        if (tex != null) Destroy(tex);
    }

    private static void EnsureSharedAssets()
    {
        if (sharedAdditiveMaterial != null) return;

        sharedAdditiveMaterial = Resources.Load<Material>("MuzzleGlowAdditive");
        if (sharedAdditiveMaterial == null)
        {
            Shader shader = Shader.Find("Darkzone/AdditiveSprite");
            if (shader != null)
            {
                sharedAdditiveMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            else
            {
                Shader fallback = Shader.Find("Sprites/Default");
                sharedAdditiveMaterial = new Material(fallback) { hideFlags = HideFlags.DontSave };
            }
        }
    }

    private static StonePalette MakeStone(Color32 c)
    {
        return new StonePalette
        {
            light = Mix(ScaleColor(c, 1.35f), ColWhite, 0.08f),
            body = c,
            shade = ScaleColor(c, 0.64f),
            dust = Mix(ScaleColor(c, 1.2f), new Color32(150, 140, 150, 255), 0.3f)
        };
    }

    private static void Dot(PxBuffer buf, float x, float y, Color32 c, float a = 1f)
    {
        int px = Mathf.FloorToInt(x);
        int py = Mathf.FloorToInt(y);
        if (a >= 1f || a > SampleBayer(px, py))
            buf.Set(px, py, c);
    }

    private static float SampleBayer(int x, int y)
    {
        return (Bayer[((y & 3) << 2) | (x & 3)] + 0.5f) / 16f;
    }

    private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

    private static float OutCubic(float t)
    {
        float u = 1f - Clamp01(t);
        return 1f - u * u * u;
    }

    private static float Hash(int n, int k = 0)
    {
        uint v = unchecked((uint)(n + 1 + k * 7919) * 2654435761u);
        return (v % 100000u) / 100000f;
    }

    private static Color32 ScaleColor(Color32 c, float k)
    {
        return new Color32(
            (byte)Mathf.Min(255, Mathf.RoundToInt(c.r * k)),
            (byte)Mathf.Min(255, Mathf.RoundToInt(c.g * k)),
            (byte)Mathf.Min(255, Mathf.RoundToInt(c.b * k)),
            c.a);
    }

    private static Color32 Mix(Color32 c1, Color32 c2, float t)
    {
        float u = 1f - t;
        return new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(c1.r * u + c2.r * t), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c1.g * u + c2.g * t), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c1.b * u + c2.b * t), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c1.a * u + c2.a * t), 0, 255));
    }

    private static Color32 SampleRamp(Color32[] stops, float t)
    {
        float u = Mathf.Clamp(t, 0f, 0.9999f) * (stops.Length - 1);
        int i = Mathf.FloorToInt(u);
        return Mix(stops[i], stops[i + 1], u - i);
    }

    private static Color32 Hex32(int hex)
    {
        return new Color32(
            (byte)((hex >> 16) & 0xff),
            (byte)((hex >> 8) & 0xff),
            (byte)(hex & 0xff),
            255);
    }
}
