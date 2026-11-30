using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 티거 포신의 격파 표시 링 (독일 전차병 관습: 포신에 흰 고리 하나 = 전차 1대 격파, 10대마다 넓은 띠, 100대는 더 넓은 띠 하나로 묶음).
///  - 시작할 때 이전 전과(priorKills)만큼 그려 두고, 이번 전투에서 적 전차를 잡을 때마다 고리가 하나씩 늘어남
///  - 고리 10개가 차면 띠 하나로, 띠 10개가 차면 넓은 띠 하나로 바뀜
///  - 고리는 포신(…_Gun) 자식 "KillRings"로 붙어 주퇴할 때 같이 움직임. 굵기는 포신 메시 콜라이더에 광선을 쏴서 그 자리 반지름에 맞춤
///  - 에디터 메뉴 Tools ▸ Tank ▸ Apply Tiger Markings로 씬에 미리 칠해 둘 수 있음 (그러면 그 재질을 그대로 씀)
/// GameFlowBootstrap이 플레이어 전차에 붙임.
/// </summary>
public class BarrelKillRings : MonoBehaviour
{
    public const int DefaultPriorKills = 112;
    public const float DefaultStartAt = 0.30f;
    public const string HolderName = "KillRings";

    [Tooltip("이 전투 전까지의 격파 수 (개전 초부터 싸운 베테랑 전차장: 112 = 100 띠 + 10 띠 + 고리 2)")]
    [SerializeField] private int priorKills = DefaultPriorKills;
    [Tooltip("첫 띠가 시작되는 위치 (포신 길이 대비, 포방패 쪽 0 → 포구 1)")]
    [SerializeField, Range(0f, 1f)] private float startAt = DefaultStartAt;

    private const float HundredWidth = 0.12f, BandWidth = 0.085f, RingWidth = 0.016f, Gap = 0.03f;

    private Transform _gun;
    private int _kills;
    private Material _white;
    private bool _ownMat;
    private readonly HashSet<TankAIController> _watched = new HashSet<TankAIController>();
    private float _nextScan;

    public static void Attach(GameObject tank)
    {
        if (tank == null || tank.GetComponent<BarrelKillRings>() != null) return;
        tank.AddComponent<BarrelKillRings>();
    }

    /// <summary>포신 메시 (이름이 _Gun으로 끝나는 메시)</summary>
    public static Transform FindGun(Transform tank)
    {
        foreach (var t in tank.GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith("_Gun") && t.GetComponent<MeshFilter>() != null) return t;
        return null;
    }

    public static Material NewWhite()
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "KillRing_White" };
        m.SetColor("_BaseColor", new Color(0.86f, 0.85f, 0.80f));   // 바랜 흰 페인트
        m.SetFloat("_Smoothness", 0.15f);
        return m;
    }

    private void Start()
    {
        _gun = FindGun(transform);
        if (_gun == null) { enabled = false; return; }
        // 미리 칠해 둔 링이 있으면 그 재질을 씀
        var baked = _gun.Find(HolderName);
        var r = baked != null ? baked.GetComponentInChildren<MeshRenderer>() : null;
        if (r != null && r.sharedMaterial != null) _white = r.sharedMaterial;
        else { _white = NewWhite(); _ownMat = true; }

        _kills = Mathf.Max(0, priorKills);
        Build(_gun, _kills, startAt, _white);
    }

    private void Update()
    {
        if (Time.time < _nextScan) return;
        _nextScan = Time.time + 1f;
        foreach (var ai in FindObjectsByType<TankAIController>(FindObjectsSortMode.None))
            if (_watched.Add(ai)) ai.OnEnemyTankDestroyed += OnKill;
    }

    private void OnKill()
    {
        _kills++;
        Build(_gun, _kills, startAt, _white);
    }

    /// <summary>포신에 격파 링을 새로 칠함 (있던 건 지움). 에디터에서도 씀</summary>
    public static Transform Build(Transform gun, int kills, float startAt, Material white)
    {
        var old = gun.Find(HolderName);
        if (old != null) Kill(old.gameObject);
        var holder = new GameObject(HolderName).transform;
        holder.SetParent(gun, false);

        var col = gun.GetComponent<Collider>();
        // 충돌체가 없는 전차(타이틀용 프리팹)면 굵기를 재려고 잠깐 붙임
        MeshCollider tempCol = null;
        if (col == null && gun.GetComponent<MeshFilter>() != null)
        {
            tempCol = gun.gameObject.AddComponent<MeshCollider>();
            tempCol.sharedMesh = gun.GetComponent<MeshFilter>().sharedMesh;
            Physics.SyncTransforms();
            col = tempCol;
        }
        float length = 2.9f;
        foreach (var t in gun.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Muzzle") && !t.name.Contains("MG")) { length = Mathf.Max(1f, gun.InverseTransformPoint(t.position).z); break; }

        float z = length * startAt;
        int hundreds = kills / 100, tens = (kills % 100) / 10, ones = kills % 10;
        for (int i = 0; i < hundreds; i++) { Band(holder, gun, col, z, HundredWidth, white); z += HundredWidth + Gap; }
        for (int i = 0; i < tens; i++) { Band(holder, gun, col, z, BandWidth, white); z += BandWidth + Gap; }
        for (int i = 0; i < ones; i++) { Band(holder, gun, col, z, RingWidth, white); z += RingWidth + Gap * 0.8f; }
        if (tempCol != null) Kill(tempCol);
        return holder;
    }

    private static void Band(Transform holder, Transform gun, Collider col, float zStart, float w, Material white)
    {
        float z = zStart + w * 0.5f;
        float r = RadiusAt(gun, col, z) + 0.0025f;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = w > RingWidth * 1.5f ? "Band" : "Ring";
        Kill(go.GetComponent<Collider>());
        go.transform.SetParent(holder, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(r * 2f, w * 0.5f, r * 2f);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = white;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>그 자리 포신 반지름: 포신 콜라이더에 바깥에서 축 쪽으로 광선. 못 맞히면 88mm 포신 바깥지름 정도</summary>
    private static float RadiusAt(Transform gun, Collider col, float z)
    {
        float best = 0f;
        if (col != null)
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down })
            {
                Vector3 from = gun.TransformPoint(new Vector3(0f, 0f, z) + d * 0.5f);
                Vector3 to = gun.TransformPoint(new Vector3(0f, 0f, z));
                if (col.Raycast(new Ray(from, (to - from).normalized), out RaycastHit h, 1f))
                    best = Mathf.Max(best, gun.InverseTransformVector(h.point - to).magnitude);
            }
        return best > 0.02f ? best : 0.075f;
    }

    /// <summary>플레이 중엔 Destroy, 에디터에선 DestroyImmediate</summary>
    public static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    private void OnDestroy()
    {
        foreach (var ai in _watched) if (ai != null) ai.OnEnemyTankDestroyed -= OnKill;
        if (_ownMat && _white != null) Destroy(_white);
    }
}
