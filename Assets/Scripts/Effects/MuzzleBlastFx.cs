using System.Collections;
using UnityEngine;

/// <summary>
/// 주포 발사 순간의 포구 폭풍 (모든 전차 공통, 프리팹의 총구 화염·먼지·아지랑이 위에 더함). 구경에 비례해 크기가 바뀜.
///  - 섬광 불덩이: 포구 앞에서 순간 번쩍
///  - 포구 제퇴기 좌우 불꽃: 티거 88mm·IS-2 122mm는 이중 제퇴기라 가스가 양옆으로 "확" 뿜어짐.
///    T-34-76/85는 제퇴기가 없어 앞으로 길게 뿜어짐
///  - 포연: 회백색 연기가 포구 앞에 뭉게뭉게 퍼지며 몇 초 남음 (제퇴기 전차는 옆으로도)
///  - 충격파 먼지: 포구 아래 땅의 먼지가 둥글게 밀려 퍼짐 (땅이 가까울 때만)
///  - 섬광 조명: 주변을 한순간 주황빛으로 밝힘
/// 파티클은 모든 전차가 같이 씀 (전차마다 새로 만들지 않음). 연기 텍스처는 CookOffFx 것을 같이 씀.
/// </summary>
public static class MuzzleBlastFx
{
    private static ParticleSystem _fire, _smoke, _dust;

