using UnityEngine;

/// <summary>
/// 달릴 때 궤도 뒤로 이는 흙먼지와 튀는 흙덩이.
///  - 좌우 궤도마다 따로: 실제 움직임(전진 속도 ± 선회)에서 그 궤도의 속도를 구해 그만큼 뿜음 → 제자리 선회 때는 양쪽이 반대 끝에서
///  - 먼지는 궤도가 땅에서 떨어지는 쪽 끝(전진이면 뒤, 후진이면 앞)에서 일어남
///  - 급가속·급선회처럼 궤도가 땅을 세게 긁을 때 흙덩이가 더 많이 튐
/// 효과는 프리팹 없이 코드로 만듦 (부드러운 원 텍스처 + URP 파티클 재질). 해가 약하면 먼지도 어둡게.
/// DriverController가 모든 전차에 붙임. 궤도 메시(이름에 "_Track_")가 없으면 아무것도 하지 않음.
/// </summary>
public class TankTrackDust : MonoBehaviour
{
    [Tooltip("궤도 속도 1m/s당 1초에 나오는 먼지 수")]
    [SerializeField] private float dustPerSpeed = 5f;
    [SerializeField] private float maxDustRate = 26f;
    [Tooltip("궤도 속도 1m/s당 1초에 튀는 흙덩이 수")]
    [SerializeField] private float clodsPerSpeed = 3f;
    [SerializeField] private Color dustColor = new Color(0.44f, 0.38f, 0.29f, 0.30f);
    [SerializeField] private Color clodColor = new Color(0.20f, 0.16f, 0.11f, 1f);

    private class Side
    {
        public Transform anchor; public ParticleSystem dust, clods;
        public float x, rearZ, frontZ, y;
    }
    private readonly Side[] _sides = new Side[2];
    private int _count;
    private Vector3 _prevPos; private float _prevYaw;
    private float _speed, _yawRate, _accel, _prevSpeed;
    private static Material _dustMat, _clodMat;
    private static Texture2D _soft;

