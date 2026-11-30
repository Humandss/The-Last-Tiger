using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 화면 왼쪽 아래의 전차 방위 표시: 실제 전차 3D 모델을 위에서 내려다본 모습.
///  - 나침반처럼 위쪽이 북쪽(N). 차체는 실제로 향한 방향대로 돌고, 포탑·포신도 실제 방향대로 돎
///    → 전차를 돌리면 표시의 차체가 같이 돌고, 포탑이 차체에서 얼마나 틀어져 있는지도 그대로 보임
///  - 옅은 부채꼴 = 지금 전차장이 보고 있는 방향. 포탑이 내가 보는 쪽을 따라오고 있는지 확인
///  - 아래 글자: 포탑 방향을 시계 방향("2시")과 각도("우 35°")로
///  - 방위만 보여 줌 (손상 상태는 표시하지 않음)
/// 3D 모델: 플레이어 전차의 메시(도색·표시·적재물 포함)를 그대로 본떠 멀리 떨어진 작은 무대에 세우고,
///          바로 위에서 내려다보는 직교 카메라로 찍어 표시 안에 넣음. 포탑 묶음만 실제 포탑 각도를 따라 돎.
///          (포의 위아래 각도·주퇴는 반영하지 않음 — 방위만 보는 표시라서)
/// 무대를 못 만들면 코드로 그린 단순한 그림으로 대신함.
/// 컷씬·일시정지·전차 상태 창이 열려 있을 때는 숨김. GameFlowBootstrap이 플레이어 전차에 붙임.
/// </summary>
public class TankOrientationHUD : MonoBehaviour
{
    private const float Size = 176f;
    private static readonly Vector3 StageOrigin = new Vector3(0f, -7000f, 0f);

    private Transform _hull, _turret, _gun;
    private TankGunner _gunner;
    private CanvasGroup _group;
    private RectTransform _viewRect, _turret2D;
    private Image _turret2DImg;
    private RawImage _model;
    private Text _label;
    private float _shownTurret, _shownView;

    // 3D 무대
    private Transform _stage, _stageTurret, _rotor;   // _rotor = 차체째 도는 축 (포탑 축 자리)
    private RectTransform _hull2D;
    private Camera _cam;
    private RenderTexture _rt;
    private Light _fill;

    private static readonly Color HullColor = new Color(0.80f, 0.84f, 0.88f, 0.55f);
    private static readonly Color TurretColor = new Color(0.93f, 0.80f, 0.30f, 0.95f);

    public static void Attach(GameObject player)
    {
        if (player == null || FindFirstObjectByType<TankOrientationHUD>() != null) return;
        var hud = new GameObject("TankOrientationHUD").AddComponent<TankOrientationHUD>();
        hud._hull = player.transform;
        hud._gunner = player.GetComponentInChildren<TankGunner>();
        // 포탑 묶음: 포신(…_Gun)에서 위로 거슬러 올라가 "…_Turret"을 찾음 → 실제로 포신을 달고 도는 바로 그 물체.
        // (포수 설정의 포탑 축만 믿었더니 표시의 포탑이 따라 돌지 않는 일이 있었음)
        hud._gun = BarrelKillRings.FindGun(player.transform);
        for (Transform t = hud._gun; t != null && t != player.transform; t = t.parent)
            if (t.name.EndsWith("_Turret")) { hud._turret = t; break; }
        if (hud._turret == null) hud._turret = hud._gunner != null ? hud._gunner.TurretYawPivot : null;
        if (hud._turret == null)
            foreach (var t in player.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("_Turret")) { hud._turret = t; break; }
        hud.Build();
    }

    private void Build()
    {
        _group = RuntimeUIKit.CreateCanvas("TankOrientationCanvas", 900, transform);
        _group.blocksRaycasts = false; _group.interactable = false;

        var root = NewRect("Root", _group.transform, Size, Size);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 0f);
        root.anchoredPosition = new Vector2(34f, 104f);   // 맨 아래 줄은 음성 인식 상태 글자 자리 → 그 위에

        AddImage("Disk", root, DiskTexture(), Size, new Color(0.03f, 0.05f, 0.08f, 0.50f));            // 어두운 둥근 바탕
        _viewRect = AddImage("View", root, WedgeTexture(), Size, new Color(1f, 1f, 1f, 0.16f)).rectTransform;

