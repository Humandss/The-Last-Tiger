using UnityEngine;

/// <summary>
/// 도탄 효과: 포탄이 장갑을 비스듬히 긁고 튕겨 나갈 때 나는 불똥 줄기.
/// 관통·비관통(폭발 불꽃 + 연기)과 달리 폭발은 없고, 긁힌 자리에서 튕겨 나가는 방향으로 하얗게 달아오른 쇳가루가
/// 길게 늘어지며 흩날리고, 짧은 섬광과 옅은 쇳가루 먼지만 남음. 구경이 클수록 불똥이 많고 멀리 날아감.
/// 파티클 시스템 하나를 모든 도탄이 같이 씀 (Emit으로 그 자리에 뿌림).
/// </summary>
public static class RicochetSparks
{
    private static ParticleSystem _sparks, _flash, _dust;

    public static void Emit(Vector3 point, Vector3 outDir, Vector3 normal, float caliberMm)
    {
        if (_sparks == null && !Build()) return;
        if (outDir.sqrMagnitude < 1e-6f) outDir = normal;
        outDir.Normalize();
        float k = Mathf.Clamp(caliberMm / 88f, 0.6f, 1.6f);

        // 불똥: 튕겨 나가는 방향을 중심으로 좁은 원뿔, 일부는 장갑면을 따라 퍼짐
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        int n = Mathf.RoundToInt(48 * k);   // 실제 도탄은 관통보다 불똥이 훨씬 많이 튐 (강철 표면을 긁고 지나가며 쇳가루가 달아오름)
        for (int i = 0; i < n; i++)
        {
            Vector3 d = Vector3.Slerp(outDir, Random.onUnitSphere, Random.Range(0.05f, 0.35f));
            if (Vector3.Dot(d, normal) < 0.02f) d = Vector3.ProjectOnPlane(d, normal).normalized + normal * 0.05f;   // 장갑 속으로는 안 들어감
            ep.position = point + normal * 0.03f;
            ep.velocity = d.normalized * Random.Range(18f, 55f) * Mathf.Sqrt(k);
            ep.startLifetime = Random.Range(0.12f, 0.45f);
            ep.startSize = Random.Range(0.025f, 0.06f) * k;
            ep.startColor = Color.Lerp(new Color(1f, 0.95f, 0.75f), new Color(1f, 0.55f, 0.15f), Random.value);
            _sparks.Emit(ep, 1);
        }
        // 굵은 쇳조각·도료 조각: 덜 빠르고 오래 날며 떨어짐 (어둡게 식어 가는 주황)
        for (int i = 0; i < Mathf.RoundToInt(10 * k); i++)
        {
            Vector3 d = Vector3.Slerp(outDir, Random.onUnitSphere, Random.Range(0.15f, 0.5f));
            if (Vector3.Dot(d, normal) < 0.05f) d = Vector3.ProjectOnPlane(d, normal).normalized + normal * 0.1f;
            ep.position = point + normal * 0.03f;
            ep.velocity = d.normalized * Random.Range(6f, 16f) * Mathf.Sqrt(k);
            ep.startLifetime = Random.Range(0.6f, 1.2f);
            ep.startSize = Random.Range(0.04f, 0.08f) * k;
            ep.startColor = new Color(1f, 0.45f, 0.12f, 0.9f);
            _sparks.Emit(ep, 1);
        }
        // 맞은 순간 섬광 (작고 짧게)
        var fp = new ParticleSystem.EmitParams { position = point + normal * 0.05f, startSize = 0.6f * k, startLifetime = 0.07f, startColor = new Color(1f, 0.85f, 0.55f, 1f) };
        _flash.Emit(fp, 1);
        // 옅은 쇳가루·도료 먼지 (회색, 튕긴 쪽으로 조금 끌려감)
        for (int i = 0; i < 4; i++)
        {
            var dp = new ParticleSystem.EmitParams
            {
                position = point + normal * 0.08f,
                velocity = (outDir * 1.5f + Random.insideUnitSphere * 0.6f) * k,
                startSize = Random.Range(0.25f, 0.45f) * k,
                startLifetime = Random.Range(0.8f, 1.4f),
                startColor = new Color(0.55f, 0.53f, 0.5f, 0.35f),
            };
            _dust.Emit(dp, 1);
        }
    }

