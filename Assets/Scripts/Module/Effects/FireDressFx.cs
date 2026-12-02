using System.Collections;
using UnityEngine;

/// <summary>
/// 엔진·연료 화재(TankFireEffects)를 꾸밈. 기존 불 프리팹(Fuel Tank Fire: 불길·불티·점 조명·아지랑이) 위에 더함:
///  - 기름 타는 검은 연기 기둥: 불이 붙은 동안 계속, 바람에 기울며 높이 퍼짐 (처음 짙고 불이 잦아들면 옅어짐)
///  - 불 혀: 엔진 덮개 여기저기(반지름 약 0.8m)에서 불길이 날름거리며 솟음 — 한 점에서만 타는 느낌이 안 나게
///  - 불씨: 작은 불티가 쉬지 않고 위로 날려 올라감
///  - 확 솟구침: 3~7초마다 연료가 "훅" 하고 크게 타올라 불길·불티·섬광이 한꺼번에 솟음
///  - 불빛 일렁임: 주변을 비추는 주황 조명이 불규칙하게 깜빡임
/// 불이 꺼지면(진압·자연 소멸·격파 뒤 끝) 3초에 걸쳐 잦아들고 연기만 잠시 남음.
/// 파티클은 CookOffFx와 같은 것을 씀 (전차마다 새로 만들지 않음). 시간 진행은 풀 관리자에서.
/// </summary>
public static class FireDressFx
{
    public static void Play(TankFireEffects owner, Transform anchor, Transform root)
    {
        if (owner == null || anchor == null || PoolManager.Instance == null || !CookOffFx.Ready()) return;
        PoolManager.Instance.StartCoroutine(Run(owner, anchor, root));
    }

    private static IEnumerator Run(TankFireEffects owner, Transform anchor, Transform root)
    {
        // 불빛 (깜빡이는 주황 점 조명 하나)
        var lightGo = new GameObject("FireGlow");
        lightGo.transform.SetParent(anchor, false);
        lightGo.transform.localPosition = Vector3.up * 0.6f;
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.22f);
        light.range = 9f;
        light.intensity = 0f;
        light.shadows = LightShadows.None;

        float t = 0f, nextFlare = Random.Range(2f, 5f), flameAcc = 0f, emberAcc = 0f, smokeAcc = 0f, fade = 0f;
        float seed = Random.value * 100f;
        while (anchor != null)
        {
            bool burning = owner != null && owner.IsOnFire;
            fade = Mathf.MoveTowards(fade, burning ? 1f : 0f, Time.deltaTime / (burning ? 1.5f : 6f));   // 꺼질 땐 6초에 걸쳐 잦아듦 (TankFireEffects.extinguishSeconds와 맞춤)
            if (!burning && fade <= 0f) break;
            float dt = Time.deltaTime;
            t += dt;
            Vector3 up = root != null ? root.up : Vector3.up;
            Vector3 p = anchor.position + up * 0.3f;
            Vector3 right = root != null ? root.right : Vector3.right, fwd = root != null ? root.forward : Vector3.forward;

            // 불 혀: 초당 약 14개, 덮개 위 여러 곳
            flameAcc += dt * 14f * fade;
            while (flameAcc >= 1f)
            {
                flameAcc -= 1f;
                Vector3 spot = p + right * Random.Range(-0.8f, 0.8f) + fwd * Random.Range(-0.6f, 0.6f);
                CookOffFx.FireFlame(spot, up, Random.Range(0.25f, 0.55f) * fade);
            }
            // 불씨
            emberAcc += dt * 10f * fade;
            while (emberAcc >= 1f) { emberAcc -= 1f; CookOffFx.FireEmber(p + Random.insideUnitSphere * 0.6f, up, Random.Range(2f, 5f)); }
            // 검은 연기 기둥 (불이 꺼져 가도 조금 더 남음)
            smokeAcc += dt * Mathf.Lerp(0.6f, 3f, fade);
            while (smokeAcc >= 1f) { smokeAcc -= 1f; CookOffFx.FireSmoke(p + up * 0.8f, up, fade); }
            // 확 솟구침
            if (burning && t >= nextFlare)
            {
                nextFlare = t + Random.Range(3f, 7f);
                CookOffFx.FireFlash(p + up * 0.4f, Random.Range(1.6f, 2.4f));
                for (int i = 0; i < 12; i++) CookOffFx.FireFlame(p + Random.insideUnitSphere * 0.5f, up, Random.Range(0.7f, 1f));
                for (int i = 0; i < 20; i++) CookOffFx.FireEmber(p, up, Random.Range(4f, 9f));
                for (int i = 0; i < 3; i++) CookOffFx.FireSmoke(p + up * 0.6f, up, 1f);
                light.intensity += 6f;   // 순간 밝게
            }
            // 불빛 일렁임 (펄린 노이즈 두 겹) + 솟구친 뒤 서서히 원래대로
            float flick = 0.65f + 0.35f * Mathf.PerlinNoise(seed, t * 7f) + 0.15f * Mathf.PerlinNoise(seed + 3f, t * 23f);
            float baseI = 3.2f * flick * fade;
            light.intensity = Mathf.Lerp(light.intensity, baseI, 1f - Mathf.Exp(-dt * 6f));
            yield return null;
        }
        if (lightGo != null) Object.Destroy(lightGo);
    }
}
