using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 장갑에 걸어 둔 예비 궤도(포탑 옆·차체 앞 아래)를 덧댄 장갑으로 셈.
/// 실제로도 승무원들이 예비 궤도를 장갑 위에 걸어 조금이라도 더 막으려 했음 — 효과는 크지 않음:
///  - 궤도 한 짝(망간강 주물)은 두께 약 25~30mm지만 구멍·틈이 많아 철갑탄에 대한 실제 효과는 약 20mm 정도로 봄
///  - 비스듬히 맞으면 그만큼 두꺼워짐 (BallisticManager의 경사 계산 그대로)
/// 궤도 조각에는 콜라이더가 없어서(포탄·파편이 엉뚱하게 걸리지 않게), 장갑에 맞은 순간 "맞기 직전 경로가 궤도 조각을 지났는지"를
/// 조각의 메시 상자로 검사함. 조각을 만들 때 등록하고, 씬에 미리 구워 둔 조각은 처음 맞을 때 이름으로 찾아 등록.
/// </summary>
public static class SpareTrackArmor
{
    /// <summary>궤도 한 짝의 철갑탄에 대한 유효 두께 (mm, 수직으로 맞을 때)</summary>
    public const float LinkMm = 20f;

    private struct Piece { public Transform t; public Bounds local; }
    private static readonly List<Piece> _pieces = new List<Piece>();

    public static void Register(Transform link, Mesh mesh)
    {
        if (link == null || mesh == null) return;
        _pieces.RemoveAll(p => p.t == null);
        var b = mesh.bounds;
        b.Expand(0.01f);
        _pieces.Add(new Piece { t = link, local = b });
    }

    // 표식·적재물은 에디터에서 미리 구워 씬에 저장돼 있음(TigerMarkingsBaker) → 게임 중엔 만들어지지 않아 등록이 안 됨.
    // 그래서 처음 맞을 때 그 전차의 예비 궤도 조각을 이름으로 찾아 등록함 (한 전차에 한 번)
    private static readonly HashSet<Transform> _scanned = new HashSet<Transform>();
    private static void ScanOnce(Transform root)
    {
        if (!_scanned.Add(root)) return;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            string n = mf.name;
            if (!(n.EndsWith("Stow_FrontTrack") || n.EndsWith("SpareTrack"))) continue;
            bool known = false;
            foreach (var p in _pieces) if (p.t == mf.transform) { known = true; break; }
            if (!known) Register(mf.transform, mf.sharedMesh);
        }
    }

    /// <summary>
    /// 장갑의 맞은 점(hitPoint)에 오기 직전 경로(dir 방향으로 lookBack m 앞에서부터)가 같은 전차(root)의 예비 궤도를 지났으면 true.
    /// cosToNormal = 궤도 면에 대한 입사각의 cos (궤도 조각의 +z가 바깥을 봄)
    /// </summary>
    public static bool Crossed(Transform root, Vector3 hitPoint, Vector3 dir, out float cosToNormal, float lookBack = 0.35f)
    {
        cosToNormal = 1f;
        if (root == null || dir.sqrMagnitude < 1e-8f) return false;
        ScanOnce(root);
        if (_pieces.Count == 0) return false;
        dir.Normalize();
        Vector3 from = hitPoint - dir * lookBack;
        foreach (var p in _pieces)
        {
            if (p.t == null || p.t.root != root) continue;
            Vector3 o = p.t.InverseTransformPoint(from);
            Vector3 d = p.t.InverseTransformVector(dir * lookBack);   // 로컬 기준 길이 (크기 배율 포함)
            float len = d.magnitude;
            if (len < 1e-6f) continue;
            if (!p.local.IntersectRay(new Ray(o, d / len), out float dist) || dist > len + 0.02f) continue;
            cosToNormal = Mathf.Abs(Vector3.Dot(dir, p.t.forward));
            return true;
        }
        return false;
    }
}
