using UnityEngine;

/// <summary>
/// 시험용 키 (내 전차 = 티거). 에디터·개발 빌드에서만 작동 (전시용 일반 빌드에선 관람객이 눌러도 아무 일 없음).
///  - F5: 내 전차 장전수 즉사 (실내 장전수 모형이 쓰러지는지·장전이 어떻게 되는지 확인)
///  - F6: 내 전차 무작위 부위에 85mm 철갑탄 피격 (실제 탄도·관통 계산)
///  - F7: 내 전차에 강제로 불 붙이기 (실내 연기 차오름·화재 연출 확인)
///  - F8: 내 전차 강제 탄약고 유폭 → 격파 (해치 안/밖 유폭 연출 확인)
/// </summary>
public class PlayerDebugKeys : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!Application.isEditor && !Debug.isDebugBuild) return;
        if (FindObjectOfType<PlayerDebugKeys>() != null) return;
        var go = new GameObject("PlayerDebugKeys");
        DontDestroyOnLoad(go);
        go.AddComponent<PlayerDebugKeys>();
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F5)) KillLoader();
        if (Input.GetKeyDown(KeyCode.F6)) ForceHit85();
        if (Input.GetKeyDown(KeyCode.F7)) ForceFire();
        if (Input.GetKeyDown(KeyCode.F8)) ForceCookOff();
    }

    /// <summary>
    /// F6: 내 전차의 무작위 부위로 85mm 철갑탄(T-34-85 BR-365K)을 실제로 쏨 — 관통 계산·파편·승무원 피해·엑스레이·소리 전부 실제 피격과 같음.
    /// 방향은 아무 쪽(수평 360°, 살짝 위에서), 전차 30m 앞에서 날아옴 (땅·건물에 막히지 않게 가까이서). 탄은 씬의 T-34-85 것을 빌림 (없으면 가장 비슷한 구경)
    /// </summary>
    private static void ForceHit85()
    {
        var mm = PlayerTank();
        if (mm == null) { Debug.Log("[Debug] F6: 내 전차를 못 찾음"); return; }

        // 85mm에 가장 가까운 철갑탄 틀
        BallisticManager best = null; float bestDiff = float.MaxValue;
        foreach (var fc in FindObjectsOfType<FireController>(true))
        {
            var ap = fc.APShellPrefab;
            if (ap == null || ap.Shell == null) continue;
            float d = Mathf.Abs(ap.Shell.caliber - 85f);
            if (d < bestDiff) { bestDiff = d; best = ap; }
        }
        if (best == null) { Debug.Log("[Debug] F6: 쓸 수 있는 철갑탄이 없음"); return; }

        // 맞힐 곳: 전차 외형 안의 무작위 점
        Bounds b = default; bool has = false;
        foreach (var r in mm.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer || r.gameObject.layer == TigerInteriorView.Layer) continue;
            if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
        }
        if (!has) b = new Bounds(mm.transform.position + Vector3.up, new Vector3(3.5f, 2.5f, 6f));
        Vector3 target = b.center + Vector3.Scale(b.extents * 0.6f, new Vector3(Random.Range(-1f, 1f), Random.Range(-0.6f, 1f), Random.Range(-1f, 1f)));

        float yaw = Random.Range(0f, 360f), pitch = Random.Range(1f, 6f);
        Vector3 dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;   // 살짝 아래로 내려옴
        Vector3 from = target - dir * 30f;

        // 풀을 거치지 않은 따로 된 탄 (적 탄 틀의 탄 자료를 바꾸지 않게)
        var go = Instantiate(best.gameObject, from, Quaternion.LookRotation(dir));
        var shell = go.GetComponent<BallisticManager>();
        shell.isPlayerShell = false;
        shell.Initialize(from, dir);

        string side = Vector3.Dot(-dir, mm.transform.forward) > 0.7f ? "정면" : Vector3.Dot(-dir, mm.transform.forward) < -0.7f ? "후면" : "측면";
        Debug.LogWarning($"[Debug] F6: {best.Shell.name} ({best.Shell.caliber}mm) → 내 전차 {side} 쪽에서 (방위 {yaw:0}°)");
    }

    private static ModuleManager PlayerTank()
    {
        var crew = FindObjectOfType<PlayerCrewManager>();
        if (crew == null) return null;
        var mm = crew.GetComponentInParent<ModuleManager>();
        if (mm == null) mm = crew.GetComponentInChildren<ModuleManager>();
        return mm;
    }

    /// <summary>F5: 장전수를 실제 피해로 죽임 (사망 보고·자리 처리·장전 속도 등 실제 사망과 같은 경로)</summary>
    private static void KillLoader()
    {
        var mm = PlayerTank();
        var m = mm != null ? mm.GetCrew(ModuleType.Loader) : null;
        if (m == null) { Debug.Log("[Debug] F5: 내 전차 장전수를 못 찾음"); return; }
        if (m.State == ModuleState.Destroyed) { Debug.Log("[Debug] F5: 장전수는 이미 사망"); return; }
        for (int i = 0; i < 20 && m.State != ModuleState.Destroyed; i++) m.TakeDamage(100000f, DamageType.DirectHit);
        Debug.LogWarning($"[Debug] F5: 장전수 {(m.State == ModuleState.Destroyed ? "사망" : "죽이지 못함 (" + m.State + ")")}");
    }

    private static void ForceFire()
    {
        var mm = PlayerTank();
        if (mm == null) { Debug.Log("[Debug] F7: 내 전차를 못 찾음"); return; }
        foreach (var f in mm.GetComponentsInChildren<TankFireEffects>(true))
        {
            if (f.IsOnFire) continue;
            f.SpawnFire();
            Debug.LogWarning($"[Debug] F7: 내 전차 강제 화재 ({f.name})");
            return;
        }
        Debug.Log("[Debug] F7: 이미 불타는 중이거나 화재 효과가 없음");
    }

    private static void ForceCookOff()
    {
        var mm = PlayerTank();
        if (mm == null) { Debug.Log("[Debug] F8: 내 전차를 못 찾음"); return; }
        var ammo = mm.GetComponentInChildren<AmmoRackEffects>(true);
        if (ammo != null) ammo.ForceAmmoExplosion();
        else mm.NotifyAmmoExplosion();
        Debug.LogWarning($"[Debug] F8: 내 전차 강제 유폭 (해치 {(CommanderHatch.Inside01 > 0.5f ? "안" : "밖")})");
    }
}
