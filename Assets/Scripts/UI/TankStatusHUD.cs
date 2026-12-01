using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 왼쪽 아래 "전차 상태" 계기 — 예전 내 전차 피해 로그(ModuleDebugHUD 플레이어 채널)를 대신한다.
///
///  - 시계 다이얼: 12시 = 차체 정면. 가운데 티거 실루엣(위에서 본 모습)의 포탑·포신이 실제 포탑 방향으로 돌아
///    시계 바늘 역할을 한다 ("포탑 2시").
///  - 부품·승무원 점: 실제 부품 위치에 표시. 정상 = 흐림, 손상/부상 = 노랑, 파괴/전사 = 빨강. 바뀌는 순간 번쩍임.
///  - 오른쪽: 포탑 방향 글자, 최근 피해 2~3줄 (몇 초 뒤 사라짐), 화재 경고.
///
/// GameFlowBootstrap이 게임 씬(MissionManager가 있는 씬)에서 자동으로 만든다.
/// </summary>
public class TankStatusHUD : MonoBehaviour
{
    /// <summary>켜져 있으면 예전 왼쪽 아래 텍스트 로그를 띄우지 않는다</summary>
    public static bool Active { get; private set; }
    private static bool _visible = true;
    /// <summary>작전 명령서 등 다른 화면이 떠 있을 때 숨김</summary>
    public static void SetVisible(bool v) => _visible = v;

    private const float DialRadius = 100f;
    private const float FitSize = 150f;          // 실루엣이 들어갈 크기 (px)
    private const float EventLife = 4.5f;

    private static readonly Color HealthyDot = new Color(0.80f, 0.88f, 0.80f, 0.38f);
    private static readonly Color DamagedDot = new Color(1.00f, 0.78f, 0.15f, 1f);
    private static readonly Color DeadDot    = new Color(1.00f, 0.25f, 0.20f, 1f);

    private ModuleManager _mgr;
    private GunnerController _gunner;
    private CanvasGroup _cg;
    private RectTransform _content, _turret;
    private Text _clockText, _fireText;
    private readonly List<Text> _eventLines = new List<Text>();
    private readonly List<float> _eventTimes = new List<float>();

    private Vector3 _boundsCenter;
    private float _scale = 20f;

