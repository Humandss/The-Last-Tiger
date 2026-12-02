using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 탄약고 유폭 뒤 연출 (AmmoRackEffects.TriggerAmmoExplosion이 첫 폭발·충격파·포탑 날아감 다음에 부름). 시간 순서:
///  ① 파편·잔해 (0초): 불붙은 쇳조각·적재물 조각이 연기 꼬리를 끌며 사방으로 날아가 떨어짐 (12~18개)
///  ② 불기둥 (0~6초): 포탑 구멍·해치에서 장약이 타며 불길이 위로 뿜어져 나옴. 처음 세고 점점 잦아듦
///  ③ 연쇄 유폭 (1~20초): 남은 탄이 하나씩 터짐 — 섬광·불똥·"펑" 소리, 가끔 작은 파편
///  ④ 불타는 잔해 (0.5초~약 90초): 검은 연기 기둥이 하늘로 솟고 바람에 기울며 퍼짐, 차체는 3초에 걸쳐 검게 그을림
/// 파티클 시스템은 종류별로 하나씩 만들어 모든 전차가 같이 씀 (월드 좌표에서 그 자리에 뿜음). 시간 진행은 늘 살아 있는 풀 관리자에서.
/// </summary>
public static class CookOffFx
{
    private static ParticleSystem _flame, _embers, _flash, _debris, _soot;
    private static Material _addMat, _alphaMat;

    public static void Play(Transform anchor, Transform tankRoot, SoundController sound)
    {
        if (anchor == null || PoolManager.Instance == null || !Ensure()) return;
        PoolManager.Instance.StartCoroutine(Run(anchor, tankRoot, sound));
    }

    private static IEnumerator Run(Transform anchor, Transform root, SoundController sound)
    {
        Vector3 Up() => root != null ? root.up : Vector3.up;
        Vector3 At() => anchor != null ? anchor.position + Up() * 0.4f : Vector3.zero;

        // ① 파편·잔해
        Debris(At(), Up(), Random.Range(12, 19), 1f);
        if (root != null) PoolManager.Instance.StartCoroutine(Char(root, 3f));

        float t = 0f, nextPop = Random.Range(1f, 2.2f), smokeAcc = 0f, flameAcc = 0f;
        const float JetEnd = 6f, PopEnd = 20f, SmokeEnd = 90f;
        while (t < SmokeEnd && anchor != null)
        {
            float dt = Time.deltaTime;
            t += dt;
            Vector3 p = At(), up = Up();
            // ② 불기둥: 초당 60개 → 0으로 (처음 세게)
            if (t < JetEnd)
            {
                float k = 1f - t / JetEnd;
                flameAcc += dt * 70f * k * k;
                while (flameAcc >= 1f) { flameAcc -= 1f; Flame(p, up, 0.5f + 0.5f * k); }
            }
            // ③ 연쇄 유폭
            if (t < PopEnd && t >= nextPop)
            {
                nextPop = t + Random.Range(0.4f, 2.5f) * Mathf.Lerp(1f, 1.8f, t / PopEnd);   // 시간이 지날수록 드문드문
                CookOff(p, up);
                if (sound != null) sound.PlayAmmoPop();
                if (Random.value < 0.3f) Debris(p, up, Random.Range(2, 5), 0.6f);
            }
            // ④ 검은 연기 기둥: 처음 짙게(초당 4개) → 점점 옅게(초당 1개)
            if (t > 0.5f)
            {
                smokeAcc += dt * Mathf.Lerp(4f, 1f, t / SmokeEnd);
                while (smokeAcc >= 1f) { smokeAcc -= 1f; Soot(p, up, 1f - t / SmokeEnd); }
            }
            yield return null;
        }
    }

