using UnityEngine;

/// <summary>
/// 전차의 기관총을 "부품"(ModuleDamageController, 종류 MachineGun)으로 붙임 → 엑스레이(Tab·피격 분석)에 보이고, 포탄·파편에 맞아 고장·파괴됨.
///  - 적(소련 전차): 모델의 기관총 총구 점으로 자리를 잡음 — Muzzle_MG1 = 동축 DT, MG2 = 차체 DT(앞), MG3 = 포탑 뒤 DT(IS-2)
///  - 플레이어 티거: 총구 점이 없어서 주포 옆(동축 MG34, 포의 오른쪽)과 차체 앞 장갑판 오른쪽(무전수 MG34 볼 마운트)에 둠
///  - 바깥 부품(External): 포탄이 관통하면 쏟아지는 파편으로는 잘 안 다치지만(안쪽 부품 위주), 포방패·장갑 근처에 맞거나 고폭탄 파편에 고장남
///  - 동축 기관총이 부서지면 적은 기관총을 못 쏨 (EnemyMachineGun이 확인)
/// 충돌 상자는 기존 부품과 같은 레이어(포탄·파편이 맞는 레이어)에 둠. ModuleManager에도 등록.
/// </summary>
public static class MachineGunModules
{
    public const string CoaxName = "Coax MG", HullName = "Hull MG", RearName = "Rear MG";

    public static void Ensure(Transform tank)
    {
        if (tank == null) return;
        foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(true))
            if (m.Type == ModuleType.MachineGun) return;   // 이미 있음

        var mgr = tank.GetComponentInChildren<ModuleManager>();
        int layer = -1;
        foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(true))
            if (m.Type == ModuleType.Breech || m.Type == ModuleType.Gun) { layer = m.gameObject.layer; break; }
        if (layer < 0) foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(true)) { layer = m.gameObject.layer; break; }
        if (layer < 0) return;

        Transform main = null, mg1 = null, mg2 = null, mg3 = null;
        foreach (var t in tank.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (!n.Contains("muzzle") || n.Contains("socket") || n.Contains("fx")) continue;
            if (n.Contains("mg1")) mg1 = t;
            else if (n.Contains("mg2")) mg2 = t;
            else if (n.Contains("mg3")) mg3 = t;
            else if (!n.Contains("mg") && main == null) main = t;
        }
        Vector3 up = tank.up, fwd = tank.forward;
        Vector3 gunFwd = main != null ? main.forward : fwd;
        if (Vector3.Dot(gunFwd, fwd) < 0f && main != null && Mathf.Abs(Vector3.Dot(main.forward, fwd)) < 0.3f) gunFwd = fwd;

        if (mg1 != null || mg2 != null || mg3 != null)
        {
            if (mg1 != null) Make(tank, mgr, layer, mg1.parent, mg1.position - gunFwd * 0.45f, gunFwd, CoaxName);
            if (mg2 != null) Make(tank, mgr, layer, mg2.parent, mg2.position - fwd * 0.45f, fwd, HullName);
            if (mg3 != null) Make(tank, mgr, layer, mg3.parent, mg3.position + gunFwd * 0.45f, -gunFwd, RearName);
            return;
        }

        // 플레이어 티거: 주포 상하축 기준으로 동축(포 오른쪽), 차체 앞판 오른쪽에 볼 마운트
        var gunner = tank.GetComponentInChildren<GunnerController>();
        Transform pitch = gunner != null ? gunner.GunPitchTransform : null;
        if (pitch != null)
        {
            Vector3 gf = pitch.forward.normalized, gr = pitch.right.normalized;
            Make(tank, mgr, layer, pitch, pitch.position + gr * 0.36f + gf * 0.1f, gf, CoaxName);
        }
        // 차체 앞판: 앞에서 차체 쪽으로 광선을 쏴 앞판 오른쪽 위치를 찾음
        Vector3 from = tank.position + fwd * 8f + up * 1.45f + tank.right * 0.55f;
        float best = float.MaxValue; Vector3 at = Vector3.zero;
        foreach (var h in Physics.RaycastAll(from, -fwd, 10f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.transform.IsChildOf(tank) && h.distance < best) { best = h.distance; at = h.point; }   // 가장 먼저 닿는 겉면 = 앞판
        if (best < float.MaxValue) Make(tank, mgr, layer, tank, at - fwd * 0.4f, fwd, HullName);
    }

    private static void Make(Transform tank, ModuleManager mgr, int layer, Transform parent, Vector3 center, Vector3 dir, string name)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.layer = layer;
        go.transform.SetParent(parent != null ? parent : tank, true);
        go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(dir, tank.up));
        Vector3 ls = go.transform.parent.lossyScale;
        go.transform.localScale = new Vector3(1f / Mathf.Max(1e-4f, ls.x), 1f / Mathf.Max(1e-4f, ls.y), 1f / Mathf.Max(1e-4f, ls.z));
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(0.13f, 0.16f, 1.0f);   // 총몸 + 총열 (약 1.2m 중 장갑 안쪽 부분)
        var mod = go.AddComponent<ModuleDamageController>();
        mod.Configure(ModuleType.MachineGun, PartSide.External, name, 60f);
        go.SetActive(true);
        if (mgr != null) mgr.AddModule(mod);
    }
}
