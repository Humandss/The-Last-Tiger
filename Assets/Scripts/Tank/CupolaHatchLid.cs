using UnityEngine;

/// <summary>
/// 티거 후기형(1943년 중반~) 주조 큐폴라의 해치 뚜껑.
/// 위로 젖히는 경첩식이 아니라, 큐폴라 뒤쪽 테두리의 세로 축에 달린 팔로
///  ① 레버로 뚜껑을 수직으로 몇 cm 들어 올린 뒤 ② 수평으로 돌려 옆(뒤쪽 안쪽)으로 비켜 놓는 방식.
/// Open01: 0 = 닫힘, 0~0.3 들어 올림, 0.3~1 돌려 비킴 (닫을 때는 거꾸로 = 돌아와서 내려앉음).
/// 타이틀 무대·시작 컷씬·인게임(CommanderHatch)이 같이 씀.
/// </summary>
public class CupolaHatchLid : MonoBehaviour
{
    private const float LiftHeight = 0.07f;
    private const float SwingDeg = 120f;

    private Transform _lid;
    private Vector3 _restLocalPos;
    private Quaternion _restLocalRot;
    private float _sign = 1f, _r, _open = -1f;
    private Vector3 _centerInPivot;

    /// <summary>뚜껑을 붙잡는 손잡이 위치 (축 반대쪽 가장자리 위)</summary>
    public Vector3 HandleWorld => _lid != null ? _lid.TransformPoint(new Vector3(0f, 0.06f, _r * 0.42f)) : transform.position;
    /// <summary>뚜껑 한가운데</summary>
    public Vector3 CenterWorld => _lid != null ? _lid.position : transform.position;

    /// <param name="turret">포탑 (뚜껑이 따라 돎)</param>
    /// <param name="rimCenter">큐폴라 윗면 한가운데 (월드)</param>
    /// <param name="radius">큐폴라 구멍 반지름</param>
    /// <param name="forward">포탑 정면 (월드)</param>
    public static CupolaHatchLid Build(Transform turret, Vector3 rimCenter, float radius, Vector3 forward, Material mat, string name = "CupolaHatch")
    {
        Vector3 up = turret.up;
        Vector3 f = Vector3.ProjectOnPlane(forward, up).normalized;
        Vector3 right = Vector3.Cross(up, f);
        // 축은 큐폴라 뒤쪽, 포탑 안쪽(가운데 쪽) 대각선 테두리에
        Vector3 toCenter = Vector3.ProjectOnPlane(turret.position - rimCenter, up);
        float inboard = Vector3.Dot(toCenter, right) >= 0f ? 1f : -1f;
        Vector3 d = (-f + right * inboard).normalized;
        Vector3 pivotPos = rimCenter + d * radius + up * 0.004f;

        var go = new GameObject(name);
        var lidPivot = go.AddComponent<CupolaHatchLid>();
        go.transform.SetPositionAndRotation(pivotPos, Quaternion.LookRotation(-d, up));   // 축에서 뚜껑 가운데를 보는 방향이 +z
        go.transform.SetParent(turret, true);
        lidPivot._restLocalPos = go.transform.localPosition;
        lidPivot._restLocalRot = go.transform.localRotation;
        lidPivot._r = radius;

        // 뚜껑 (두꺼운 원판) + 위쪽 손잡이, 축 기둥, 축에서 뚜껑으로 뻗은 팔
        var lid = new GameObject("Lid").transform;
        lid.SetParent(go.transform, false);
        lid.localPosition = new Vector3(0f, 0.02f, radius);
        lidPivot._lid = lid;
        Part(PrimitiveType.Cylinder, lid, Vector3.zero, new Vector3(radius * 2.06f, 0.02f, radius * 2.06f), mat);          // 원판 (두께 4cm)
        Part(PrimitiveType.Cylinder, lid, new Vector3(0f, 0.022f, 0f), new Vector3(radius * 1.5f, 0.006f, radius * 1.5f), mat);   // 위쪽 보강판
        Part(PrimitiveType.Cube, lid, new Vector3(0f, 0.05f, radius * 0.42f), new Vector3(0.16f, 0.025f, 0.03f), mat);    // 손잡이
        Part(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.055f, radius * 0.5f), new Vector3(0.07f, 0.035f, radius * 1.05f), mat);   // 팔
        Part(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.07f, 0.06f, 0.07f), mat);     // 축 기둥

        // 돌리는 방향: 열린 뚜껑이 포탑 뒤쪽으로 가게
        Vector3 a = go.transform.position + Quaternion.AngleAxis(90f, up) * (-d) * radius;
        Vector3 b = go.transform.position + Quaternion.AngleAxis(-90f, up) * (-d) * radius;
        lidPivot._sign = Vector3.Dot(a - rimCenter, f) < Vector3.Dot(b - rimCenter, f) ? 1f : -1f;
        lidPivot.Open01 = 0f;
        return lidPivot;
    }

    private static void Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        var p = GameObject.CreatePrimitive(type);
        var col = p.GetComponent<Collider>();
        if (col != null) { col.enabled = false; Destroy(col); }
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        if (mat != null) p.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }

    /// <summary>0 = 닫힘 … 1 = 들어 올려 옆으로 비켜 놓음</summary>
    public float Open01
    {
        get => _open;
        set
        {
            float t = Mathf.Clamp(value, -0.05f, 1.05f);
            if (Mathf.Abs(t - _open) < 1e-4f) return;
            _open = t;
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.3f)) * LiftHeight;
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.7f)) * SwingDeg;
            if (t > 1f) swing += (t - 1f) * SwingDeg;   // 끝에서 살짝 넘치는 흔들림
            transform.localPosition = _restLocalPos + _restLocalRot * Vector3.up * lift;
            transform.localRotation = _restLocalRot * Quaternion.Euler(0f, swing * _sign, 0f);
        }
    }
}