        if (Build3D())
        {
            // 둥근 바탕 모양으로 잘라서(마스크) 3D 그림을 넣음
            var maskImg = AddImage("ModelMask", root, DiskTexture(), Size * 0.955f, Color.white);
            var mask = maskImg.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = false;
            var mr = NewRect("Model", maskImg.transform, Size * 0.955f, Size * 0.955f);
            mr.anchorMin = mr.anchorMax = mr.pivot = new Vector2(0.5f, 0.5f);
            _model = mr.gameObject.AddComponent<RawImage>();
            _model.texture = _rt; _model.raycastTarget = false;
        }
        else
        {
            _hull2D = AddImage("Hull", root, HullTexture(), Size * 0.78f, HullColor).rectTransform;
            _turret2DImg = AddImage("Turret", root, TurretTexture(), Size * 0.78f, TurretColor);
            _turret2D = _turret2DImg.rectTransform;
        }

        AddImage("Dial", root, DialTexture(), Size, new Color(0.80f, 0.84f, 0.88f, 0.70f));            // 고리와 눈금 (맨 위)

        var north = RuntimeUIKit.AddText(root, "N", 15, RuntimeUIKit.Accent, new Vector2(0f, Size * 0.5f + 11f), new Vector2(30f, 20f), TextAnchor.MiddleCenter, true);
        var no = north.gameObject.AddComponent<Outline>(); no.effectColor = new Color(0f, 0f, 0f, 0.85f);