    // ── 땅(흙)에 맞았을 때: 불꽃 없이 흙덩이·흙먼지 ─────────────
    // ricochet = 얕게 맞고 튕김 → 튕겨 나가는 방향으로 낮게 흙을 긁어 올림 (물수제비처럼 길쭉한 흙 자국)
    // 아니면 박힘 → 위로 흙기둥이 솟음 (철갑탄이 땅을 파고드는 모습)
    private static ParticleSystem _clods, _dirtDust;

    // ── 관통 구멍 연기: 뚫린 구멍에서 몇 초 동안 가늘게 피어오름 (달아오른 쇠, 안에서 터진 작약·타는 도료) ─────
    // 전차에 붙어서 같이 움직이고, 연기는 세상에 남아 바람 없이 위로 흩어짐. 동시에 최대 MaxHoleSmoke개 (넘으면 가장 오래된 것부터 끔)
    private static Material _smokeMat;
    private const int MaxHoleSmoke = 12;
    private static readonly System.Collections.Generic.Queue<GameObject> _holes = new System.Collections.Generic.Queue<GameObject>();

    /// <summary>관통 구멍에서 연기. exploded = 안에서 작약이 터짐 → 더 짙고 오래</summary>
    public static void HoleSmoke(Vector3 point, Vector3 normal, Transform attachTo, float caliberMm, bool exploded)
    {
        if (_sparks == null && !Build()) return;
        if (_smokeMat == null) return;
        float k = Mathf.Clamp(caliberMm / 88f, 0.6f, 1.6f);
        float dur = (exploded ? 10f : 6f) * Mathf.Lerp(0.85f, 1.2f, (k - 0.6f) / 1f);

        var go = new GameObject("HoleSmoke");
        go.transform.SetPositionAndRotation(point + normal * 0.03f, Quaternion.LookRotation(normal));
        if (attachTo != null) go.transform.SetParent(attachTo, true);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = dur;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f * k, 0.28f * k);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.04f;                                   // 뜨거운 연기는 위로
        float shade = exploded ? 0.22f : 0.38f;
        main.startColor = new Color(shade, shade, shade * 0.95f, 1f);
        main.maxParticles = 80;
        var em = ps.emission;
        em.rateOverTime = new ParticleSystem.MinMaxCurve(exploded ? 9f : 6f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));   // 처음 짙고 점점 가늘어짐
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 18f; shape.radius = 0.02f * k;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f); vel.y = new ParticleSystem.MinMaxCurve(0.25f, 0.55f); vel.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 3.5f));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.85f, 0.85f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(exploded ? 0.55f : 0.4f, 0.12f), new GradientAlphaKey(0.18f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _smokeMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        Object.Destroy(go, dur + 5f);

        _holes.Enqueue(go);
        while (_holes.Count > MaxHoleSmoke)
        {
            var old = _holes.Dequeue();
            if (old != null) { var ops = old.GetComponent<ParticleSystem>(); if (ops != null) ops.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }
    }

    public static void EmitDirt(Vector3 point, Vector3 inDir, Vector3 normal, float caliberMm, bool ricochet)
    {
        if (_sparks == null && !Build()) return;
        float k = Mathf.Clamp(caliberMm / 88f, 0.6f, 1.6f);
        Vector3 up = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
        Vector3 along = Vector3.ProjectOnPlane(inDir, up);
        along = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.Cross(up, Vector3.right).normalized;
        Vector3 main = ricochet ? (along * 0.85f + up * 0.35f).normalized : (up * 0.9f - along * 0.15f).normalized;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        // 크기 기준 (88mm): 박히면 흙기둥 약 3~5m, 흙먼지 구름 지름 5~8m가 몇 초 남음 (교전 거리 0.5~1.5km에서도 보이게)
        //  예전엔 흙덩이 4~14cm·먼지 1m 남짓이라 멀리서는 거의 안 보였음
        int clods = Mathf.RoundToInt((ricochet ? 45 : 70) * k);
        for (int i = 0; i < clods; i++)
        {
            Vector3 d = Vector3.Slerp(main, Random.onUnitSphere, Random.Range(0.05f, ricochet ? 0.3f : 0.38f));
            if (Vector3.Dot(d, up) < 0.08f) d += up * 0.25f;
            ep.position = point + up * 0.1f + along * (ricochet ? Random.Range(0f, 2.5f) : 0f) + Random.insideUnitSphere * 0.25f;
            ep.velocity = d.normalized * Random.Range(5f, ricochet ? 13f : 16f) * Mathf.Sqrt(k);
            ep.startLifetime = Random.Range(1.0f, 2.0f);
            ep.startSize = Random.Range(0.12f, 0.4f) * k;
            float g = Random.Range(0.16f, 0.28f);
            ep.startColor = new Color(g * 1.25f, g, g * 0.7f, 1f);   // 젖은 흙 ~ 마른 흙
            _clods.Emit(ep, 1);
        }
        // 흙기둥: 처음 순간 솟구치는 짙은 흙 (먼지 입자를 크고 빠르게)
        int column = Mathf.RoundToInt((ricochet ? 6 : 10) * k);
        for (int i = 0; i < column; i++)
        {
            float t = (float)i / Mathf.Max(1, column - 1);
            var cp = new ParticleSystem.EmitParams
            {
                position = point + up * 0.3f + (ricochet ? along * t * 2.5f : Random.insideUnitSphere * 0.3f),
                velocity = (main * Random.Range(4f, ricochet ? 7f : 10f) + Random.insideUnitSphere * 1.2f) * Mathf.Sqrt(k),
                startSize = Random.Range(1.2f, 2.4f) * k,
                startLifetime = Random.Range(1.2f, 2.2f),
                startColor = new Color(0.3f, 0.25f, 0.18f, 0.85f),
            };
            _dirtDust.Emit(cp, 1);
        }
        // 흙먼지 구름: 낮게 퍼지며 오래 남음
        int puffs = Mathf.RoundToInt((ricochet ? 12 : 16) * k);
        for (int i = 0; i < puffs; i++)
        {
            float t = (float)i / Mathf.Max(1, puffs - 1);
            var dp = new ParticleSystem.EmitParams
            {
                position = point + up * 0.5f + (ricochet ? along * t * 3f : Vector3.zero) + Random.insideUnitSphere * 0.6f,
                velocity = (main * Random.Range(1f, 3f) + Random.insideUnitSphere * 1.5f) * k,
                startSize = Random.Range(2f, 3.5f) * k,
                startLifetime = Random.Range(3f, 5.5f),
                startColor = new Color(0.45f, 0.39f, 0.3f, 0.5f),
            };
            _dirtDust.Emit(dp, 1);
        }
    }

    private static Texture2D SoftDot()
    {
        const int N = 32;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        return tex;
    }

    private static Material MakeMat(Shader sh, Texture2D tex, bool additive)
    {
        var m = new Material(sh) { name = additive ? "RicochetSpark" : "RicochetDust" };
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.SrcAlpha));
        m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) m.EnableKeyword("_BLENDMODE_ADD");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    private static ParticleSystem MakePS(string name, Material mat, float gravity, bool stretch, float drag)
    {
        var go = new GameObject(name);
        Object.DontDestroyOnLoad(go);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = gravity;
        main.maxParticles = 600;
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        if (drag > 0f) { var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 1000f; lv.drag = drag; }
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.6f, 0.3f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (stretch) { r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.03f; r.lengthScale = 1.5f; }
        ps.Play();
        return ps;
    }

    /// <summary>게임 시작 로딩 때 미리 만들어 둠 (GamePrewarm)</summary>
    public static bool Prewarm() => _sparks != null || Build();

    private static bool Build()
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        var tex = SoftDot();
        var add = MakeMat(sh, tex, true);
        var alpha = MakeMat(sh, tex, false);
        _smokeMat = alpha;
        _sparks = MakePS("RicochetSparks", add, 1.2f, true, 0.8f);
        _flash = MakePS("RicochetFlash", add, 0f, false, 0f);
        _dust = MakePS("RicochetDust", alpha, -0.02f, false, 1.5f);
        var dustCol = _dust.colorOverLifetime;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.5f, 0f), new GradientAlphaKey(0f, 1f) });
        dustCol.color = g;
        var sz = _dust.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2f));

        // 흙덩이 (불투명에 가까운 갈색, 무겁게 떨어짐) · 흙먼지 (천천히 퍼지며 가라앉음)
        _clods = MakePS("GroundClods", alpha, 2.2f, false, 0.3f);
        var cc = _clods.colorOverLifetime;
        var cg = new Gradient();
        cg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        cc.color = cg;
        _dirtDust = MakePS("GroundDust", alpha, 0.05f, false, 1.8f);
        var dc = _dirtDust.colorOverLifetime;
        var dg = new Gradient();
        dg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0.35f, 0.5f), new GradientAlphaKey(0f, 1f) });
        dc.color = dg;
        var ds = _dirtDust.sizeOverLifetime; ds.enabled = true; ds.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 2.4f));
        return true;
    }
}
