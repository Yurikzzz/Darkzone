using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural pixel-art healing (and mana) VFX adapted from Sprite Fusion's heal effect
/// for Darkzone's top-down 2D 32-PPU pixel-art renderer.
/// </summary>
public class HealVFX : MonoBehaviour
{
    public enum Kind
    {
        Heal,
        Mana
    }

    public struct SpawnOptions
    {
        public Kind kind;
        public Vector2 position;
        public Transform target;
        public SpriteRenderer targetRenderer;
        public Color32[] palette;
        public int count;
        public int seed;
        public float scale;
        public int baseSortingOrder;
        public string sortingLayerName;

        public static SpawnOptions Default => new SpawnOptions
        {
            kind = Kind.Heal,
            count = 0,
            seed = 0,
            scale = 0.7f,
            baseSortingOrder = 10,
            sortingLayerName = "Default"
        };
    }

    private const int BufW = 96;
    private const int BufH = 128;
    private const int Cx = 48;
    private const int Fy = 20;
    private const float PixelsPerUnit = 32f;
    private const float Px = 2f;
    private const float FixedStep = 1f / 60f;
    private const float Tau = Mathf.PI * 2f;

    private static readonly int[] Bayer =
    {
        0, 8, 2, 10,
        12, 4, 14, 6,
        3, 11, 1, 9,
        15, 7, 13, 5
    };

    private static readonly Color32 ColWhite = Hex32(0xffffff);
    private static readonly Color32 ColOutline = Hex32(0x1a1422);

    private static readonly Color32[] HealPalette =
    {
        Hex32(0xffffff),
        Hex32(0xe6ffdc),
        Hex32(0xacff92),
        Hex32(0x62e26a),
        Hex32(0x30b55b),
        Hex32(0x20804c),
        Hex32(0x175237),
        Hex32(0x0f3125)
    };

    private static readonly Color32[] ManaPalette =
    {
        Hex32(0xffffff),
        Hex32(0xe4f2ff),
        Hex32(0xa9d4ff),
        Hex32(0x64a4ff),
        Hex32(0x4170f0),
        Hex32(0x3449b8),
        Hex32(0x26307c),
        Hex32(0x171c4a)
    };

    private static readonly string[][] DropSprites =
    {
        new[]
        {
            "..1..",
            "..2..",
            ".122.",
            ".1223",
            "1W223",
            "12223",
            "22234",
            ".334."
        },
        new[]
        {
            ".1.",
            ".2.",
            "1W3",
            "223",
            ".3."
        }
    };

    private static readonly float[] SweepStarts = { 0.1f, 0.65f, 1.2f };

    private static readonly int ShaderPropSpriteUVRect = Shader.PropertyToID("_SpriteUVRect");
    private static readonly int ShaderPropSpritePixelSize = Shader.PropertyToID("_SpritePixelSize");
    private static readonly int ShaderPropSweepT = Shader.PropertyToID("_SweepT");
    private static readonly int ShaderPropFadeK = Shader.PropertyToID("_FadeK");
    private static readonly int ShaderPropColWhite = Shader.PropertyToID("_ColWhite");
    private static readonly int ShaderPropCol1 = Shader.PropertyToID("_Col1");
    private static readonly int ShaderPropCol2 = Shader.PropertyToID("_Col2");

    private struct Particle
    {
        public float x;
        public float y;
        public float vx;
        public float vy;
        public float life;
        public float max;
        public Color32 col;
        public float size;
        public float seed;
    }

    private struct Bit
    {
        public float x;
        public float y;
        public float vy;
        public float life;
        public float max;
        public int s;
        public float seed;
        public float delay;
    }

    private struct Bubble
    {
        public float x;
        public float y;
        public float vy;
        public float life;
        public float max;
        public int r;
        public float seed;
    }

    private sealed class PxBuffer
    {
        public readonly int w;
        public readonly int h;
        public readonly Color32[] data;

        public PxBuffer(int width, int height)
        {
            w = width;
            h = height;
            data = new Color32[width * height];
        }