    // ── 일반 화재 연출(FireDressFx)이 같이 쓰는 입구 ──────────
    public static bool Ready() => Ensure();
    public static void FireFlame(Vector3 p, Vector3 up, float power) { if (Ensure()) Flame(p, up, power); }
    public static void FireEmber(Vector3 p, Vector3 up, float speed)
    {
        if (!Ensure()) return;
        Vector3 d = (up + Random.insideUnitSphere * 0.5f).normalized;
        _embers.Emit(new ParticleSystem.EmitParams
        {
            position = p, velocity = d * speed + Random.insideUnitSphere * 0.4f,
            startSize = Random.Range(0.03f, 0.07f), startLifetime = Random.Range(1f, 2.4f),
            startColor = Color.Lerp(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.45f, 0.12f), Random.value),
        }, 1);
    }
    /// <summary>기름 타는 검은 연기 한 줌 (density 0~1: 짙기)</summary>
    public static void FireSmoke(Vector3 p, Vector3 up, float density)
    {
        if (!Ensure()) return;
        _soot.Emit(new ParticleSystem.EmitParams
        {
            position = p + up * 0.8f + Random.insideUnitSphere * 0.4f,
            velocity = up * Random.Range(2f, 3.5f) + new Vector3(0.8f, 0f, 0.35f) + Random.insideUnitSphere * 0.4f,
            startSize = Random.Range(1.4f, 2.4f),
            startLifetime = Random.Range(8f, 12f),
            startColor = new Color(0.1f, 0.09f, 0.08f, Mathf.Lerp(0.25f, 0.6f, density)),
            rotation = Random.Range(0f, 360f),
        }, 1);
    }
    public static void FireFlash(Vector3 p, float size) { if (Ensure()) _flash.Emit(new ParticleSystem.EmitParams { position = p, startSize = size, startLifetime = 0.12f, startColor = new Color(1f, 0.7f, 0.35f) }, 1); }

    // ── 하나씩 뿜기 ─────────────────────────────────────
    private static void Flame(Vector3 p, Vector3 up, float power)
    {
        Vector3 d = (up + Random.insideUnitSphere * 0.22f).normalized;
        var ep = new ParticleSystem.EmitParams
        {
            position = p + Random.insideUnitSphere * 0.25f,
            velocity = d * Random.Range(7f, 14f) * power,
            startSize = Random.Range(0.9f, 1.8f) * (0.6f + 0.4f * power),
            startLifetime = Random.Range(0.45f, 0.9f),
            startColor = Color.Lerp(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.45f, 0.12f), Random.value),
            rotation = Random.Range(0f, 360f),
        };
        _flame.Emit(ep, 1);
    }

    private static void CookOff(Vector3 p, Vector3 up)
    {
        Vector3 at = p + Random.insideUnitSphere * 0.5f + up * Random.Range(0f, 0.5f);
        _flash.Emit(new ParticleSystem.EmitParams { position = at, startSize = Random.Range(1.6f, 2.8f), startLifetime = 0.09f, startColor = new Color(1f, 0.8f, 0.5f) }, 1);
        int n = Random.Range(18, 32);
        for (int i = 0; i < n; i++)
        {
            Vector3 d = Vector3.Slerp(up, Random.onUnitSphere, Random.Range(0.2f, 0.75f));
            _embers.Emit(new ParticleSystem.EmitParams
            {
                position = at,
                velocity = d.normalized * Random.Range(6f, 20f),
                startSize = Random.Range(0.04f, 0.1f),
                startLifetime = Random.Range(0.5f, 1.4f),
                startColor = Color.Lerp(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.5f, 0.15f), Random.value),
            }, 1);
        }
        for (int i = 0; i < 3; i++)   // 터진 자리의 짧은 불꽃
            Flame(at, up, 0.5f);
    }

    private static void Debris(Vector3 p, Vector3 up, int n, float power)
    {
        for (int i = 0; i < n; i++)
        {
            Vector3 d = Vector3.Slerp(up, Random.onUnitSphere, Random.Range(0.25f, 0.85f));
            if (Vector3.Dot(d, up) < 0.1f) d += up * 0.4f;
            _debris.Emit(new ParticleSystem.EmitParams
            {
                position = p + Random.insideUnitSphere * 0.4f,
                velocity = d.normalized * Random.Range(9f, 26f) * power,
                angularVelocity = Random.Range(-400f, 400f),
                startSize = Random.Range(0.15f, 0.5f) * power,
                startLifetime = Random.Range(2f, 3.5f),
                startColor = new Color(0.12f, 0.1f, 0.09f, 1f),
                rotation = Random.Range(0f, 360f),
            }, 1);
        }
    }

    private static void Soot(Vector3 p, Vector3 up, float fresh)
    {
        _soot.Emit(new ParticleSystem.EmitParams
        {
            position = p + up * 1.2f + Random.insideUnitSphere * 0.6f,   // 땅·차체에 묻혀 잘려 보이지 않게 조금 위에서
            velocity = up * Random.Range(2.5f, 4.5f) + new Vector3(0.9f, 0f, 0.4f) + Random.insideUnitSphere * 0.5f,   // 약한 바람
            startSize = Random.Range(2f, 3.5f) * Mathf.Lerp(0.7f, 1f, fresh),
            startLifetime = Random.Range(12f, 18f),
            startColor = new Color(0.08f, 0.075f, 0.07f, Mathf.Lerp(0.35f, 0.7f, fresh)),
            rotation = Random.Range(0f, 360f),
        }, 1);
    }

    /// <summary>차체를 서서히 검게 그을림 (재질 색을 낮춤, 재질 자체는 안 바꿈)</summary>
    private static IEnumerator Char(Transform root, float seconds)
    {
        var rends = new List<Renderer>();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            if (r.GetComponentInParent<ParticleSystem>() == null) rends.Add(r);
        var mpb = new MaterialPropertyBlock();
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            float k = Mathf.Lerp(1f, 0.28f, Mathf.SmoothStep(0f, 1f, t / seconds));
            var c = new Color(k, k * 0.97f, k * 0.94f, 1f);
            foreach (var r in rends)
            {
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb);
            }
            yield return null;
        }
    }

    // ── 파티클 시스템 만들기 ──────────────────────────────
    private static bool Ensure()
    {
        if (_flame != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        var soft = Dot(64, 1.6f);
        _addMat = Mat(sh, soft, true, "CookOffAdd");
        _alphaMat = Mat(sh, Puff(128), false, "CookOffSmoke");
        EnableSoftParticles(_alphaMat);

        _flame = Make("CookOffFlame", _addMat, -0.15f, 0f, 400);
        Fade(_flame, new[] { (0f, 1f), (0.5f, 0.7f), (1f, 0f) }, new Color(1f, 0.6f, 0.3f));
        Grow(_flame, 0.6f, 1.8f);

        _embers = Make("CookOffEmbers", _addMat, 1f, 0.4f, 800);
        Fade(_embers, new[] { (0f, 1f), (0.7f, 0.8f), (1f, 0f) }, new Color(1f, 0.4f, 0.1f));
        var er = _embers.GetComponent<ParticleSystemRenderer>(); er.renderMode = ParticleSystemRenderMode.Stretch; er.velocityScale = 0.03f; er.lengthScale = 1.2f;

        _flash = Make("CookOffFlash", _addMat, 0f, 0f, 50);

        _debris = Make("CookOffDebris", _alphaMat, 1f, 0.15f, 300);
        var tr = _debris.trails;                                         // 불붙은 조각이 끄는 연기 꼬리
        tr.enabled = true; tr.lifetime = new ParticleSystem.MinMaxCurve(0.6f); tr.minVertexDistance = 0.25f;
        tr.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 3f));
        var tg = new Gradient();
        tg.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.55f, 0.2f), 0f), new GradientColorKey(new Color(0.25f, 0.23f, 0.22f), 0.3f), new GradientColorKey(new Color(0.3f, 0.3f, 0.3f), 1f) },
                   new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
        tr.colorOverTrail = tg;
        tr.inheritParticleColor = false;
        _debris.GetComponent<ParticleSystemRenderer>().trailMaterial = _alphaMat;

        _soot = Make("CookOffSoot", _alphaMat, -0.01f, 0.05f, 1500);
        Fade(_soot, new[] { (0f, 0f), (0.06f, 1f), (0.5f, 0.6f), (1f, 0f) }, Color.white);
        Grow(_soot, 0.8f, 4f);
        var rot = _soot.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        return true;
    }

    /// <summary>
    /// 연기 한 줌 텍스처: 가장자리가 구름처럼 울퉁불퉁하고(여러 겹 노이즈로 반지름을 흔듦), 바깥으로 갈수록 아주 부드럽게 사라짐,
    /// 안쪽도 짙고 옅은 얼룩이 있음. 네 모서리 근처(반지름 0.92 밖)는 완전히 투명 → 겹쳐도 네모난 판이 드러나지 않음.
    /// (예전: 매끈한 원뿔 모양이라 큰 입자가 겹치면 판처럼, 땅에 묻히면 잘린 곧은 선이 보였음)
    /// </summary>
    internal static Texture2D Puff(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        float Fbm(float x, float y)
        {
            float v = 0f, a = 0.5f, f = 1f;
            for (int o = 0; o < 4; o++) { v += a * Mathf.PerlinNoise(x * f + 17.3f * o, y * f + 5.1f * o); a *= 0.5f; f *= 2f; }
            return v;
        }
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                // 가장자리 반지름을 방향마다 흔듦 (뭉게뭉게)
                float edge = 0.62f + 0.22f * Fbm(Mathf.Cos(ang) * 2.2f + 3f, Mathf.Sin(ang) * 2.2f + 3f);
                float a = 1f - Mathf.SmoothStep(edge * 0.35f, edge, r);
                a *= 0.55f + 0.45f * Fbm(x * 0.05f, y * 0.05f);          // 안쪽 얼룩
                if (r > 0.92f) a = 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
        tex.Apply(true);
        return tex;
    }

    /// <summary>
    /// 연기가 땅·전차에 닿는 곳을 부드럽게 (소프트 파티클): 주 카메라에 깊이 텍스처를 켜고 재질에 소프트 파티클을 켬.
    /// 큰 연기 판이 땅에 반쯤 묻혀 곧은 선으로 잘려 보이던 것을 없앰. 깊이를 켤 수 없으면 그냥 둠
    /// </summary>
    internal static void EnableSoftParticles(Material m)
    {
        var cam = Camera.main;
        if (cam == null) return;
        var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (data == null) return;
        data.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
        m.EnableKeyword("_SOFTPARTICLES_ON");
        m.SetFloat("_SoftParticlesEnabled", 1f);
        m.SetFloat("_SoftParticlesNearFadeDistance", 0f);
        m.SetFloat("_SoftParticlesFarFadeDistance", 2.5f);
        m.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 2.5f, 0f, 0f));
        // 카메라 바로 앞의 큰 연기가 화면을 판처럼 덮지 않게 가까우면 옅게
        m.EnableKeyword("_FADING_ON");
        m.SetFloat("_CameraFadingEnabled", 1f);
        m.SetFloat("_CameraNearFadeDistance", 1f);
        m.SetFloat("_CameraFarFadeDistance", 4f);
        m.SetVector("_CameraFadeParams", new Vector4(1f, 1f / 3f, 0f, 0f));
    }

    internal static Texture2D Dot(int n, float pow, bool noisy = false)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = Mathf.Pow(a, pow);
                if (noisy) a *= 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.12f, y * 0.12f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        return tex;
    }

    internal static Material Mat(Shader sh, Texture2D tex, bool additive, string name)
    {
        var m = new Material(sh) { name = name };
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    internal static ParticleSystem Make(string name, Material mat, float gravity, float drag, int max)
    {
        var go = new GameObject(name);
        Object.DontDestroyOnLoad(go);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false; main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = gravity; main.maxParticles = max;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;      // 화면 밖에서 멈췄다 다시 이어지며 툭 튀지 않게
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        if (drag > 0f) { var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 1000f; lv.drag = drag; }
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    internal static void Fade(ParticleSystem ps, (float t, float a)[] alpha, Color end)
    {
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        var ak = new GradientAlphaKey[alpha.Length];
        for (int i = 0; i < alpha.Length; i++) ak[i] = new GradientAlphaKey(alpha[i].a, alpha[i].t);
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(end, 1f) }, ak);
        col.color = g;
    }

    internal static void Grow(ParticleSystem ps, float from, float to)
    {
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, from, 1f, to));
    }
}