    public static void Play(Transform muzzle, Vector3 dir, float caliber)
    {
        if (muzzle == null || !Ensure()) return;
        float k = Mathf.Clamp(caliber / 88f, 0.6f, 1.5f);
        Vector3 p = muzzle.position;
        Vector3 f = dir.sqrMagnitude > 1e-6f ? dir.normalized : muzzle.forward;
        Vector3 side = Vector3.Cross(Vector3.up, f);
        if (side.sqrMagnitude < 1e-4f) side = muzzle.right;
        side.Normalize();
        bool brake = caliber >= 87f;   // 88mm(티거)·122mm(IS-2)만 제퇴기

        // 섬광 불덩이
        _fire.Emit(new ParticleSystem.EmitParams { position = p + f * 0.6f * k, startSize = 2.6f * k, startLifetime = 0.07f, startColor = new Color(1f, 0.85f, 0.55f) }, 1);
        _fire.Emit(new ParticleSystem.EmitParams { position = p + f * 1.8f * k, startSize = 1.8f * k, startLifetime = 0.06f, startColor = new Color(1f, 0.6f, 0.3f) }, 1);

        if (brake)
        {
            // 좌우 불꽃 혀
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 9; i++)
                {
                    Vector3 v = (side * s * Random.Range(0.8f, 1f) + f * Random.Range(-0.1f, 0.35f) + Random.insideUnitSphere * 0.15f) * Random.Range(14f, 26f) * k;
                    _fire.Emit(new ParticleSystem.EmitParams
                    {
                        position = p, velocity = v, startSize = Random.Range(0.5f, 1.1f) * k,
                        startLifetime = Random.Range(0.06f, 0.11f), startColor = new Color(1f, Random.Range(0.55f, 0.75f), 0.3f)
                    }, 1);
                }
        }
        else
        {
            // 앞으로 길게 뿜는 불꽃
            for (int i = 0; i < 10; i++)
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = p, velocity = (f + Random.insideUnitSphere * 0.12f) * Random.Range(18f, 34f) * k,
                    startSize = Random.Range(0.6f, 1.2f) * k, startLifetime = Random.Range(0.05f, 0.09f), startColor = new Color(1f, 0.65f, 0.3f)
                }, 1);
        }

        // 포연 (회백색, 끌림이 커서 금방 멈추고 천천히 퍼지며 떠 있음)
        int nFwd = Mathf.RoundToInt(9 * k);
        for (int i = 0; i < nFwd; i++)
            Smoke(p + f * Random.Range(0.3f, 1.5f), (f + Random.insideUnitSphere * 0.3f) * Random.Range(8f, 22f) * k, k);
        if (brake)
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 4; i++)
                    Smoke(p, (side * s + f * 0.2f + Random.insideUnitSphere * 0.25f) * Random.Range(7f, 14f) * k, k * 0.8f);

        // 충격파 먼지: 포구 아래 땅이 가까우면
        if (GroundBelow(muzzle, p, 3.5f * k, out var hit))
        {
            float near = 1f - hit.distance / (3.5f * k);
            Vector3 ground = hit.point + hit.normal * 0.3f;
            int n = Mathf.RoundToInt(14 * k * (0.5f + near));
            for (int i = 0; i < n; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 radial = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) + f * 0.8f, hit.normal).normalized;
                _dust.Emit(new ParticleSystem.EmitParams
                {
                    position = ground + radial * Random.Range(0.3f, 1.2f),
                    velocity = radial * Random.Range(6f, 14f) * k + hit.normal * Random.Range(0.3f, 1.5f),
                    startSize = Random.Range(1.2f, 2.2f) * k,
                    startLifetime = Random.Range(1.4f, 2.6f),
                    startColor = new Color(0.62f, 0.55f, 0.45f, Random.Range(0.35f, 0.6f) * (0.6f + 0.4f * near)),
                    rotation = Random.Range(0f, 360f)
                }, 1);
            }
        }

        // 섬광 조명
        if (PoolManager.Instance != null) PoolManager.Instance.StartCoroutine(Flash(p + f * 1f, k));
    }

    private static readonly RaycastHit[] _hits = new RaycastHit[8];

    /// <summary>포구 아래 땅 찾기 (자기 전차 차체는 건너뜀)</summary>
    private static bool GroundBelow(Transform muzzle, Vector3 p, float maxDist, out RaycastHit ground)
    {
        ground = default;
        var rb = muzzle.GetComponentInParent<Rigidbody>();
        Transform own = rb != null ? rb.transform : null;
        int n = Physics.RaycastNonAlloc(p, Vector3.down, _hits, maxDist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = _hits[i];
            if (own != null && h.collider.transform.IsChildOf(own)) continue;
            if (h.distance < best) { best = h.distance; ground = h; }
        }
        return best < float.MaxValue;
    }

    private static void Smoke(Vector3 pos, Vector3 vel, float k)
    {
        float g = Random.Range(0.62f, 0.78f);
        _smoke.Emit(new ParticleSystem.EmitParams
        {
            position = pos, velocity = vel,
            startSize = Random.Range(0.9f, 1.6f) * k,
            startLifetime = Random.Range(2.5f, 5f),
            startColor = new Color(g, g * 0.97f, g * 0.93f, Random.Range(0.35f, 0.55f)),
            rotation = Random.Range(0f, 360f)
        }, 1);
    }

    private static IEnumerator Flash(Vector3 p, float k)
    {
        var go = new GameObject("MuzzleFlashLight");
        go.transform.position = p;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.7f, 0.4f);
        l.range = 18f * k;
        l.shadows = LightShadows.None;
        float t = 0f, dur = 0.09f;
        while (t < dur && l != null)
        {
            l.intensity = Mathf.Lerp(9f, 0f, t / dur) * k;
            t += Time.deltaTime;
            yield return null;
        }
        if (go != null) Object.Destroy(go);
    }

    /// <summary>게임 시작 로딩 때 미리 만들어 둠 (GamePrewarm)</summary>
    public static bool Prewarm() => Ensure();

    private static bool Ensure()
    {
        if (_fire != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        var add = CookOffFx.Mat(sh, CookOffFx.Dot(64, 1.6f), true, "MuzzleBlastAdd");
        var alpha = CookOffFx.Mat(sh, CookOffFx.Puff(128), false, "MuzzleBlastSmoke");
        CookOffFx.EnableSoftParticles(alpha);

        _fire = CookOffFx.Make("MuzzleBlastFire", add, 0f, 6f, 300);
        CookOffFx.Fade(_fire, new[] { (0f, 1f), (0.6f, 0.6f), (1f, 0f) }, new Color(1f, 0.45f, 0.2f));
        CookOffFx.Grow(_fire, 0.7f, 1.6f);

        _smoke = CookOffFx.Make("MuzzleBlastSmoke", alpha, -0.02f, 3.2f, 600);
        CookOffFx.Fade(_smoke, new[] { (0f, 0f), (0.04f, 1f), (0.45f, 0.55f), (1f, 0f) }, Color.white);
        CookOffFx.Grow(_smoke, 0.8f, 4.5f);
        var rot = _smoke.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

        _dust = CookOffFx.Make("MuzzleBlastDust", alpha, 0.05f, 3.5f, 400);
        CookOffFx.Fade(_dust, new[] { (0f, 0f), (0.05f, 1f), (0.5f, 0.6f), (1f, 0f) }, Color.white);
        CookOffFx.Grow(_dust, 0.8f, 3.2f);
        return true;
    }
}