        public void Clear()
        {
            Array.Clear(data, 0, data.Length);
        }

        public int At(int x, int y)
        {
            return (x < 0 || y < 0 || x >= w || y >= h) ? -1 : y * w + x;
        }

        public void Set(int x, int y, Color32 c)
        {
            int i = At(x, y);
            if (i >= 0)
                data[i] = c;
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

        public void Glow(float cx, float cy, float r, Color32 c, float k)
        {
            if (r < 1f || k <= 0.01f) return;

            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(cx + r));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(cy + r));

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
        public bool Chance(float p) => Next() < p;
    }

    // Shared static pool & cached materials
    private static readonly Stack<HealVFX> Pool = new Stack<HealVFX>(8);
    private static Transform poolRoot;
    private static Material sharedAdditiveMaterial;
    private static Material sharedSweepTemplateMaterial;
    private static int seedCounter = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Pool.Clear();
        poolRoot = null;
        sharedAdditiveMaterial = null;
        sharedSweepTemplateMaterial = null;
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

    private SpriteRenderer sweepRenderer;
    private Material sweepMaterialInstance;
    private MaterialPropertyBlock sweepBlock;

    // Simulation state
    private SpawnOptions opts;
    private Color32[] activePalette = new Color32[8];
    private Rng rng;
    private readonly List<Particle> particles = new List<Particle>(64);
    private readonly List<Bit> glyphs = new List<Bit>(24);
    private readonly List<Bubble> bubbles = new List<Bubble>(24);

    private float simTime;
    private float accumulator;
    private bool isPlaying;
    private bool isMana;
    private float vfxScale;

    /// <summary>
    /// Spawns (or reuses from pool) a procedural heal/mana VFX attached to the given target or position.
    /// </summary>
    public static HealVFX Spawn(SpawnOptions options)
    {
        EnsureSharedAssets();

        HealVFX vfx = null;
        while (Pool.Count > 0 && vfx == null)
        {
            vfx = Pool.Pop();
        }

        if (vfx == null)
        {
            GameObject go = new GameObject("HealVFX");
            vfx = go.AddComponent<HealVFX>();
            vfx.InitializeInstance();
        }

        vfx.gameObject.SetActive(true);
        vfx.Play(options);
        return vfx;
    }

    private void InitializeInstance()
    {
        Vector2 feetPivot = new Vector2(Cx / (float)BufW, Fy / (float)BufH);

        CreateBufferLayer("BackColor", null, out backColorTex, out backColorSprite, out backColorRenderer, out backColorBuf, feetPivot);
        CreateBufferLayer("BackLight", sharedAdditiveMaterial, out backLightTex, out backLightSprite, out backLightRenderer, out backLightBuf, feetPivot);
        CreateBufferLayer("FrontColor", null, out frontColorTex, out frontColorSprite, out frontColorRenderer, out frontColorBuf, feetPivot);
        CreateBufferLayer("FrontLight", sharedAdditiveMaterial, out frontLightTex, out frontLightSprite, out frontLightRenderer, out frontLightBuf, feetPivot);

        GameObject sweepGo = new GameObject("SweepOverlay");
        sweepGo.transform.SetParent(transform, false);
        sweepRenderer = sweepGo.AddComponent<SpriteRenderer>();
        if (sharedSweepTemplateMaterial != null)
        {
            sweepMaterialInstance = new Material(sharedSweepTemplateMaterial) { hideFlags = HideFlags.DontSave };
            sweepRenderer.sharedMaterial = sweepMaterialInstance;
        }
        sweepRenderer.enabled = false;
        sweepBlock = new MaterialPropertyBlock();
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

        buf = new PxBuffer(BufW, BufH);
    }