        _label = RuntimeUIKit.AddText(root, "", 17, RuntimeUIKit.Body, new Vector2(0f, -Size * 0.5f - 14f), new Vector2(Size + 60f, 24f));
        var o = _label.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.85f);
    }

    // ── 3D 무대 ─────────────────────────────────────────
    /// <summary>전차 메시를 본떠 무대를 세우고 위에서 찍는 카메라를 만듦. 메시가 하나도 없으면 false</summary>
    private bool Build3D()
    {
        if (_hull == null || _turret == null) return false;
        int moduleLayer = LayerMask.NameToLayer("Module");

        _stage = new GameObject("OrientationStage").transform;
        _stage.SetParent(transform, false);
        _stage.SetPositionAndRotation(StageOrigin, Quaternion.identity);
        _stageTurret = new GameObject("TurretPivot").transform;
        _stageTurret.SetParent(_stage, false);
        _stageTurret.localPosition = _hull.InverseTransformPoint(_turret.position);
        _stageTurret.localRotation = Quaternion.Inverse(_hull.rotation) * _turret.rotation;

        Matrix4x4 hullW2L = _hull.worldToLocalMatrix, turretW2L = _turret.worldToLocalMatrix;
        int count = 0; float reach = 0f;
        Vector3 pivot = _stageTurret.localPosition;
        foreach (var mr in _hull.GetComponentsInChildren<MeshRenderer>())
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy || mr.gameObject.layer == moduleLayer) continue;
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            bool onTurret = mr.transform.IsChildOf(_turret);
            var go = new GameObject(mr.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(onTurret ? _stageTurret : _stage, false);
            Place(go.transform, (onTurret ? turretW2L : hullW2L) * mr.transform.localToWorldMatrix);
            go.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            count++;

            // 포탑 축에서 가장 먼 곳까지의 거리 (포신 끝·차체 모서리) → 카메라가 담을 범위
            Bounds b = r.bounds;
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, 0f, (i & 2) == 0 ? -b.extents.z : b.extents.z);
                Vector3 d = _stage.InverseTransformPoint(c) - pivot; d.y = 0f;
                reach = Mathf.Max(reach, d.magnitude);
            }
        }
        if (count == 0) { Destroy(_stage.gameObject); _stage = null; return false; }

        // 차체째 돌릴 축: 포탑 축 자리에 두고, 지금까지 만든 것(차체 메시·포탑 묶음)을 전부 그 밑으로
        _rotor = new GameObject("Rotor").transform;
        _rotor.SetParent(_stage, false);
        _rotor.localPosition = pivot;
        var kids = new List<Transform>();
        foreach (Transform c in _stage) if (c != _rotor) kids.Add(c);
        foreach (var c in kids) c.SetParent(_rotor, true);

        // 바로 위에서, 차체 앞이 화면 위쪽이 되게
        var cg = new GameObject("OrientationCamera");
        cg.transform.SetParent(_stage, false);
        cg.transform.localPosition = new Vector3(pivot.x, 40f, pivot.z);
        cg.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        _cam = cg.AddComponent<Camera>();
        _cam.orthographic = true;
        _cam.orthographicSize = Mathf.Max(3f, reach * 1.04f);
        _cam.nearClipPlane = 1f; _cam.farClipPlane = 80f;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cam.allowHDR = false;
        _cam.depth = -70f;
        var data = _cam.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderPostProcessing = false; data.renderShadows = false; }
        _rt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32) { name = "TankOrientationRT", antiAliasing = 4 };
        _cam.targetTexture = _rt;

        // 밤 장면에서도 보이게 무대 바로 위에 약한 조명 (범위가 좁아 게임 장면에는 닿지 않음)
        var lg = new GameObject("OrientationLight");
        lg.transform.SetParent(_stage, false);
        lg.transform.localPosition = new Vector3(pivot.x, 14f, pivot.z);
        _fill = lg.AddComponent<Light>();
        _fill.type = LightType.Point; _fill.range = 40f; _fill.intensity = 2.2f;
        _fill.color = new Color(1f, 0.97f, 0.9f);
        _fill.shadows = LightShadows.None;

        _cam.enabled = false;      // 자동으로 찍게 두지 않고 매 프레임 직접 찍음 (그림이 처음 모습에서 멈추지 않게)
        Debug.Log($"[OrientationHUD] 전차={_hull.name}, 포탑={_turret.name}, 포신={(_gun != null ? _gun.name : "없음")}, 포탑 쪽 메시 {_stageTurret.childCount}개 / 차체 쪽 메시 {count - _stageTurret.childCount}개");
        return true;
    }

    private static void Place(Transform t, Matrix4x4 m)
    {
        t.localPosition = m.GetColumn(3);
        Vector3 f = m.GetColumn(2), u = m.GetColumn(1);
        if (f.sqrMagnitude > 1e-10f && u.sqrMagnitude > 1e-10f) t.localRotation = Quaternion.LookRotation(f, u);
        t.localScale = new Vector3(m.GetColumn(0).magnitude, m.GetColumn(1).magnitude, m.GetColumn(2).magnitude);
    }

    private void LateUpdate()
    {
        if (_group == null) return;
        bool hide = _hull == null || _turret == null || BossCutscene.Active || IntroCutscene.Active || PauseMenuUI.IsOpen
                    || PlayerCrewInteriorOverlay.IsInputCaptured || Time.timeScale <= 0f;
        _group.alpha = Mathf.MoveTowards(_group.alpha, hide ? 0f : 1f, Time.unscaledDeltaTime * 6f);
        if (hide) return;

        // 차체가 향한 방위 (북쪽 = 월드 +z 기준, 오른쪽 +), 차체 기준 포탑 각도 (오른쪽 +)
        Vector3 hf = Flat(_hull.forward);
        float heading = Vector3.SignedAngle(Vector3.forward, hf, Vector3.up);
        // 포신이 실제로 향하는 방향으로 잼 (포신이 없으면 포탑 물체의 앞 방향)
        float turret = Vector3.SignedAngle(hf, Flat(_gun != null ? _gun.forward : _turret.forward), Vector3.up);
        Camera cam = CameraController.cameraInstance != null ? CameraController.cameraInstance.Cam : Camera.main;
        float view = cam != null ? Vector3.SignedAngle(hf, Flat(cam.transform.forward), Vector3.up) : turret;

        float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f);
        _shownView = Mathf.LerpAngle(_shownView, heading + view, k);        // 시선의 방위 = 차체 방위 + 차체 기준 시선
        _viewRect.localRotation = Quaternion.Euler(0f, 0f, -_shownView);   // 화면에서는 시계 방향이 −

        if (_stageTurret != null)
        {
            // 3D: 무대의 포탑 묶음을 실제 포탑과 같은 각도로 (차체 기준 좌우 회전만)
            if (_rotor != null) _rotor.localRotation = Quaternion.Euler(0f, heading, 0f);   // 차체째 실제 방위로
            _stageTurret.localRotation = Quaternion.Euler(0f, turret, 0f);
            if (_cam != null && _rt != null) _cam.Render();
        }
        else if (_turret2D != null)
        {
            _shownTurret = Mathf.LerpAngle(_shownTurret, heading + turret, k);
            _turret2D.localRotation = Quaternion.Euler(0f, 0f, -_shownTurret);
            if (_hull2D != null) _hull2D.localRotation = Quaternion.Euler(0f, 0f, -heading);
        }

        float a = Mathf.Abs(turret);
        int clock = Mathf.RoundToInt(((turret % 360f) + 360f) % 360f / 30f) % 12; if (clock == 0) clock = 12;
        _label.text = a < 2.5f ? "포탑  정면"
                    : a > 177.5f ? "포탑  6시 · 후방"
                    : $"포탑  {clock}시 · {(turret > 0f ? "우" : "좌")} {Mathf.RoundToInt(a)}°";
    }

    private void OnDestroy()
    {
        if (_cam != null) _cam.targetTexture = null;
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    // ── UI 조각 ──────────────────────────────────────────
    private static RectTransform NewRect(string name, Transform parent, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.sizeDelta = new Vector2(w, h);
        return r;
    }

    private static Image AddImage(string name, Transform parent, Texture2D tex, float size, Color color)
    {
        var r = NewRect(name, parent, size, size);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        img.color = color; img.raycastTarget = false;
        return img;
    }

    // ── 그림 (코드로 그림. 위쪽 = 전차 앞) ─────────────────────
    private const int N = 192;
    private static Texture2D _dial, _disk, _hullTex, _turretTex, _wedge;

    private delegate float Shape(float x, float y);   // 좌표는 가운데 기준 −1~1, 돌려주는 값 = 불투명도

    private static Texture2D Draw(string name, Shape shape)
    {
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                // 2×2 표본으로 가장자리를 부드럽게
                float a = 0f;
                for (int s = 0; s < 4; s++)
                {
                    float x = ((i + 0.25f + 0.5f * (s & 1)) / N) * 2f - 1f;
                    float y = ((j + 0.25f + 0.5f * (s >> 1)) / N) * 2f - 1f;
                    a += Mathf.Clamp01(shape(x, y));
                }
                px[j * N + i] = new Color32(255, 255, 255, (byte)(a * 0.25f * 255f));
            }
        t.SetPixels32(px); t.Apply(false);
        return t;
    }

    private static float Box(float x, float y, float cx, float cy, float hw, float hh, float round = 0.02f)
    {
        float dx = Mathf.Abs(x - cx) - (hw - round), dy = Mathf.Abs(y - cy) - (hh - round);
        float d = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - round;
        return d <= 0f ? 1f : 0f;
    }

    /// <summary>둥근 바탕 (3D 그림을 둥글게 자르는 마스크로도 씀)</summary>
    private static Texture2D DiskTexture()
    {
        if (_disk != null) return _disk;
        return _disk = Draw("OrientDisk", (x, y) => x * x + y * y <= 0.98f * 0.98f ? 1f : 0f);
    }

    /// <summary>테두리 고리 + 30°마다 눈금 (12시·3시·6시·9시는 길고 굵게)</summary>
    private static Texture2D DialTexture()
    {
        if (_dial != null) return _dial;
        return _dial = Draw("OrientDial", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > 0.98f) return 0f;
            if (r > 0.955f) return 1f;                                // 고리
            float ang = Mathf.Atan2(x, y) * Mathf.Rad2Deg;            // 12시 = 0
            bool major = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 90f) * 90f)) < 2.4f;
            bool minor = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 30f) * 30f)) < 1.3f;
            if (major && r > 0.86f) return 1f;
            if (minor && r > 0.90f) return 0.8f;
            return 0f;
        });
    }

    /// <summary>(3D를 못 쓸 때) 차체: 양옆 궤도 + 몸통 + 앞쪽(위) 표시 삼각형</summary>
    private static Texture2D HullTexture()
    {
        if (_hullTex != null) return _hullTex;
        return _hullTex = Draw("OrientHull", (x, y) =>
        {
            float a = 0f;
            a = Mathf.Max(a, Box(x, y, -0.36f, 0f, 0.10f, 0.74f, 0.04f));          // 왼쪽 궤도
            a = Mathf.Max(a, Box(x, y, 0.36f, 0f, 0.10f, 0.74f, 0.04f));           // 오른쪽 궤도
            a = Mathf.Max(a, Box(x, y, 0f, -0.02f, 0.27f, 0.66f, 0.05f) * 0.62f);  // 몸통 (궤도보다 옅게)
            float ty = y - 0.66f;
            if (ty > 0f && ty < 0.14f && Mathf.Abs(x) < (0.14f - ty) * 1.3f) a = Mathf.Max(a, 0.95f);
            return a;
        });
    }

    /// <summary>(3D를 못 쓸 때) 포탑 + 포신 (위쪽이 포구). 가운데가 회전축</summary>
    private static Texture2D TurretTexture()
    {
        if (_turretTex != null) return _turretTex;
        return _turretTex = Draw("OrientTurret", (x, y) =>
        {
            float a = 0f;
            a = Mathf.Max(a, Box(x, y, 0f, -0.08f, 0.21f, 0.27f, 0.12f));           // 포탑
            a = Mathf.Max(a, Box(x, y, 0f, 0.52f, 0.035f, 0.40f, 0.01f));            // 포신
            a = Mathf.Max(a, Box(x, y, 0f, 0.90f, 0.062f, 0.055f, 0.015f));          // 포구 제퇴기
            return a;
        });
    }

    /// <summary>보는 방향 부채꼴 (위쪽으로 ±22°, 가운데에서 가장자리로 갈수록 옅게)</summary>
    private static Texture2D WedgeTexture()
    {
        if (_wedge != null) return _wedge;
        return _wedge = Draw("OrientWedge", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > 0.94f || r < 0.05f || y <= 0f) return 0f;
            float ang = Mathf.Abs(Mathf.Atan2(x, y) * Mathf.Rad2Deg);
            return ang < 22f ? 1f - 0.5f * r : 0f;
        });
    }
}