    private void Start()
    {
        foreach (var mr in GetComponentsInChildren<MeshRenderer>())
        {
            if (_count >= 2 || !mr.name.Contains("_Track_")) continue;
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            // 궤도 메시가 전차 좌표에서 차지하는 범위
            Bounds b = mf.sharedMesh.bounds;
            Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = transform.InverseTransformPoint(mr.transform.TransformPoint(c));
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
            var s = new Side { x = (mn.x + mx.x) * 0.5f, rearZ = mn.z + 0.35f, frontZ = mx.z - 0.35f, y = mn.y + 0.12f };
            s.anchor = new GameObject("TrackDust").transform;
            s.anchor.SetParent(transform, false);
            s.anchor.localPosition = new Vector3(s.x, s.y, s.rearZ);
            float width = Mathf.Max(0.3f, mx.x - mn.x);
            s.dust = BuildDust(s.anchor, width);
            s.clods = BuildClods(s.anchor, width);
            _sides[_count++] = s;
        }
        if (_count == 0) { enabled = false; return; }
        _prevPos = transform.position; _prevYaw = transform.eulerAngles.y;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 1e-5f) return;
        Vector3 pos = transform.position; float yaw = transform.eulerAngles.y;
        Vector3 d = pos - _prevPos;
        if (d.sqrMagnitude < 4f)
        {
            float v = Vector3.Dot(d / dt, transform.forward);
            _speed = Mathf.Lerp(_speed, v, 0.4f);
            _yawRate = Mathf.Lerp(_yawRate, Mathf.DeltaAngle(_prevYaw, yaw) / dt * Mathf.Deg2Rad, 0.4f);
            _accel = Mathf.Lerp(_accel, (_speed - _prevSpeed) / dt, 0.3f);
        }
        else { _speed = 0f; _yawRate = 0f; _accel = 0f; }   // 순간이동은 건너뜀
        _prevPos = pos; _prevYaw = yaw; _prevSpeed = _speed;
    }

    private void Update()
    {
        // 해가 약하면(밤·흐림) 먼지도 어둡게 — 조명을 받지 않는 재질이라 직접 맞춤
        float light = RenderSettings.sun != null ? Mathf.Clamp(RenderSettings.sun.intensity, 0.15f, 1f) : 0.6f;
        for (int i = 0; i < _count; i++)
        {
            Side s = _sides[i];
            // 이 궤도의 속도: 전진 속도 + 선회로 생기는 차이 (오른쪽으로 돌면 왼쪽 궤도가 더 빠름)
            float v = _speed - _yawRate * s.x;
            float a = Mathf.Abs(v);
            bool forward = v >= 0f;
            s.anchor.localPosition = new Vector3(s.x, s.y, forward ? s.rearZ : s.frontZ);
            s.anchor.localRotation = Quaternion.Euler(-28f, forward ? 180f : 0f, 0f);   // 진행 반대쪽·살짝 위로 뿜음

            var de = s.dust.emission;
            de.rateOverTime = a < 0.3f ? 0f : Mathf.Min(maxDustRate, a * dustPerSpeed);
            var dm = s.dust.main;
            Color c = dustColor; c.r *= light; c.g *= light; c.b *= light;
            dm.startColor = c;

            // 흙덩이: 빠를 때, 그리고 가속·선회로 궤도가 땅을 긁을 때
            float scrub = Mathf.Clamp01(Mathf.Abs(_accel) * 0.6f + Mathf.Abs(_yawRate) * 1.2f);
            var ce = s.clods.emission;
            ce.rateOverTime = a < 0.8f ? 0f : a * clodsPerSpeed * (0.35f + scrub);
            var cm = s.clods.main;
            Color cc = clodColor; cc.r *= light; cc.g *= light; cc.b *= light;
            cm.startColor = cc;
            cm.startSpeed = new ParticleSystem.MinMaxCurve(1.2f + a * 0.35f, 2.6f + a * 0.6f);
        }
    }

    // ── 효과 만들기 ─────────────────────────────────────────
    private static ParticleSystem BuildDust(Transform parent, float width)
    {
        var go = new GameObject("Dust");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.loop = true; m.playOnAwake = false;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.0f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.6f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = -0.015f;                      // 아주 천천히 떠오름
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 90;
        var e = ps.emission; e.rateOverTime = 0f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 22f; sh.radius = width * 0.45f;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.3f, 1f), new Keyframe(1f, 2.3f)));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.dampen = 0.08f; lim.limit = 0.6f;   // 뿜어진 뒤 곧 제자리에 머묾
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = DustMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 2f;
        ps.Play();
        return ps;
    }

    private static ParticleSystem BuildClods(Transform parent, float width)
    {
        var go = new GameObject("Clods");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.loop = true; m.playOnAwake = false;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = 1.3f;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 60;
        var e = ps.emission; e.rateOverTime = 0f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 30f; sh.radius = width * 0.4f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ClodMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    private static Texture2D Soft()
    {
        if (_soft != null) return _soft;
        const int N = 64;
        _soft = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "TrackDustSoft", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                // 가장자리가 고르지 않게 (뭉게뭉게)
                a *= 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.13f + 3f, y * 0.13f + 7f);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        _soft.SetPixels32(px); _soft.Apply(true);
        return _soft;
    }

    private static Shader ParticleShader()
    {
        var s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Particles/Standard Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        return s;
    }

    private static Material DustMaterial()
    {
        if (_dustMat != null) return _dustMat;
        _dustMat = new Material(ParticleShader()) { name = "TrackDust" };
        Transparent(_dustMat, Soft());
        return _dustMat;
    }

    private static Material ClodMaterial()
    {
        if (_clodMat != null) return _clodMat;
        _clodMat = new Material(ParticleShader()) { name = "TrackClod" };
        Transparent(_clodMat, Soft());
        return _clodMat;
    }

    private static void Transparent(Material m, Texture tex)
    {
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = 3000;
    }
}