    private void Play(SpawnOptions options)
    {
        opts = options;
        isMana = opts.kind == Kind.Mana;
        vfxScale = opts.scale > 0.01f ? opts.scale : 0.7f;
        if (string.IsNullOrEmpty(opts.sortingLayerName)) opts.sortingLayerName = "Default";
        if (opts.seed == 0) opts.seed = unchecked((int)((uint)(++seedCounter) * 747796405u + 2891336453u));

        Color32[] srcPal = (opts.palette != null && opts.palette.Length >= 8)
            ? opts.palette
            : (isMana ? ManaPalette : HealPalette);
        Array.Copy(srcPal, activePalette, 8);

        rng = new Rng((uint)opts.seed);
        particles.Clear();
        glyphs.Clear();
        bubbles.Clear();

        simTime = 0f;
        accumulator = 0f;
        isPlaying = true;

        transform.SetParent(null, false);
        transform.position = Vector3.zero;
        transform.rotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        int glyphCount = opts.count > 0 ? opts.count : (isMana ? 14 : 18);
        for (int i = 0; i < glyphCount; i++)
        {
            float life = rng.Range(1f, 1.4f);
            glyphs.Add(new Bit
            {
                x = rng.Range(-46f, 46f),
                y = rng.Range(4f, 70f),
                vy = rng.Range(50f, 90f),
                life = life,
                max = life,
                delay = 0.06f + i * 0.085f + rng.Range(0f, 0.05f),
                s = rng.Chance(0.45f) ? 1 : 0,
                seed = rng.Next() * 1000f
            });
        }

        ApplySortingAndScale();
        UpdateWorldPositions();
        RenderFrame();
    }

    private void Update()
    {
        if (!isPlaying) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        ApplySortingAndScale();
        UpdateWorldPositions();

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
        else if (opts.targetRenderer != null && sweepRenderer.enabled)
        {
            UpdateSweepRenderer();
        }

        if (simTime > 2.8f && particles.Count == 0 && bubbles.Count == 0)
        {
            ReturnToPool();
        }
    }

    private void StepSimulation(float dt)
    {
        simTime += dt;

        // Step glyphs
        for (int i = glyphs.Count - 1; i >= 0; i--)
        {
            Bit b = glyphs[i];
            if (b.delay > 0f)
            {
                b.delay -= dt;
                glyphs[i] = b;
                continue;
            }

            b.life -= dt;
            if (b.life <= 0f)
            {
                glyphs.RemoveAt(i);
                continue;
            }

            b.y += b.vy * dt;
            b.x += Mathf.Sin((b.max - b.life) * 4.5f + b.seed) * 16f * dt;
            glyphs[i] = b;
        }

        // Spawn & step bubbles (mana mode)
        if (isMana && simTime < 1.9f && rng.Chance(0.16f))
        {
            float life = rng.Range(0.6f, 1.1f);
            bubbles.Add(new Bubble
            {
                x = rng.Range(-30f, 30f),
                y = rng.Range(0f, 40f),
                vy = rng.Range(60f, 110f),
                life = life,
                max = life,
                r = rng.Chance(0.3f) ? 2 : 1,
                seed = rng.Next() * 10f
            });
        }

        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            Bubble b = bubbles[i];
            b.life -= dt;
            if (b.life <= 0f)
            {
                bubbles.RemoveAt(i);
                continue;
            }

            b.y += b.vy * dt;
            b.x += Mathf.Sin(simTime * 7f + b.seed) * 22f * dt;
            bubbles[i] = b;
        }

        // Spawn & step sparkle particles
        if (simTime < 2f && rng.Chance(0.45f))
        {
            Color32 pCol = rng.Chance(0.5f) ? activePalette[1] : activePalette[2];
            float pSize = rng.Chance(0.3f) ? rng.Range(1.6f, 2.6f) : rng.Range(0.4f, 0.9f);
            particles.Add(new Particle
            {
                x = rng.Range(-34f, 34f),
                y = rng.Range(0f, 76f),
                vx = rng.Range(-8f, 8f),
                vy = rng.Range(30f, 80f),
                life = rng.Range(0.5f, 0.95f),
                max = 0f, // assigned right below
                col = pCol,
                size = pSize,
                seed = rng.Next() * 100f
            });
            int idx = particles.Count - 1;
            Particle added = particles[idx];
            added.max = added.life;
            particles[idx] = added;
        }

        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle p = particles[i];
            p.life -= dt;
            if (p.life <= 0f)
            {
                particles.RemoveAt(i);
                continue;
            }