    private class Dot
    {
        public ModuleDamageController m; public Collider col; public Image img; public bool crew;
        public float flashT = -9f; public Vector3 lastLocal;
    }
    private readonly List<Dot> _dots = new List<Dot>();
    private readonly List<System.Action> _unsub = new List<System.Action>();
    private bool _built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Active = false; _visible = true; }

    private void OnEnable()  => Active = true;
    private void OnDisable() => Active = false;

    private void Update()
    {
        if (!_built) { TryBuild(); if (!_built) return; }

        bool show = _visible && _mgr != null;
        _cg.alpha = Mathf.MoveTowards(_cg.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        if (_mgr == null) return;

        UpdateTurret();
        UpdateDots();
        UpdateEvents();
    }

    // ── 만들기 ──────────────────────────────────────────
    private void TryBuild()
    {
        foreach (var m in FindObjectsByType<ModuleManager>(FindObjectsSortMode.None))
            if (m.transform.root.CompareTag("Player")) { _mgr = m; break; }
        if (_mgr == null) return;
        _gunner = FindAnyObjectByType<GunnerController>();

        _cg = RuntimeUIKit.CreateCanvas("TankStatusCanvas", 40, transform);
        _cg.blocksRaycasts = false; _cg.interactable = false; _cg.alpha = 0f;

        var root = HudArt.Rect(_cg.transform, "TankStatus", Vector2.zero, Vector2.zero, new Vector2(22f, 22f), new Vector2(380f, 230f));
        var bg = root.gameObject.AddComponent<Image>();
        bg.color = HudArt.Panel; bg.raycastTarget = false;
        HudArt.Frame(root, HudArt.GoldDim, HudArt.Gold, 12f);

        // 다이얼
        var dial = HudArt.Rect(root, "Dial", Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(115f, 115f), new Vector2(DialRadius * 2f, DialRadius * 2f));
        HudArt.Img(dial, "Ring", HudArt.Ring(256, 3f), HudArt.GoldDim, new Vector2(0.5f, 0.5f), Vector2.zero, dial.sizeDelta);
        for (int h = 0; h < 12; h++)
        {
            bool major = h % 3 == 0;
            float a = h * 30f;
            Vector2 dir = new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad));
            var tick = HudArt.Img(dial, "Tick", null, major ? HudArt.Gold : HudArt.InkDim, new Vector2(0.5f, 0.5f),
                                  dir * (DialRadius - (major ? 9f : 7f)), new Vector2(2f, major ? 12f : 7f));
            tick.rectTransform.localEulerAngles = new Vector3(0f, 0f, -a);
            if (major)
                HudArt.Label(dial, h == 0 ? "12" : h.ToString(), 13, h == 0 ? HudArt.Gold : HudArt.Ink, new Vector2(0.5f, 0.5f),
                             dir * (DialRadius - 25f), new Vector2(30f, 18f), bold: h == 0);
        }

        _content = HudArt.Rect(dial, "Tank", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        BuildSilhouette();

        // 오른쪽 글자
        HudArt.Label(root, "전차 상태", 13, HudArt.Gold, new Vector2(0f, 1f), new Vector2(300f, -20f), new Vector2(150f, 18f), TextAnchor.MiddleLeft, true);
        _clockText = HudArt.Label(root, "", 20, HudArt.Ink, new Vector2(0f, 1f), new Vector2(300f, -48f), new Vector2(150f, 26f), TextAnchor.MiddleLeft, true);
        for (int i = 0; i < 3; i++)
        {
            _eventLines.Add(HudArt.Label(root, "", 15, DamagedDot, new Vector2(0f, 1f), new Vector2(300f, -88f - i * 24f), new Vector2(150f, 22f), TextAnchor.MiddleLeft));
            _eventTimes.Add(-99f);
        }
        _fireText = HudArt.Label(root, "", 16, DeadDot, new Vector2(0f, 0f), new Vector2(300f, 22f), new Vector2(150f, 22f), TextAnchor.MiddleLeft, true);

        _built = true;
    }

    /// <summary>부품 충돌체 범위로 차체 크기를 잡고, 차체·궤도·포탑·포신·부품 점을 만든다</summary>
    private void BuildSilhouette()
    {
        Transform hull = _mgr.transform;
        var mods = _mgr.GetComponentsInChildren<ModuleDamageController>(true);

        bool any = false;
        Bounds b = new Bounds();
        foreach (var m in mods)
        {
            var col = m.GetComponent<Collider>();
            if (col == null) continue;
            Vector3 c = hull.InverseTransformPoint(col.bounds.center);
            Vector3 e = col.bounds.extents;
            var bb = new Bounds(c, e * 2f);
            if (!any) { b = bb; any = true; } else b.Encapsulate(bb);
        }
        if (!any) b = new Bounds(Vector3.zero, new Vector3(3.6f, 2f, 6.2f));
        b.Expand(new Vector3(b.size.x * 0.10f, 0f, b.size.z * 0.08f));
        _boundsCenter = b.center;
        _scale = FitSize / Mathf.Max(b.size.z, b.size.x, 0.1f);

        float w = b.size.x * _scale, l = b.size.z * _scale;
        var body = HudArt.Img(_content, "Hull", null, new Color(0.50f, 0.64f, 0.78f, 0.22f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w * 0.76f, l));
        HudArt.Frame(body.rectTransform, new Color(0.50f, 0.64f, 0.78f, 0.55f), new Color(0.50f, 0.64f, 0.78f, 0.55f), 0f);
        foreach (float sx in new[] { -1f, 1f })
            HudArt.Img(_content, "Track", null, new Color(0.50f, 0.64f, 0.78f, 0.32f), new Vector2(0.5f, 0.5f),
                       new Vector2(sx * w * 0.44f, 0f), new Vector2(w * 0.12f, l * 1.02f));

        // 포탑 (회전 묶음): 포탑 몸체 + 포신(=시계 바늘)
        Vector2 tp = Vector2.zero;
        Transform turretT = _gunner != null ? _gunner.TurretTransform : null;
        if (turretT != null) tp = Map(hull.InverseTransformPoint(turretT.position));
        _turret = HudArt.Rect(_content, "Turret", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), tp, Vector2.zero);
        float td = w * 0.55f;
        var barrel = HudArt.Img(_turret, "Barrel", null, HudArt.Gold, new Vector2(0.5f, 0.5f), new Vector2(0f, td * 0.5f + l * 0.25f), new Vector2(4f, l * 0.5f));
        _ = barrel;
        var tb = HudArt.Img(_turret, "TurretBody", HudArt.Circle(64), new Color(0.50f, 0.64f, 0.78f, 0.35f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(td, td));
        HudArt.Img(tb.transform, "TurretRim", HudArt.Ring(64, 3f), new Color(0.89f, 0.76f, 0.35f, 0.75f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(td, td));

        // 부품 점 (승무원 = 원, 나머지 = 네모). 상태 변화 구독
        foreach (var m in mods)
        {
            bool crew = IsCrew(m);
            var img = HudArt.Img(_content, "Dot_" + m.name, crew ? HudArt.Circle(32) : null, HealthyDot,
                                 new Vector2(0.5f, 0.5f), Vector2.zero, crew ? new Vector2(13f, 13f) : new Vector2(10f, 10f));
            var d = new Dot { m = m, col = m.GetComponent<Collider>(), img = img, crew = crew };
            _dots.Add(d);
            System.Action<ModuleDamageController, ModuleState, ModuleState> h = (who, prev, next) => OnModuleChanged(d, prev, next);
            m.OnStateChanged += h;
            _unsub.Add(() => { if (m != null) m.OnStateChanged -= h; });
        }
    }

    private Vector2 Map(Vector3 hullLocal) => new Vector2(hullLocal.x - _boundsCenter.x, hullLocal.z - _boundsCenter.z) * _scale;

    // ── 갱신 ────────────────────────────────────────────
    private void UpdateTurret()
    {
        Transform turretT = _gunner != null ? _gunner.TurretTransform : null;
        if (turretT == null || _turret == null) { _clockText.text = ""; return; }

        Transform hull = _mgr.transform;
        float rel = Mathf.DeltaAngle(Yaw(hull), Yaw(turretT));        // 시계 방향 +
        _turret.localEulerAngles = new Vector3(0f, 0f, -rel);
        _turret.anchoredPosition = Map(hull.InverseTransformPoint(turretT.position));

        float a = Mathf.Repeat(rel, 360f);
        int hour = Mathf.RoundToInt(a / 30f) % 12;
        float frac = a / 30f - Mathf.Floor(a / 30f);
        string half = (frac > 0.25f && frac < 0.75f) ? " 반" : "";
        int shown = half != "" ? Mathf.FloorToInt(a / 30f) % 12 : hour;
        _clockText.text = $"포탑 {(shown == 0 ? 12 : shown)}시{half}";
    }

    private void UpdateDots()
    {
        Transform hull = _mgr.transform;
        float now = Time.unscaledTime;
        foreach (var d in _dots)
        {
            if (d.m == null) continue;
            if (d.m.gameObject.activeInHierarchy)
                d.lastLocal = hull.InverseTransformPoint(d.col != null && d.col.enabled ? d.col.bounds.center : d.m.transform.position);
            d.img.rectTransform.anchoredPosition = Map(d.lastLocal);

            var st = d.m.State;
            d.img.color = st == ModuleState.Destroyed ? DeadDot : st == ModuleState.Damaged ? DamagedDot : HealthyDot;
            float f = Mathf.Clamp01(1f - (now - d.flashT) / 0.6f);
            d.img.rectTransform.localScale = Vector3.one * (1f + f * 1.2f);
            if (f > 0f) d.img.color = Color.Lerp(d.img.color, Color.white, f * 0.6f);
        }

        bool fire = _mgr.IsOnFire;
        _fireText.text = fire ? "화재 발생!" : "";
        if (fire) _fireText.color = new Color(DeadDot.r, DeadDot.g, DeadDot.b, 0.55f + 0.45f * Mathf.Sin(now * 8f));
    }

    private void OnModuleChanged(Dot d, ModuleState prev, ModuleState next)
    {
        d.flashT = Time.unscaledTime;
        bool repaired = next < prev;   // 수리로 나아짐 (파괴 → 손상, 손상 → 정상)
        if (next == ModuleState.Healthy && !repaired) return;
        // 새 줄을 맨 위에, 나머지는 한 칸씩 아래로
        for (int i = _eventLines.Count - 1; i > 0; i--)
        {
            _eventLines[i].text = _eventLines[i - 1].text;
            _eventLines[i].color = _eventLines[i - 1].color;
            _eventTimes[i] = _eventTimes[i - 1];
        }
        _eventLines[0].text = repaired ? $"{ModuleKo(d.m)} 수리" : $"{ModuleKo(d.m)} {StateWord(d.m, next)}";
        _eventLines[0].color = repaired ? new Color(0.55f, 0.9f, 0.55f, 1f) : next == ModuleState.Destroyed ? DeadDot : DamagedDot;
        _eventTimes[0] = Time.unscaledTime;
    }

    private void UpdateEvents()
    {
        float now = Time.unscaledTime;
        for (int i = 0; i < _eventLines.Count; i++)
        {
            float age = now - _eventTimes[i];
            var c = _eventLines[i].color;
            c.a = age < EventLife ? 1f : Mathf.Clamp01(1f - (age - EventLife) / 0.8f);
            _eventLines[i].color = c;
        }
    }

    // ── 문구 ────────────────────────────────────────────
    private static float Yaw(Transform t)
    {
        Vector3 f = Vector3.ProjectOnPlane(t.forward, Vector3.up);
        return f.sqrMagnitude < 1e-6f ? t.eulerAngles.y : Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
    }

    /// <summary>사람(승무원)인지. 프리팹에서 종류가 잘못 지정된 부품(예: T-34 Gun_Breech가 Loader)도 있어 이름으로 먼저 거른다</summary>
    private static bool IsCrew(ModuleDamageController m)
    {
        string n = m.name;
        if (n.Contains("Track") || n.Contains("Breech") || n.Contains("Fuel") || n.Contains("Gun") && !n.Contains("Gunner")
            || n.Contains("Engine") || n.Contains("Ammo") || n.Contains("Transmission")) return false;
        return m.Type == ModuleType.Gunner || m.Type == ModuleType.Driver || m.Type == ModuleType.Loader
            || m.Type == ModuleType.Commander || m.Type == ModuleType.MachineGunner;
    }

    private static string ModuleKo(ModuleDamageController m)
    {
        string n = m.name;
        if (n.Contains("Track"))  return n.Contains("Left") ? "좌측 궤도" : n.Contains("Right") ? "우측 궤도" : "궤도";
        if (n.Contains("Breech")) return "포 폐쇄기";
        if (n.Contains("Fuel"))   return "연료탱크";
        switch (m.Type)
        {
            case ModuleType.Engine:        return "엔진";
            case ModuleType.Transmission:  return "변속기";
            case ModuleType.Track:         return "궤도";
            case ModuleType.Gun:           return "주포";
            case ModuleType.Breech:        return "포 폐쇄기";
            case ModuleType.Loader:        return "탄약수";
            case ModuleType.Gunner:        return "포수";
            case ModuleType.Driver:        return "조종수";
            case ModuleType.Commander:     return "전차장";
            case ModuleType.MachineGunner: return "무전수";   // 전방 기관총 사수 겸임
            case ModuleType.Ammo:          return "탄약고";
            case ModuleType.FuelTank:      return "연료탱크";
        }
        return n;
    }

    private static string StateWord(ModuleDamageController m, ModuleState s)
        => IsCrew(m) ? (s == ModuleState.Destroyed ? "사망" : "부상") : (s == ModuleState.Destroyed ? "파괴" : "손상");   // 사람: 부상·사망 / 부품: 손상·파괴

    private void OnDestroy()
    {
        foreach (var u in _unsub) u();
        _unsub.Clear();
        Active = false;
    }
}