            p.vx -= p.vx * 1.6f * dt;
            p.vy = p.vy - p.vy * 1.6f * dt + 10f * dt;
            p.x += p.vx * dt;
            p.y += p.vy * dt;
            particles[i] = p;
        }
    }

    private void ApplySortingAndScale()
    {
        string layerName = opts.targetRenderer != null ? opts.targetRenderer.sortingLayerName : opts.sortingLayerName;
        int playerOrder = opts.targetRenderer != null ? opts.targetRenderer.sortingOrder : opts.baseSortingOrder;

        backColorRenderer.sortingLayerName = layerName;
        backColorRenderer.sortingOrder = playerOrder - 2;
        backColorRenderer.transform.localScale = new Vector3(vfxScale, vfxScale, 1f);
        backColorRenderer.enabled = true;

        backLightRenderer.sortingLayerName = layerName;
        backLightRenderer.sortingOrder = playerOrder - 1;
        backLightRenderer.transform.localScale = new Vector3(vfxScale, vfxScale, 1f);
        backLightRenderer.enabled = true;

        frontColorRenderer.sortingLayerName = layerName;
        frontColorRenderer.sortingOrder = playerOrder + 4;
        frontColorRenderer.transform.localScale = new Vector3(vfxScale, vfxScale, 1f);
        frontColorRenderer.enabled = true;

        frontLightRenderer.sortingLayerName = layerName;
        frontLightRenderer.sortingOrder = playerOrder + 5;
        frontLightRenderer.transform.localScale = new Vector3(vfxScale, vfxScale, 1f);
        frontLightRenderer.enabled = true;

        sweepRenderer.sortingLayerName = layerName;
        sweepRenderer.sortingOrder = playerOrder + 1;
    }

    private void UpdateWorldPositions()
    {
        Vector2 feetPos = GetFeetWorldPosition();
        Vector3 feet3 = new Vector3(feetPos.x, feetPos.y, 0f);

        backColorRenderer.transform.position = feet3;
        backLightRenderer.transform.position = feet3;
        frontColorRenderer.transform.position = feet3;
        frontLightRenderer.transform.position = feet3;
    }

    private Vector2 GetFeetWorldPosition()
    {
        if (opts.targetRenderer != null)
        {
            Bounds b = opts.targetRenderer.bounds;
            return new Vector2(b.center.x, b.min.y);
        }

        if (opts.target != null)
            return opts.target.position;

        return opts.position;
    }

    private float Fade(float t) => 1f - Smooth(1.9f, 2.7f, t);

    private void RenderFrame()
    {
        backColorBuf.Clear();
        backLightBuf.Clear();
        frontColorBuf.Clear();
        frontLightBuf.Clear();

        float k = Fade(simTime);

        // Back layer
        float backK = k * Smooth(0f, 0.2f, simTime);
        for (int h = 0; h < 78; h += 6)
        {
            backLightBuf.Glow(Cx, Fy + h, 22f, activePalette[3], 0.13f * backK * (1f - h / 90f));
        }

        if (isMana)
        {
            DrawHelix(backColorBuf, backLightBuf, false);
        }
        else
        {
            for (int i = 0; i < 22; i++)
            {
                float ph = Frac(simTime * (1.1f + Hash(i, 3) * 0.8f) + Hash(i, 1));
                float sx = Cx + (Hash(i, 2) - 0.5f) * 34f * (1f - ph * 0.3f);
                float sy = Fy + 2f + ph * 74f;
                float a = Mathf.Sin(ph * Mathf.PI) * backK;
                for (int d = 0; d < 5; d++)
                {
                    Color32 col = d == 0 ? activePalette[1] : (d < 3 ? activePalette[2] : activePalette[4]);
                    Dot(backColorBuf, sx, sy - d, col, a * (1f - d / 6f));
                }
            }
        }

        // Front layer
        DrawFloor(frontColorBuf, frontLightBuf, k);
        UpdateSweepRenderer();
        DrawSweepGlow(frontLightBuf);

        if (isMana)
        {
            DrawHelix(frontColorBuf, frontLightBuf, true);
        }

        // Glyphs (crosses for heal, drops for mana)
        for (int i = 0; i < glyphs.Count; i++)
        {
            Bit b = glyphs[i];
            if (b.delay > 0f) continue;

            float age = b.max - b.life;
            float ratio = b.life / b.max;
            float gx = Cx + b.x / Px;
            float gy = Fy + b.y / Px;
            bool glint = Mathf.Sin(age * 14f + b.seed) > 0.75f;
            float alpha = ratio < 0.4f ? ratio / 0.4f : 1f;

            if (isMana)
            {
                int dropIdx = age < 0.05f ? 1 : (b.s != 0 ? 0 : 1);
                DrawDrop(frontColorBuf, gx, gy, dropIdx, alpha, glint || age < 0.1f);
            }
            else
            {
                int big = b.s != 0 ? 4 : 2;
                int armLen = age < 0.05f ? big - 1 : (age < 0.1f ? big + 1 : big);
                DrawCross(frontColorBuf, gx, gy, armLen, b.s, alpha, glint);
            }

            frontLightBuf.Glow(gx, gy, 9f + b.s * 3f, activePalette[2], 0.4f * Mathf.Min(1f, ratio * 2f));
        }

        // Bubbles (mana mode)
        for (int i = 0; i < bubbles.Count; i++)
        {
            Bubble b = bubbles[i];
            float bx = Cx + b.x / Px;
            float by = Fy + b.y / Px;
            if (b.life < 0.07f)
            {
                for (int j = 0; j < 4; j++)
                {
                    int ox = (j & 1) != 0 ? -1 : 1;
                    int oy = (j & 2) != 0 ? -1 : 1;
                    frontColorBuf.Set(Mathf.RoundToInt(bx + ox * (b.r + 1)), Mathf.RoundToInt(by + oy * (b.r + 1)), activePalette[1]);
                }
                continue;
            }

            DrawBubble(frontColorBuf, bx, by, b.r, Mathf.Min(1f, b.life / 0.3f));
            frontLightBuf.Glow(bx, by, 4f + b.r * 2f, activePalette[3], 0.25f);
        }

        // Sparkle particles
        DrawParticles(frontColorBuf, frontLightBuf);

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

    private void DrawFloor(PxBuffer buf, PxBuffer light, float k)
    {
        float uCap = 1f - Clamp01(simTime / 0.45f);
        float w = 19.5f * (1f - uCap * uCap * uCap);
        int wCeil = Mathf.CeilToInt(w);

        for (int dx = -wCeil; dx <= w; dx++)
        {
            float u = Mathf.Abs(dx) / Mathf.Max(1f, w);
            float a = k * Mathf.Sqrt(1f - Mathf.Min(1f, u)) * 1.04f;
            Color32 mainCol = u < 0.3f ? activePalette[1] : (u < 0.65f ? activePalette[2] : activePalette[3]);
            Dot(buf, Cx + dx, Fy, mainCol, a);

            if (u < 0.75f)
            {
                Color32 upperCol = u < 0.35f ? activePalette[2] : activePalette[3];
                Dot(buf, Cx + dx, Fy + 1, upperCol, a * 0.35f);
            }

            if (dx % 5 == 0)
            {
                light.Glow(Cx + dx, Fy, 10f, activePalette[3], 0.22f * k * (1f - u));
            }
        }

        for (int i = 0; i < 8; i++)
        {
            float ph = Frac(simTime * (0.9f + Hash(i, 1) * 0.6f) + Hash(i, 2));
            float x = Cx + (Hash(i, 3) - 0.5f) * 2f * w;
            float a = Mathf.Sin(ph * Mathf.PI) * k;
            Dot(buf, x, Fy + 1f + ph * 22f, ph < 0.25f ? ColWhite : activePalette[1], a);
            Dot(buf, x, Fy + ph * 22f, activePalette[2], a * 0.6f);
        }
    }

    private void DrawHelix(PxBuffer buf, PxBuffer light, bool front)
    {
        float k = Fade(simTime) * Smooth(0f, 0.25f, simTime);
        if (k <= 0f) return;

        for (int s = 0; s < 2; s++)
        {
            for (int i = 0; i < 4; i++)
            {
                float ph = Frac(simTime * 0.5f + i / 4f + s * 0.125f);
                float a = Mathf.Sin(ph * Mathf.PI) * k;
                float rx = 17f - ph * 7f;

                for (int d = 0; d < 14; d++)
                {
                    float th = ph * Tau * 1.6f + s * Mathf.PI + simTime * 2.4f - d * 0.13f;
                    float z = Mathf.Sin(th);
                    if ((z >= 0f) != front) continue;

                    float px = Cx + Mathf.Cos(th) * rx;
                    float py = Fy + 3f + ph * 70f - d * 0.7f;
                    Color32 c = z < 0f
                        ? (d < 5 ? activePalette[3] : activePalette[4])
                        : (d < 1 ? ColWhite : (d < 4 ? activePalette[1] : (d < 8 ? activePalette[2] : activePalette[3])));
                    float ad = a * (1f - d / 15f) * (z < 0f ? 0.75f : 1f);
                    Dot(buf, px, py, c, ad);
                    if (d < 6 && z >= 0f)
                        Dot(buf, px, py - 1f, d < 3 ? activePalette[2] : activePalette[3], ad);
                }

                if (front)
                {
                    float thHead = ph * Tau * 1.6f + s * Mathf.PI + simTime * 2.4f;
                    light.Glow(Cx + Mathf.Cos(thHead) * rx, Fy + 3f + ph * 70f, 6f, activePalette[2], 0.4f * a);
                }
            }
        }
    }

    private void DrawSweepGlow(PxBuffer light)
    {
        float k = Smooth(0f, 0.25f, simTime) * Fade(simTime);
        if (k <= 0f) return;

        float spriteH = 24f;
        if (opts.targetRenderer != null && opts.targetRenderer.sprite != null)
        {
            spriteH = (opts.targetRenderer.bounds.size.y / Mathf.Max(0.01f, vfxScale)) * PixelsPerUnit;
        }

        for (int i = 0; i < SweepStarts.Length; i++)
        {
            float q = (simTime - SweepStarts[i]) / 0.4f;
            if (q < 0f || q > 1.3f) continue;

            float yb = -2f + q * (spriteH + 6f);
            light.Glow(Cx, Fy + yb, 14f, activePalette[2], 0.5f * k * (1f - q / 1.3f));
        }
    }

    private void UpdateSweepRenderer()
    {
        if (opts.targetRenderer == null || opts.targetRenderer.sprite == null || sweepMaterialInstance == null)
        {
            sweepRenderer.enabled = false;
            return;
        }

        float sweepK = Smooth(0f, 0.25f, simTime) * Fade(simTime);
        if (sweepK <= 0f)
        {
            sweepRenderer.enabled = false;
            return;
        }

        Sprite sp = opts.targetRenderer.sprite;
        sweepRenderer.enabled = true;
        sweepRenderer.sprite = sp;
        sweepRenderer.flipX = opts.targetRenderer.flipX;
        sweepRenderer.flipY = opts.targetRenderer.flipY;
        sweepRenderer.transform.position = opts.targetRenderer.transform.position;
        sweepRenderer.transform.rotation = opts.targetRenderer.transform.rotation;
        sweepRenderer.transform.localScale = opts.targetRenderer.transform.lossyScale;

        Texture2D tex = sp.texture;
        float texW = tex != null ? tex.width : 1f;
        float texH = tex != null ? tex.height : 1f;
        Rect texRect = sp.textureRect;

        Vector4 uvRect;
        Vector2[] uvs = sp.uv;
        if (uvs != null && uvs.Length > 0)
        {
            float minU = uvs[0].x;
            float maxU = uvs[0].x;
            float minV = uvs[0].y;
            float maxV = uvs[0].y;
            for (int i = 1; i < uvs.Length; i++)
            {
                if (uvs[i].x < minU) minU = uvs[i].x;
                if (uvs[i].x > maxU) maxU = uvs[i].x;
                if (uvs[i].y < minV) minV = uvs[i].y;
                if (uvs[i].y > maxV) maxV = uvs[i].y;
            }
            uvRect = new Vector4(minU, minV, Mathf.Max(1e-5f, maxU - minU), Mathf.Max(1e-5f, maxV - minV));
        }
        else
        {
            uvRect = new Vector4(texRect.x / texW, texRect.y / texH, texRect.width / texW, texRect.height / texH);
        }

        sweepRenderer.GetPropertyBlock(sweepBlock);
        sweepBlock.SetVector(ShaderPropSpriteUVRect, uvRect);
        sweepBlock.SetVector(ShaderPropSpritePixelSize, new Vector4(texRect.width, texRect.height, 0f, 0f));
        sweepBlock.SetFloat(ShaderPropSweepT, simTime);
        sweepBlock.SetFloat(ShaderPropFadeK, sweepK);
        sweepBlock.SetColor(ShaderPropColWhite, ColWhite);
        sweepBlock.SetColor(ShaderPropCol1, activePalette[1]);
        sweepBlock.SetColor(ShaderPropCol2, activePalette[2]);
        sweepRenderer.SetPropertyBlock(sweepBlock);
    }

    private void DrawCross(PxBuffer buf, float x, float y, int L, int w, float a, bool glint)
    {
        int px = Mathf.RoundToInt(x);
        int py = Mathf.RoundToInt(y);

        bool Ins(int dx, int dy) =>
            (Mathf.Abs(dx) <= w && Mathf.Abs(dy) <= L) ||
            (Mathf.Abs(dy) <= w && Mathf.Abs(dx) <= L);

        for (int dy = -L - 1; dy <= L + 1; dy++)
        {
            for (int dx = -L - 1; dx <= L + 1; dx++)
            {
                Color32 c;
                if (Ins(dx, dy))
                {
                    bool top = !Ins(dx, dy + 1);
                    bool left = !Ins(dx - 1, dy);
                    bool bottom = !Ins(dx, dy - 1);
                    bool right = !Ins(dx + 1, dy);

                    c = w == 0
                        ? (dy > 0 || dx < 0 ? activePalette[1] : activePalette[3])
                        : (top || left ? activePalette[1] : (bottom || right ? activePalette[4] : activePalette[2]));

                    if (glint && ((dx == 0 && dy == 0) || (w > 0 && dx == -w && dy == L)))
                        c = ColWhite;
                }
                else if (Ins(dx - 1, dy) || Ins(dx + 1, dy) || Ins(dx, dy - 1) || Ins(dx, dy + 1))
                {
                    c = ColOutline;
                }
                else
                {
                    continue;
                }

                Dot(buf, px + dx, py + dy, c, a);
            }
        }
    }

    private void DrawDrop(PxBuffer buf, float x, float y, int s, float a, bool glint)
    {
        string[] m = DropSprites[s];
        int h = m.Length;
        int w = m[0].Length;
        int x0 = Mathf.RoundToInt(x) - (w >> 1);
        int y0 = Mathf.RoundToInt(y) - (h >> 1);

        bool Ins(int i, int j) => j >= 0 && j < h && i >= 0 && i < w && m[j][i] != '.';

        for (int j = -1; j <= h; j++)
        {
            for (int i = -1; i <= w; i++)
            {
                char ch = '\0';
                if (Ins(i, j))
                    ch = m[j][i];
                else if (Ins(i - 1, j) || Ins(i + 1, j) || Ins(i, j - 1) || Ins(i, j + 1))
                    ch = 'o';

                if (ch == '\0') continue;

                Color32 col;
                if (ch == 'o')
                    col = ColOutline;
                else if (ch == 'W' || (glint && ch == '1'))
                    col = ColWhite;
                else
                    col = activePalette[ch - '0'];

                Dot(buf, x0 + i, y0 + (h - 1 - j), col, a);
            }
        }
    }

    private void DrawBubble(PxBuffer buf, float x, float y, int r, float a)
    {
        int px = Mathf.RoundToInt(x);
        int py = Mathf.RoundToInt(y);

        for (int j = -r - 1; j <= r + 1; j++)
        {
            for (int i = -r - 1; i <= r + 1; i++)
            {
                float d = Mathf.Sqrt(i * i + j * j);
                if (Mathf.Abs(d - r) < 0.6f || (r == 1 && Mathf.Abs(i) + Mathf.Abs(j) == 1))
                {
                    Color32 col = (i < 0 && j > 0) ? activePalette[1] : (j < 0 ? activePalette[4] : activePalette[2]);
                    Dot(buf, px + i, py + j, col, a);
                }
            }
        }
    }

    private void DrawParticles(PxBuffer buf, PxBuffer light)
    {
        for (int i = 0; i < particles.Count; i++)
        {
            Particle p = particles[i];
            float k = p.life / p.max;
            float ax = Cx + p.x / Px;
            float ay = Fy + p.y / Px;
            int px = Mathf.FloorToInt(ax);
            int py = Mathf.FloorToInt(ay);
            float tw = 0.6f + 0.4f * Mathf.Sin(simTime * (8f + (p.seed % 5f)) + p.seed);

            if (p.size < 1f)
            {
                if (tw * k > 0.25f)
                    buf.Set(px, py, tw > 0.8f ? ColWhite : p.col);
                light.Glow(ax, ay, 3f, p.col, 0.4f * k * tw);
                continue;
            }

            int arm = Mathf.Max(1, Mathf.RoundToInt(p.size * tw * Mathf.Min(1f, k * 3f)));
            Color32 tip = ScaleColor(p.col, 0.75f);

            for (int d = 1; d <= arm; d++)
            {
                Color32 cc = (d == arm && arm > 1) ? tip : p.col;
                buf.Set(px + d, py, cc);
                buf.Set(px - d, py, cc);
                buf.Set(px, py + d, cc);
                buf.Set(px, py - d, cc);
            }

            if (arm >= 3)
            {
                for (int j = 0; j < 4; j++)
                {
                    int ox = (j & 1) != 0 ? -1 : 1;
                    int oy = (j & 2) != 0 ? -1 : 1;
                    buf.Set(px + ox, py + oy, tip);
                }
            }

            buf.Set(px, py, ColWhite);
            light.Glow(ax, ay, 3f + arm * 2f, p.col, 0.5f * k * tw);
        }
    }

    private void ReturnToPool()
    {
        isPlaying = false;
        backColorRenderer.enabled = false;
        backLightRenderer.enabled = false;
        frontColorRenderer.enabled = false;
        frontLightRenderer.enabled = false;
        sweepRenderer.enabled = false;

        if (poolRoot == null)
        {
            GameObject root = new GameObject("HealVFX_Pool");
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
        if (sweepMaterialInstance != null) Destroy(sweepMaterialInstance);
    }

    private static void DestroyTexAndSprite(Texture2D tex, Sprite sprite)
    {
        if (sprite != null) Destroy(sprite);
        if (tex != null) Destroy(tex);
    }

    private static void EnsureSharedAssets()
    {
        if (sharedAdditiveMaterial == null)
        {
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

        if (sharedSweepTemplateMaterial == null)
        {
            sharedSweepTemplateMaterial = Resources.Load<Material>("HealSweepOverlay");
            if (sharedSweepTemplateMaterial == null)
            {
                Shader shader = Shader.Find("Darkzone/HealSweepOverlay");
                if (shader != null)
                {
                    sharedSweepTemplateMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                }
            }
        }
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

    private static float Smooth(float a, float b, float x)
    {
        float t = Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static float Frac(float x) => x - Mathf.Floor(x);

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

    private static Color32 Hex32(int hex)
    {
        return new Color32(
            (byte)((hex >> 16) & 0xff),
            (byte)((hex >> 8) & 0xff),
            (byte)(hex & 0xff),
            255);
    }
}
