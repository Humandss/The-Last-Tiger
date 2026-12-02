using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 해치 안(큐폴라)에서 보이는 티거 포탑 내부. 기본 도형으로 만들되 실제 배치를 따름:
///  - 큐폴라: 안쪽 링 + 관측창 7개(진짜 구멍 → 바깥이 보임) + 잠망경 하우징, 닫힌 뚜껑 안쪽(잠금 레버·스프링·손잡이)
///  - 포탑: 아이보리(Elfenbein) 도색 벽·천장 + 볼트 줄·보강대, 포탑 링 기어, 매달린 회전 바닥판(줄무늬 판)과 지지대
///  - 링 아래로 보이는 차체: 회청색 벽·천장·바닥, 양옆 탄약고에 눕혀 쌓은 88mm 탄 (철갑탄 검정·고폭탄 올리브+노란 신관, 회녹색 강철 탄피)
///  - 88mm 포 (포의 상하 축에 붙어 같이 움직임): 포미 고리·쐐기식 폐쇄기·개폐 크랭크, 크래들, 주퇴기·복좌기, 고저 섹터 기어,
///    주퇴 방호틀 + 포수 쪽 방호판 + 탄피 자루, 동축 MG34(총몸·방열통·탄띠 주머니·탄피 배출구), 포수 조준경 TZF 9b
///  - 포수석·고저/선회 핸들·선회 기어함·선회 발판, 전차장석·인터콤 상자, 장전수 접이식 자리
///  - 벽: 배전함과 케이블, 실내등(철망), 환풍기, 권총 사격구 마개, 소화기, MP40, 탄창·탄띠 주머니, 방독면 통, 구급함
/// 그리는 법: 내부는 전용 레이어(30). 주 카메라는 그 레이어를 안 그리고, 내부 전용 카메라(URP Overlay)가 위에 덧그림.
/// 조명: 바깥 해는 내부를 안 비추고(레이어 제외), 실내등(따뜻한 색)과 관측창으로 드는 빛(차가운 색)만. 자체 발광은 아주 약하게.
/// 텍스처: Resources/Interior (Tools/make_interior_textures.py). 면 방향에 따라 상자 투영으로 입힘.
/// </summary>
public class TigerInteriorView : MonoBehaviour
{
    public const int Layer = 30;
    public static TigerInteriorView Instance { get; private set; }
    public static bool Active => Instance != null && Instance._shown;
    /// <summary>포탑(실내 기준) — 실내 연기 등이 씀</summary>
    public Transform Turret => _turret;
    /// <summary>실내 공간 (포탑 좌표): 바구니 바닥 ~ 천장, 포탑 벽 안쪽</summary>
    public void InteriorVolume(out Vector3 min, out Vector3 max)
    {
        min = new Vector3(-_rx * 0.85f, _floorY + 0.1f, -_rzB * 0.8f);
        max = new Vector3(_rx * 0.85f, _roofIn - 0.05f, _rzF * 0.75f);
    }

    private const float TexTile = 0.7f;   // 텍스처 한 장이 덮는 크기(m)
    /// <summary>포수 조준경 접안부를 포미 뒷면에서 앞으로 뺀 거리 (TigerInteriorCrew도 씀)</summary>
    public const float SightFwd = 0.5f;
    /// <summary>포수 조준경 가로 위치 (포 축 기준 왼쪽). 예전 -0.28은 접안부 머리·이마 받침이 포미 고리(반폭 0.23)에 파묻혔음</summary>
    public const float SightX = -0.46f;

    private Transform _root, _gunRoot, _hullRoot;   // 포탑과 함께 도는 것 / 포와 함께 오르내리는 것 / 차체에 고정된 것
    private Camera _main, _cam;
    private bool _shown, _logged;
    // 승무원 자리 (포탑 좌표) · 탄약고 탄 (차체 기준점 좌표) · 폐쇄기
    private Vector3 _gunnerSeat, _elevWheel, _travWheel, _loaderStand;
    private float _floorY, _roofIn, _breechBack;
    private readonly List<Vector3> _binPoints = new List<Vector3>();
    private Transform _wedge, _crewRoot, _recoil;
    private Material _shellCase, _shellHead, _shellTip, _shellHeadAP, _shellTipAP;

    private void SpawnCrew(Transform turret, Transform gunPitch)
    {
        if (_root == null || gunPitch == null) return;
        try
        {
            var c = new GameObject("TigerInterior_Crew").transform;
            c.SetParent(_root, false);
            _crewRoot = c;
            // 포 기준은 내부 포 모형(_gunRoot): 포의 상하 축과 방향은 같고 크기 배율은 1 (상하 축 자체엔 모델 원본 배율이 걸려 있을 수 있어,
            // 그대로 쓰면 포미·조준경 위치가 모형과 어긋나 장전수가 엉뚱한 곳에 탄을 꽂았음)
            var crew = gameObject.AddComponent<TigerInteriorCrew>();
            crew.Init(turret, _gunRoot != null ? _gunRoot : gunPitch, _hullRoot, _wedge, _recoil, c, _gunnerSeat, _elevWheel, _travWheel, _loaderStand, _floorY, _roofIn, _breechBack, _binPoints, _shellCase, _shellHead, _shellTip, _shellHeadAP, _shellTipAP);
            crew.SetHullCrew(_driverSeat, _driverWheel, _radioSeat, _radioGrip, _radioSet, _hullFloorY, _hullTopY);
        }
        catch (System.Exception e) { Debug.LogWarning("[TigerInterior] 승무원을 만들지 못했습니다: " + e); }
    }
    // 차체 앞칸 승무원 자리 (차체 기준점 좌표): 조종수 좌석·핸들, 무전수 좌석·MG34 손잡이·무전기
    private Vector3 _driverSeat, _driverWheel, _radioSeat, _radioGrip, _radioSet;
    private float _hullFloorY, _hullTopY;
    private Transform _turret;
    private float _eyeInY;
    private Vector2 _cupXZ;
    private readonly List<Material> _mats = new List<Material>();
    private readonly List<Mesh> _meshes = new List<Mesh>();

    // ── 관통 자국 (안쪽 면): 내 전차가 관통당하면 그 자리 안쪽 벽에 떨어져 나간 구덩이(스캐빙)·그을린 도료를 남김 ─────
    private float _rx, _rzF, _rzB, _ringYIn, _hx, _hz0, _hz1, _hFloor, _hTop;
    private Transform _hullMesh;
    private Material _breachMat;
    private readonly Queue<GameObject> _breaches = new Queue<GameObject>();
    private const int MaxBreaches = 12;

    /// <summary>내 전차가 관통당한 곳(바깥 장갑의 맞은 점·탄 방향·구경 mm) → 내부 벽 같은 자리에 관통 자국.</summary>
    public static void ReportPenetration(Vector3 hitPoint, Vector3 dir, float caliberMm)
    {
        if (Instance != null) Instance.AddBreach(hitPoint, dir, caliberMm);
    }

    private void AddBreach(Vector3 hitPoint, Vector3 dir, float caliberMm)
    {
        if (_root == null) return;
        if (_breachMat == null)
        {
            var tex = Resources.Load<Texture2D>("Interior/int_breach");
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (tex == null || sh == null) return;
            tex.wrapMode = TextureWrapMode.Clamp;
            var m = new Material(sh) { name = "InteriorBreach" };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.35f);
            m.SetFloat("_Metallic", 0.25f);
            m.SetFloat("_Surface", 1f);                 // 반투명 (가장자리 알파로 벽 도색과 섞임)
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            _mats.Add(m);
            _breachMat = m;
        }
        float size = Mathf.Clamp(caliberMm * 0.001f * 4f, 0.18f, 0.6f);   // 데칼 폭 = 구경의 4배 (구멍 = 구경, 떨어져 나간 구덩이 ≈ 2.2배)
        float half = size * 0.5f;

        // 1) 포탑 쪽인지 차체 쪽인지: 포탑 기준 높이로 가름 (포탑 링 위 = 포탑)
        Vector3 p = _root.InverseTransformPoint(hitPoint);
        Transform parent;
        Vector3 c, n;
        bool curved = false;
        if (p.y > _ringYIn - 0.05f || _hullMesh == null)
        {
            parent = _root;
            float ex = p.x / _rx, ez = p.z / (p.z > 0f ? _rzF : _rzB);
            if (p.y > _roofIn - 0.02f && ex * ex + ez * ez < 0.85f)
            {
                // 천장(포탑 지붕)에 맞음
                c = new Vector3(p.x, _roofIn - 0.006f, Mathf.Min(p.z, _rzF * 0.85f));
                n = Vector3.down;
            }
            else
            {
                float th = Mathf.Atan2(p.x, p.z);
                c = Wall(th);
                c.y = Mathf.Clamp(p.y, _ringYIn + half, _roofIn - half);
                if (c.z >= _rzF * 0.92f - 1e-3f) { c.z = _rzF * 0.92f - 0.118f; n = Vector3.back; }   // 앞 (포방패 안쪽 판)
                else
                {
                    float rz = c.z > 0f ? _rzF : _rzB;
                    n = -new Vector3(c.x / (_rx * _rx), 0f, c.z / (rz * rz)).normalized;   // 타원 벽의 안쪽 방향
                    curved = true;
                }
            }
        }
        else
        {
            // 차체 쪽 (링 아래로 보이는 상자 모양 차체 안)
            parent = _hullMesh;
            p = _hullMesh.InverseTransformPoint(hitPoint);
            float fx = Mathf.Abs(p.x) / _hx;
            float fz = p.z > 0f ? p.z / _hz1 : p.z / _hz0;
            float y = Mathf.Clamp(p.y, _hFloor + half, _hTop - half);
            if (fx >= fz)
            {
                float sx = Mathf.Sign(p.x);
                c = new Vector3(sx * (_hx - 0.006f), y, Mathf.Clamp(p.z, _hz0 + half, _hz1 - half));
                n = new Vector3(-sx, 0f, 0f);
            }
            else
            {
                float sz = Mathf.Sign(p.z);
                c = new Vector3(Mathf.Clamp(p.x, -_hx + half, _hx - half), y, sz > 0f ? _hz1 - 0.006f : _hz0 + 0.006f);
                n = new Vector3(0f, 0f, -sz);
            }
        }

        // 2) 작은 격자 판: 곡면 벽이면 꼭짓점마다 벽에 붙여 휘게 함
        Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
        Vector3 v = Vector3.Cross(u, n).normalized;
        float rot = Random.Range(0f, Mathf.PI * 2f);
        Vector3 ru = u * Mathf.Cos(rot) + v * Mathf.Sin(rot), rv = Vector3.Cross(ru, n).normalized;
        const int G = 6;
        var verts = new Vector3[(G + 1) * (G + 1)];
        var uvs = new Vector2[verts.Length];
        var norms = new Vector3[verts.Length];
        var tris = new int[G * G * 6];
        for (int j = 0; j <= G; j++)
            for (int i = 0; i <= G; i++)
            {
                float a = (float)i / G, b = (float)j / G;
                Vector3 q = c + ru * ((a - 0.5f) * size) + rv * ((b - 0.5f) * size);
                Vector3 nn = n;
                if (curved)
                {
                    Vector3 w = Wall(Mathf.Atan2(q.x, q.z));
                    float rz = w.z > 0f ? _rzF : _rzB;
                    nn = -new Vector3(w.x / (_rx * _rx), 0f, w.z / (rz * rz)).normalized;
                    q = new Vector3(w.x, q.y, w.z) + nn * 0.008f;
                }
                int k = j * (G + 1) + i;
                verts[k] = q; uvs[k] = new Vector2(a, b); norms[k] = nn;
            }
        for (int j = 0, t = 0; j < G; j++)
            for (int i = 0; i < G; i++)
            {
                int k = j * (G + 1) + i;
                tris[t++] = k; tris[t++] = k + G + 1; tris[t++] = k + 1;
                tris[t++] = k + 1; tris[t++] = k + G + 1; tris[t++] = k + G + 2;
            }
        var mesh = new Mesh { name = "InteriorBreach", vertices = verts, uv = uvs, normals = norms, triangles = tris };
        // 앞면이 안쪽(보는 쪽)을 향하게: 감기 방향이 n과 반대면 뒤집음
        Vector3 fn = Vector3.Cross(verts[G + 1] - verts[0], verts[1] - verts[0]);
        if (Vector3.Dot(fn, n) < 0f) { System.Array.Reverse(tris); mesh.triangles = tris; }
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        _meshes.Add(mesh);

        var go = new GameObject("InteriorBreach");
        go.layer = Layer;
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _breachMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        _breaches.Enqueue(go);
        while (_breaches.Count > MaxBreaches)
        {
            var old = _breaches.Dequeue();
            if (old != null)
            {
                var mf = old.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) { _meshes.Remove(mf.sharedMesh); Destroy(mf.sharedMesh); }
                Destroy(old);
            }
        }
    }

    // 포탑 안쪽 벽 (BuildAll의 WallAt과 같은 타원; 앞은 포방패 쪽으로 납작)
    private Vector3 Wall(float th)
    {
        float x = _rx * Mathf.Sin(th), z = Mathf.Cos(th) * (Mathf.Cos(th) > 0f ? _rzF : _rzB);
        return new Vector3(x, 0f, Mathf.Min(z, _rzF * 0.92f));
    }

    public static TigerInteriorView Build(Transform turret, Transform gunPitch, Transform hull, Vector3 eyeOutside, Vector3 rim, float cupolaR, Camera main)
    {
        if (turret == null || main == null) return null;
        if (Instance != null) Debug.LogWarning("[TigerInterior] 포탑 내부를 다시 만듦 (이전 것이 남아 있음)\n" + System.Environment.StackTrace);
        var go = new GameObject("TigerInteriorView");
        var v = go.AddComponent<TigerInteriorView>();
        Instance = v;
        v._main = main;
        try { v.BuildAll(turret, gunPitch, hull, eyeOutside, rim, cupolaR); }
        catch (System.Exception e) { Debug.LogWarning("[TigerInterior] 내부를 만들지 못했습니다: " + e); Destroy(go); return null; }
        v.SetupCamera();
        v.SpawnCrew(turret, gunPitch);
        v.Show(false);
        return v;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isLoaded && !_quitting)
            Debug.Log("[TigerInterior] 포탑 내부가 지워짐 (관측창 자국은 기록해 두었다가 다시 만들 때 복원)");
        if (_cam != null && _main != null)
        {
            var md = _main.GetUniversalAdditionalCameraData();
            if (md != null && md.cameraStack != null) md.cameraStack.Remove(_cam);
        }
        if (_root != null) Destroy(_root.gameObject);
        if (_gunRoot != null) Destroy(_gunRoot.gameObject);
        if (_hullRoot != null) Destroy(_hullRoot.gameObject);
        foreach (var m in _mats) if (m != null) Destroy(m);
        foreach (var m in _meshes) if (m != null) Destroy(m);
        if (_glassTex != null) foreach (var t in _glassTex) if (t != null) Destroy(t);
    }

    // ── 발사 충격: 88mm를 쏘는 순간 포탑 전체가 "쿵" 하고 뒤로 밀렸다 떨리며 돌아옴 ─────
    // 포탑 안(벽·천장·장비·승무원)과 포 모형을 같은 만큼 흔듦. 바깥 장갑과 어긋나 보이지 않게 아주 작게(최대 약 1.5cm·0.6°)
    private float _joltT = -1f;
    private Vector3 _joltAxis;

    /// <summary>주포 발사 (TigerInteriorCrew가 발사를 감지하면 부름)</summary>
    public static void Jolt()
    {
        if (Instance == null) return;
        Instance._joltT = 0f;
        Instance._joltAxis = new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(0.6f, 1f)).normalized;
    }

    private void ApplyJolt()
    {
        if (_root == null) return;
        if (_joltT < 0f) return;
        _joltT += Time.deltaTime;
        float t = _joltT;
        // 처음 0.04초에 확 밀리고, 그 뒤 떨리며(약 9Hz) 0.6초에 걸쳐 잦아듦
        float env = t < 0.04f ? t / 0.04f : Mathf.Exp(-(t - 0.04f) * 7f);
        float wob = t < 0.04f ? 1f : Mathf.Cos((t - 0.04f) * 56f);
        float a = env * wob;
        if (t > 0.65f) { a = 0f; _joltT = -1f; }
        Vector3 back = new Vector3(0f, 0.004f, -0.015f) * a;                       // 포탑 좌표: 뒤로·살짝 위로
        Quaternion rock = Quaternion.Euler(-0.6f * a * _joltAxis.z, 0.25f * a * _joltAxis.x, 0.35f * a * _joltAxis.x);
        _root.localPosition = back;
        _root.localRotation = rock;
        if (_gunRoot != null && _turret != null)
        {
            // 포 모형은 포의 상하 축 아래에 있어서, 같은 세계 좌표 변위를 그 좌표로 바꿔 줌
            Vector3 worldOff = _turret.TransformVector(back);
            _gunRoot.localPosition = _gunRoot.parent != null ? _gunRoot.parent.InverseTransformVector(worldOff) : worldOff;
        }
    }

    private static bool _quitting;
    private void OnApplicationQuit() => _quitting = true;

    private void LateUpdate()
    {
        ApplyJolt();
        bool want = CommanderHatch.Inside01 > 0.6f && !(BossCutscene.Active || IntroCutscene.Active);
        if (want != _shown) Show(want);
        if (_shown && _cam != null && _main != null) MatchLens();
        if (_shown) ExcludeOutsideLights();   // 매 프레임 (그려지기 전에 막아야 첫 섬광도 안 비춤. 조명은 몇십 개뿐이라 가벼움)
        // 진단: 완전히 들어갔을 때 카메라가 큐폴라 관측창 높이·가운데에 있는지 한 번 기록
        if (_shown && !_logged && CommanderHatch.Inside01 > 0.99f && _turret != null && _main != null)
        {
            _logged = true;
            Vector3 c = _turret.InverseTransformPoint(_main.transform.position);
            Debug.Log($"[TigerInterior] 들어간 카메라 (포탑 좌표) {c:F2} / 관측창 높이 {_eyeInY:F2}, 큐폴라 가운데 ({_cupXZ.x:F2}, {_cupXZ.y:F2}) → 높이 차 {c.y - _eyeInY:+0.00;-0.00}m, 가운데에서 {new Vector2(c.x - _cupXZ.x, c.z - _cupXZ.y).magnitude:0.00}m");
        }
    }

    private void Show(bool on)
    {
        _shown = on;
        if (_root != null) _root.gameObject.SetActive(on);
        if (_gunRoot != null) _gunRoot.gameObject.SetActive(on);
        if (_hullRoot != null) _hullRoot.gameObject.SetActive(on);
        if (_cam != null) _cam.enabled = on;
    }

    private float _nextLightScan;

    /// <summary>
    /// 바깥 조명(해·피격 폭발·포구 화염·불)이 내부를 비추지 않게. 내부를 만든 뒤에 생긴 이펙트 조명도 막아야 해서 안에 있는 동안 계속 확인
    /// (예전엔 처음 한 번만 막아서, 피격 폭발의 붉은 빛이 포탑 내부·승무원을 물들였음)
    /// </summary>
    private void ExcludeOutsideLights()
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if ((l.cullingMask & (1 << Layer)) == 0) continue;
            if (_root != null && l.transform.IsChildOf(_root)) continue;
            if (_hullRoot != null && l.transform.IsChildOf(_hullRoot)) continue;
            l.cullingMask &= ~(1 << Layer);
        }
    }

    /// <summary>
    /// 내부 카메라 렌즈를 주 카메라와 똑같이. 주 카메라는 "물리 카메라"(센서 36×24mm, 가로 맞춤)라서 화면 비율이 3:2가 아니면
    /// 실제 세로 시야가 fieldOfView 값과 다름 (16:9면 60° → 약 52°). 예전엔 fieldOfView만 복사해서 내부(큐폴라·포탑 안)가
    /// 바깥보다 조금 작게 그려졌고, 시점을 돌리면 둘이 다른 속도로 움직여 해치가 따로 노는 것처럼 보였음
    /// (화면이 넓을수록 더 심함 → 전체 화면 빌드에서 에디터보다 훨씬 심했음)
    /// </summary>
    private void MatchLens()
    {
        _cam.usePhysicalProperties = _main.usePhysicalProperties;
        if (_main.usePhysicalProperties)
        {
            _cam.sensorSize = _main.sensorSize;
            _cam.gateFit = _main.gateFit;
            _cam.lensShift = _main.lensShift;
            _cam.focalLength = _main.focalLength;
        }
        else _cam.fieldOfView = _main.fieldOfView;
    }

    private void SetupCamera()
    {
        var go = new GameObject("InteriorCamera");
        go.transform.SetParent(_main.transform, false);
        _cam = go.AddComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.Depth;
        _cam.cullingMask = 1 << Layer;
        _cam.nearClipPlane = 0.01f;
        _cam.farClipPlane = 8f;
        MatchLens();
        var data = _cam.GetUniversalAdditionalCameraData();
        data.renderType = CameraRenderType.Overlay;
        data.renderShadows = false;
        var md = _main.GetUniversalAdditionalCameraData();
        if (md.renderType != CameraRenderType.Base) Debug.LogWarning("[TigerInterior] 주 카메라가 Base가 아니라 내부 카메라를 겹치지 못할 수 있습니다.");
        md.cameraStack.Add(_cam);
        _main.cullingMask &= ~(1 << Layer);
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if ((_root == null || !l.transform.IsChildOf(_root)) && (_hullRoot == null || !l.transform.IsChildOf(_hullRoot))) l.cullingMask &= ~(1 << Layer);
    }

    // ── 재질 ─────────────────────────────────────────
    private Material Mat(string tex, Color tint, float smooth = 0.25f, float metal = 0f, float glow = 0.03f)   // 자체 발광은 아주 약하게 (실제 전차 안은 어둑함)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TigerInterior_" + (tex ?? "plain") };
        Texture2D t = tex != null ? Resources.Load<Texture2D>("Interior/" + tex) : null;
        if (t != null) { t.wrapMode = TextureWrapMode.Repeat; m.SetTexture("_BaseMap", t); m.mainTexture = t; }
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", tint * glow);
        if (t != null) m.SetTexture("_EmissionMap", t);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        _mats.Add(m);
        return m;
    }

    // ── 메시 쌓기 ───────────────────────────────────────
    private class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly Dictionary<Material, List<int>> sub = new Dictionary<Material, List<int>>();

        // ── 전차장 몸 자리 비워 두기: 큐폴라 아래 기둥 모양 공간을 지나가는 막대·관·긴 통은 만들지 않음 (1인칭 몸·시야를 가로지르지 않게)
        public bool ko;
        public string koName;
        public Vector3 koOffset;          // 이 묶음 좌표 → 포탑 좌표 (포와 함께 도는 묶음은 포 축 위치)
        public Vector2 koXZ;              // 큐폴라 가운데 (포탑 좌표)
        public float koR, koY0, koY1;
        public bool Blocks(Vector3 a, Vector3 b, int line)
        {
            if (!ko) return false;
            for (int i = 0; i <= 16; i++)
            {
                Vector3 q = Vector3.Lerp(a, b, i / 16f) + koOffset;
                if (q.y < koY0 || q.y > koY1) continue;
                if (new Vector2(q.x - koXZ.x, q.z - koXZ.y).sqrMagnitude > koR * koR) continue;
                Debug.Log($"[TigerInterior] 전차장 자리를 가로질러 빼 둔 부품: {koName} (TigerInteriorView.cs {line}번째 줄)");
                return true;
            }
            return false;
        }
        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c)
        {
            if (!sub.TryGetValue(m, out var l)) sub[m] = l = new List<int>();
            l.Add(v.Count); v.Add(a); l.Add(v.Count); v.Add(b); l.Add(v.Count); v.Add(c);
        }
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(m, a, b, c); Tri(m, a, c, d); }
        public void Box(Material m, Vector3 c, Vector3 size, Quaternion r)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(int sx, int sy, int sz) => c + r * new Vector3(sx * h.x, sy * h.y, sz * h.z);
            Quad(m, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
            Quad(m, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1));
            Quad(m, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
            Quad(m, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1));
            Quad(m, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1));
            Quad(m, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
        }
        public void Box(Material m, Vector3 c, Vector3 size) => Box(m, c, size, Quaternion.identity);
        /// <summary>두 점 사이의 각진 막대</summary>
        public void Bar(Material m, Vector3 a, Vector3 b, float w, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            Vector3 d = b - a; if (d.sqrMagnitude < 1e-6f) return;
            if (Blocks(a, b, line)) return;
            Box(m, (a + b) * 0.5f, new Vector3(w, w, d.magnitude), Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > 0.9f ? Vector3.forward : Vector3.up));
        }
        public void Cyl(Material m, Vector3 c, Vector3 axis, float r, float len, int seg = 14, float r2 = -1f, bool caps = true, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            axis.Normalize();
            if (len > 0.25f && Blocks(c - axis * len * 0.5f, c + axis * len * 0.5f, line)) return;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(axis, u);
            Vector3 a0 = c - axis * len * 0.5f, a1 = c + axis * len * 0.5f;
            if (r2 < 0f) r2 = r;
            for (int i = 0; i < seg; i++)
            {
                float t0 = i * Mathf.PI * 2f / seg, t1 = (i + 1) * Mathf.PI * 2f / seg;
                Vector3 d0 = u * Mathf.Cos(t0) + w * Mathf.Sin(t0), d1 = u * Mathf.Cos(t1) + w * Mathf.Sin(t1);
                Quad(m, a0 + d0 * r, a0 + d1 * r, a1 + d1 * r2, a1 + d0 * r2);
                if (caps) { Tri(m, a0, a0 + d1 * r, a0 + d0 * r); Tri(m, a1, a1 + d0 * r2, a1 + d1 * r2); }
            }
        }
        /// <summary>점들을 지나는 관 (케이블·배관·손잡이 고리)</summary>
        public void Tube(Material m, IList<Vector3> pts, float r, int seg = 6, bool closed = false, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            int n = pts.Count; if (n < 2) return;
            for (int i = 0; i + 1 < n; i++) if (Blocks(pts[i], pts[i + 1], line)) return;
            var rings = new Vector3[n, seg];
            Vector3 prevU = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = closed ? pts[(i + 1) % n] - pts[(i - 1 + n) % n] : pts[Mathf.Min(i + 1, n - 1)] - pts[Mathf.Max(i - 1, 0)];
                t.Normalize();
                Vector3 u = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized : Vector3.ProjectOnPlane(prevU, t).normalized;
                if (u.sqrMagnitude < 0.5f) u = Vector3.Cross(t, Vector3.right).normalized;
                prevU = u;
                Vector3 w = Vector3.Cross(t, u);
                for (int k = 0; k < seg; k++) { float a = k * Mathf.PI * 2f / seg; rings[i, k] = pts[i] + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r; }
            }
            int last = closed ? n : n - 1;
            for (int i = 0; i < last; i++)
            {
                int j = (i + 1) % n;
                for (int k = 0; k < seg; k++) { int k1 = (k + 1) % seg; Quad(m, rings[i, k], rings[i, k1], rings[j, k1], rings[j, k]); }
            }
        }
        /// <summary>둥근 핸들 (테 + 살 3개 + 가운데 축 + 손잡이)</summary>
        public void Wheel(Material rimM, Material hubM, Vector3 c, Vector3 axis, float r)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(axis, u);
            var ring = new List<Vector3>();
            for (int i = 0; i < 20; i++) { float a = i * Mathf.PI * 2f / 20; ring.Add(c + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r); }
            Tube(rimM, ring, r * 0.12f, 6, true);
            for (int i = 0; i < 3; i++) { float a = i * Mathf.PI * 2f / 3; Bar(hubM, c, c + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r, r * 0.1f); }
            Cyl(hubM, c, axis, r * 0.18f, r * 0.3f, 10);
            Cyl(rimM, c + u * r + axis * r * 0.35f, axis, r * 0.08f, r * 0.7f, 8);
        }
        public Mesh ToMesh(string name, out Material[] mats)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            // 상자 투영 UV: 삼각형마다 가장 많이 향한 축을 빼고 나머지 두 축으로
            var uv = new Vector2[v.Count];
            for (int i = 0; i + 2 < v.Count; i += 3)
            {
                Vector3 n = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]);
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = v[i + k] / TexTile;
                    uv[i + k] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
                }
            }
            mesh.SetVertices(v);
            mesh.uv = uv;
            mesh.subMeshCount = sub.Count;
            mats = new Material[sub.Count];
            int s = 0;
            foreach (var kv in sub) { mats[s] = kv.Key; mesh.SetTriangles(kv.Value, s); s++; }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private Transform Emit(MB b, Transform parent, string name)
    {
        var go = new GameObject(name);
        go.layer = Layer;
        go.transform.SetParent(parent, false);
        Vector3 ls = parent.lossyScale;   // 부모 크기 배율이 1이 아니어도 미터 단위 그대로
        go.transform.localScale = new Vector3(1f / Mathf.Max(1e-4f, ls.x), 1f / Mathf.Max(1e-4f, ls.y), 1f / Mathf.Max(1e-4f, ls.z));
        var mesh = b.ToMesh(name, out var mats);
        _meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return go.transform;
    }

    private void AddLight(Transform parent, Vector3 localPos, LightType type, Color c, float intensity, float range, Quaternion rot)
    {
        var go = new GameObject("InteriorLight");
        go.layer = Layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot;
        var l = go.AddComponent<Light>();
        l.type = type; l.color = c; l.intensity = intensity; l.range = range;
        l.shadows = LightShadows.None;
        l.cullingMask = 1 << Layer;
        if (type == LightType.Spot) { l.spotAngle = 115f; l.innerSpotAngle = 40f; }
    }

    // ── 내부 전체 ───────────────────────────────────────
    /// <summary>
    /// 링 아래로 보이는 차체 안 (차체 기준, +z = 앞). 실제 티거 배치를 따름:
    ///  - 바닥: 좌우로 지나가는 토션바 덮개(가로 턱), 가운데를 앞뒤로 지나는 구동축(뒤 엔진 → 앞 변속기)과 이음매
    ///  - 앞칸: 가운데 큰 변속기 상자 + 좌우 조향 장치, 왼쪽 조종수석(핸들·계기판·관측창), 오른쪽 무전수석(무전기 두 대·MG34 볼 마운트)
    ///  - 뒤: 엔진실 격벽(보강 리브·점검창), 소화기
    ///  - 옆벽: 세로 보강 리브
    /// </summary>
    private void BuildHullDetail(MB bh, Material paint, Material steel, Material dark, Material black, Material leather, Material canvas,
                                 Material green, Material red, float hx, float hz0, float hz1, float floorY, float top, float R)
    {
        float H = top - floorY;
        // 바닥 토션바 덮개 (가로 턱) + 구동축
        for (float z = hz0 + 0.15f; z < hz1 - 0.1f; z += 0.32f)
            bh.Box(dark, new Vector3(0f, floorY + 0.025f, z), new Vector3(hx * 2f - 0.02f, 0.05f, 0.09f));
        float shaftY = floorY + 0.16f;
        bh.Cyl(black, new Vector3(0f, shaftY, (hz0 + hz1) * 0.5f), Vector3.forward, 0.045f, hz1 - hz0 - 0.4f, 10);
        for (int k = 0; k < 3; k++)
        {
            float z = Mathf.Lerp(hz0 + 0.3f, hz1 - 0.6f, k / 2f);
            bh.Cyl(dark, new Vector3(0f, shaftY, z), Vector3.forward, 0.075f, 0.09f, 10);                    // 이음매(유니버설 조인트)
            bh.Box(dark, new Vector3(0f, (floorY + shaftY) * 0.5f, z), new Vector3(0.06f, shaftY - floorY, 0.05f));  // 받침
        }
        // 옆벽 세로 리브
        for (int s = -1; s <= 1; s += 2)
            for (float z = hz0 + 0.2f; z < hz1; z += 0.45f)
                bh.Box(paint, new Vector3(s * (hx - 0.02f), floorY + H * 0.5f, z), new Vector3(0.04f, H, 0.05f));

        // ── 앞칸: 변속기 + 조향 장치
        float gz = hz1 - 0.38f;
        bh.Box(dark, new Vector3(0f, floorY + 0.3f, gz), new Vector3(0.62f, 0.6f, 0.55f));
        bh.Box(dark, new Vector3(0f, floorY + 0.62f, gz + 0.05f), new Vector3(0.48f, 0.08f, 0.42f));          // 변속기 위 덮개
        for (int s = -1; s <= 1; s += 2)
        {
            bh.Cyl(dark, new Vector3(s * 0.48f, floorY + 0.32f, gz), Vector3.right, 0.2f, 0.32f, 16);          // 조향 드럼
            bh.Cyl(black, new Vector3(s * 0.75f, floorY + 0.32f, gz), Vector3.right, 0.07f, 0.3f, 10);         // 구동축 → 기동륜
        }
        bh.Bar(dark, new Vector3(0.12f, floorY + 0.66f, gz - 0.15f), new Vector3(0.12f, floorY + 0.95f, gz - 0.3f), 0.018f);   // 변속 레버
        bh.Cyl(black, new Vector3(0.12f, floorY + 0.96f, gz - 0.31f), Vector3.up, 0.03f, 0.05f, 8);

        // 조종수석 (왼쪽)
        float dx = -Mathf.Min(hx - 0.35f, 0.6f);   // 양옆 탄약고(x ±0.81~)와 겹치지 않게
        // 조종수·무전수 자리: 포탑 바구니(링 안쪽) 앞으로 빼고, 앉은 머리가 차체 천장 밑에 들어가게 좌석을 낮춤
        // (예전엔 바구니 위쪽·포탑 링 높이까지 머리가 올라와 승무원이 포탑 바닥을 뚫고 나왔음)
        float dz = Mathf.Clamp(R + 0.12f, hz1 - 0.8f, hz1 - 0.42f);
        float sh = Mathf.Clamp(H - 1.02f, 0.18f, 0.4f);
        bh.Box(leather, new Vector3(dx, floorY + sh, dz), new Vector3(0.38f, 0.07f, 0.36f));
        bh.Box(leather, new Vector3(dx, floorY + sh + 0.28f, dz - 0.2f), new Vector3(0.36f, 0.42f, 0.06f), Quaternion.Euler(-10f, 0f, 0f));
        bh.Bar(dark, new Vector3(dx, floorY, dz), new Vector3(dx, floorY + sh - 0.03f, dz), 0.035f);
        bh.Wheel(black, dark, new Vector3(dx, floorY + sh + 0.38f, hz1 - 0.38f), new Vector3(0f, 0.55f, -1f).normalized, 0.17f);   // 조향 핸들 (오스트리아식 핸들)
        bh.Bar(dark, new Vector3(dx, floorY + 0.7f, hz1 - 0.3f), new Vector3(dx, floorY + 0.55f, hz1 - 0.08f), 0.025f);
        bh.Box(black, new Vector3(dx + 0.05f, top - 0.32f, hz1 - 0.04f), new Vector3(0.42f, 0.22f, 0.06f));        // 계기판
        for (int i = 0; i < 4; i++)
            bh.Cyl(paint, new Vector3(dx - 0.12f + i * 0.09f, top - 0.3f, hz1 - 0.075f), Vector3.back, 0.028f, 0.01f, 10);   // 계기 바늘판
        bh.Box(black, new Vector3(dx, top - 0.1f, hz1 - 0.06f), new Vector3(0.3f, 0.08f, 0.1f));                // 조종수 관측창
        _driverSeat = new Vector3(dx, floorY + sh + 0.035f, dz); _driverWheel = new Vector3(dx, floorY + sh + 0.38f, hz1 - 0.38f); _hullFloorY = floorY; _hullTopY = top;
        for (int s = -1; s <= 1; s += 2)
            bh.Bar(dark, new Vector3(dx + s * 0.12f, floorY + 0.12f, hz1 - 0.2f), new Vector3(dx + s * 0.1f, floorY + 0.28f, hz1 - 0.45f), 0.02f);   // 페달

        // 무전수석 (오른쪽): 무전기 두 대, MG34 볼 마운트
        float rxs = -dx;
        bh.Box(leather, new Vector3(rxs, floorY + sh, dz), new Vector3(0.38f, 0.07f, 0.36f));
        bh.Box(leather, new Vector3(rxs, floorY + sh + 0.28f, dz - 0.2f), new Vector3(0.36f, 0.42f, 0.06f), Quaternion.Euler(-10f, 0f, 0f));
        bh.Bar(dark, new Vector3(rxs, floorY, dz), new Vector3(rxs, floorY + sh - 0.03f, dz), 0.035f);
        bh.Box(dark, new Vector3(0.24f, floorY + 0.7f, gz + 0.02f), new Vector3(0.34f, 0.03f, 0.46f));          // 무전기 받침 (변속기 위)
        for (int i = 0; i < 2; i++)
        {
            Vector3 rc = new Vector3(0.24f, floorY + 0.83f + i * 0.0f, gz - 0.1f + i * 0.24f);
            bh.Box(green, rc, new Vector3(0.3f, 0.22f, 0.2f));
            bh.Box(black, rc + new Vector3(0f, 0.02f, -0.105f), new Vector3(0.24f, 0.14f, 0.01f));               // 앞판
            for (int k = 0; k < 3; k++) bh.Cyl(black, rc + new Vector3(-0.08f + k * 0.08f, -0.04f, -0.115f), Vector3.back, 0.018f, 0.02f, 8);   // 다이얼
        }
        Vector3 mg = new Vector3(rxs + 0.05f, top - 0.18f, hz1 - 0.06f);
        bh.Cyl(dark, mg, Vector3.forward, 0.11f, 0.08f, 14);                                                     // 볼 마운트
        bh.Box(black, mg + new Vector3(0f, -0.02f, -0.28f), new Vector3(0.06f, 0.1f, 0.42f));                    // MG34 총몸
        bh.Box(black, mg + new Vector3(0f, -0.12f, -0.4f), new Vector3(0.035f, 0.12f, 0.05f), Quaternion.Euler(15f, 0f, 0f));   // 손잡이
        bh.Box(canvas, mg + new Vector3(0.08f, -0.14f, -0.25f), new Vector3(0.12f, 0.14f, 0.18f));                // 탄띠 자루
        _radioSeat = new Vector3(rxs, floorY + sh + 0.035f, dz); _radioGrip = mg + new Vector3(0f, -0.12f, -0.42f); _radioSet = new Vector3(0.24f, floorY + 0.83f, gz - 0.21f);

        // ── 뒤: 엔진실 격벽 (보강 리브·점검창·소화기)
        for (float x = -hx + 0.25f; x < hx - 0.1f; x += 0.42f)
            bh.Box(paint, new Vector3(x, floorY + H * 0.5f, hz0 + 0.025f), new Vector3(0.05f, H, 0.05f));
        bh.Box(dark, new Vector3(0f, floorY + H * 0.45f, hz0 + 0.02f), new Vector3(0.6f, 0.4f, 0.03f));             // 엔진 점검창
        for (int s = -1; s <= 1; s += 2)
            for (int t = -1; t <= 1; t += 2)
                bh.Cyl(black, new Vector3(s * 0.26f, floorY + H * 0.45f + t * 0.16f, hz0 + 0.04f), Vector3.forward, 0.018f, 0.02f, 8);   // 나비 볼트
        Vector3 ext = new Vector3(hx - 0.25f, floorY + 0.45f, hz0 + 0.12f);
        bh.Cyl(red, ext, Vector3.up, 0.065f, 0.5f, 12);                                                        // 소화기
        bh.Cyl(black, ext + Vector3.up * 0.28f, Vector3.up, 0.025f, 0.06f, 8);
    }

    // ── 관측창 방탄유리 (큐폴라 7개) ─────────────────────────
    // 실제 큐폴라 관측창은 두꺼운 방탄유리 블록. 평소엔 살짝 초록빛만 돌고 거의 투명.
    // 적 기관총 총알이 맞으면(BallisticManager → ReportBulletHit) 그 자리에 총알이 박힌 자국(가운데 납 덩이 + 서리 낀 고리 + 사방으로 뻗은 금)이 생기고,
    // 여러 발 맞을수록 유리 전체가 뿌옇게 흐려져 그 창으로는 잘 안 보이게 됨 (실제로 적이 관측창을 기관총으로 노려 전차장 눈을 가렸음)
    private struct Slit { public Vector3 c; public Quaternion r; public float w, h; }
    private readonly List<Slit> _slits = new List<Slit>();
    private float _cr;
    private Texture2D[] _glassTex;
    private int[] _glassHits;
    private const int GlassW = 192, GlassH = 64;
    // 관측창에 맞은 자리 기록 (씬 하나 동안 유지). 어떤 이유로든 포탑 내부가 다시 만들어져도 금 간 자리를 그대로 다시 그림
    private struct CrackRec { public int k; public float u, v; }
    private static readonly List<CrackRec> _crackLog = new List<CrackRec>();
    private static int _crackScene = -1;
    private bool _replaying;
    private const float SlitHalfDeg = 16.5f;

    private void BuildVisionGlass()
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null || _root == null || _slits.Count == 0) return;
        _glassTex = new Texture2D[_slits.Count];
        _glassHits = new int[_slits.Count];
        var clear = new Color(0.5f, 0.62f, 0.55f, 0.06f);   // 방탄유리의 옅은 초록빛
        var px = new Color[GlassW * GlassH];
        for (int i = 0; i < px.Length; i++) px[i] = clear;
        int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (scene != _crackScene) { _crackScene = scene; _crackLog.Clear(); }   // 새 판(씬을 다시 불러옴)이면 깨끗한 유리
        for (int k = 0; k < _slits.Count; k++)
        {
            var tex = new Texture2D(GlassW, GlassH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "VisionGlass" + k };
            tex.SetPixels(px); tex.Apply();
            _glassTex[k] = tex;
            var m = new Material(sh) { name = "VisionGlass" };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_Cull", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _mats.Add(m);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "VisionGlass" + k;
            q.layer = Layer;
            q.transform.SetParent(_root, false);
            q.transform.localPosition = _slits[k].c;
            q.transform.localRotation = _slits[k].r;            // 앞면(-z)이 안쪽(눈)을 봄
            q.transform.localScale = new Vector3(_slits[k].w, _slits[k].h, 1f);
            var mr = q.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        if (_crackLog.Count > 0)
        {
            _replaying = true;
            foreach (var c in _crackLog) if (c.k < _slits.Count) Crack(c.k, c.u, c.v);
            _replaying = false;
            Debug.Log($"[TigerInterior] 포탑 내부를 다시 만들어 관측창 총알 자국 {_crackLog.Count}개를 다시 그림");
        }
    }

    /// <summary>총알이 맞은 곳이 큐폴라 관측창이면 유리에 금을 내고 true (유리가 막음). 아니면 false</summary>
    public static bool ReportBulletHit(Vector3 worldPoint, Vector3 dir)
    {
        var v = Instance;
        if (v == null || v._root == null || v._glassTex == null) return false;
        Vector3 p = v._root.InverseTransformPoint(worldPoint);
        float dx = p.x - v._cupXZ.x, dz = p.z - v._cupXZ.y;
        float hd = Mathf.Sqrt(dx * dx + dz * dz);
        float dy = p.y - v._eyeInY;
        if (hd > v._cr + 0.4f || Mathf.Abs(dy) > 0.09f) return false;
        Vector3 ld = v._root.InverseTransformDirection(dir);
        if (hd > 1e-3f && (ld.x * -dx + ld.z * -dz) / hd < 0.15f) return false;   // 큐폴라 바깥에서 안쪽으로 날아온 총알만
        float az = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        for (int k = 0; k < v._slits.Count; k++)
        {
            float d = Mathf.DeltaAngle(k * 360f / v._slits.Count, az);
            if (Mathf.Abs(d) >= SlitHalfDeg) continue;
            float u = 1f - (0.5f + d / (2f * SlitHalfDeg));          // 안에서 보므로 좌우 반대
            float vv = Mathf.Clamp(0.5f + dy / 0.14f, 0.15f, 0.85f);
            v.Crack(k, u, vv);
            return true;
        }
        return false;
    }

    private void Crack(int k, float u, float v)
    {
        var tex = _glassTex[k];
        if (tex == null) return;
        if (!_replaying) _crackLog.Add(new CrackRec { k = k, u = u, v = v });
        _glassHits[k]++;
        var px = tex.GetPixels();
        var rng = new System.Random(k * 7919 + _glassHits[k] * 104729);
        float R() => (float)rng.NextDouble();
        void Blend(int x, int y, Color c, float a)
        {
            if (x < 0 || y < 0 || x >= GlassW || y >= GlassH || a <= 0f) return;
            int i = y * GlassW + x;
            Color o = px[i];
            float na = o.a + (1f - o.a) * a;
            px[i] = new Color(Mathf.Lerp(o.r, c.r, a), Mathf.Lerp(o.g, c.g, a), Mathf.Lerp(o.b, c.b, a), na);
        }
        // 맞을수록 유리 전체가 뿌옇게 (최대 약 55%)
        float haze = Mathf.Min(0.12f * _glassHits[k], 0.55f);
        for (int i = 0; i < px.Length; i++)
            if (px[i].a < haze) px[i] = new Color(Mathf.Lerp(px[i].r, 0.78f, 0.3f), Mathf.Lerp(px[i].g, 0.8f, 0.3f), Mathf.Lerp(px[i].b, 0.78f, 0.3f), haze);
        int cx = Mathf.RoundToInt(u * (GlassW - 1)), cy = Mathf.RoundToInt(v * (GlassH - 1));
        Color white = new Color(0.92f, 0.94f, 0.92f), lead = new Color(0.38f, 0.38f, 0.4f);
        // 서리 낀 고리 (깨진 유리 가루가 하얗게)
        for (int y = -14; y <= 14; y++)
            for (int x = -14; x <= 14; x++)
            {
                float d = Mathf.Sqrt(x * x + y * y);
                if (d > 13f) continue;
                Blend(cx + x, cy + y, white, Mathf.Clamp01(1f - d / 13f) * 0.75f * (0.7f + 0.3f * R()));
            }
        // 사방으로 뻗은 금 (곧게 가다 꺾이고, 가끔 갈라짐)
        int n = 10 + rng.Next(6);
        float[] angs = new float[n];
        for (int i = 0; i < n; i++)
        {
            float a = (i + R() * 0.6f) / n * Mathf.PI * 2f;
            angs[i] = a;
            float len = 18f + R() * 55f;
            float x = cx, y = cy;
            for (float t = 0f; t < len; t += 0.7f)
            {
                if (t > len * 0.45f && R() < 0.02f) a += (R() - 0.5f) * 0.6f;   // 꺾임
                x += Mathf.Cos(a) * 0.7f; y += Mathf.Sin(a) * 0.7f;
                float fade = 1f - t / len * 0.6f;
                Blend(Mathf.RoundToInt(x), Mathf.RoundToInt(y), white, 0.8f * fade);
                if (R() < 0.012f)                                                  // 곁가지
                {
                    float b = a + (R() < 0.5f ? 0.7f : -0.7f), bx = x, by = y, bl = 6f + R() * 14f;
                    for (float s2 = 0f; s2 < bl; s2 += 0.7f) { bx += Mathf.Cos(b) * 0.7f; by += Mathf.Sin(b) * 0.7f; Blend(Mathf.RoundToInt(bx), Mathf.RoundToInt(by), white, 0.55f * (1f - s2 / bl)); }
                }
            }
        }
        // 동심원 금 (일부만)
        foreach (float rr in new[] { 16f + R() * 4f, 28f + R() * 8f })
            for (int i = 0; i < n; i++)
            {
                if (R() < 0.45f) continue;
                float a0 = angs[i], a1 = angs[(i + 1) % n] + (i == n - 1 ? Mathf.PI * 2f : 0f);
                for (float a = a0; a < a1; a += 0.6f / rr)
                    Blend(cx + Mathf.RoundToInt(Mathf.Cos(a) * rr), cy + Mathf.RoundToInt(Mathf.Sin(a) * rr), white, 0.55f);
            }
        // 가운데 박힌 총알 (납 덩이)
        for (int y = -5; y <= 5; y++)
            for (int x = -5; x <= 5; x++)
            {
                float d = Mathf.Sqrt(x * x + y * y);
                if (d <= 4.5f) Blend(cx + x, cy + y, lead, 0.95f * Mathf.Clamp01((4.5f - d) / 1.5f + 0.4f));
            }
        tex.SetPixels(px);
        tex.Apply();
        if (!_replaying) Debug.Log($"[TigerInterior] 관측창 {k + 1}번에 총알 ({_glassHits[k]}발째)");
    }

    private void BuildAll(Transform turret, Transform gunPitch, Transform hull, Vector3 eyeOutside, Vector3 rimW, float cupR)
    {
        Material paint = Mat("int_paint", Color.white, 0.25f);
        Material steel = Mat("int_steel", Color.white, 0.35f, 0.3f);
        Material dark = Mat("int_steel", new Color(0.42f, 0.42f, 0.42f), 0.4f, 0.5f);
        Material black = Mat("int_steel", new Color(0.16f, 0.16f, 0.16f), 0.35f, 0.4f);
        Material floorM = Mat("int_floor", Color.white, 0.3f, 0.4f);
        Material canvas = Mat("int_canvas", Color.white, 0.05f);
        Material leather = Mat("int_canvas", new Color(0.55f, 0.36f, 0.24f), 0.3f);
        Material caseM = Mat("int_steel", new Color(1.15f, 1.3f, 1.05f), 0.45f, 0.5f);           // 회녹색 강철 탄피
        Material apM = Mat(null, new Color(0.08f, 0.08f, 0.08f), 0.4f, 0.3f);
        Material heM = Mat(null, new Color(0.82f, 0.68f, 0.18f), 0.35f, 0.1f);    // 고폭탄: 노랑
        Material yellow = Mat(null, new Color(0.85f, 0.7f, 0.15f), 0.35f);
        Material whiteM = Mat(null, new Color(0.85f, 0.85f, 0.82f), 0.3f);
        Material red = Mat(null, new Color(0.6f, 0.08f, 0.06f), 0.4f);
        Material brass = Mat(null, new Color(0.72f, 0.55f, 0.25f), 0.6f, 0.8f);
        Material gasCan = Mat(null, new Color(0.34f, 0.37f, 0.3f), 0.3f, 0.2f);
        Material bulb = Mat(null, new Color(1f, 0.85f, 0.55f), 0.5f, 0f, 1.1f);   // 은은한 전구 (전투 중엔 어둡게 둠)

        // 포탑 크기
        Bounds tb = new Bounds(Vector3.zero, new Vector3(1.9f, 1f, 2.2f));
        float bestVol = 0f;
        foreach (var mf in turret.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponentInParent<CupolaHatchLid>() != null) continue;
            Bounds mb = mf.sharedMesh.bounds; var b = new Bounds(); bool any = false;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = turret.InverseTransformPoint(mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
            float vol = b.size.x * b.size.y * b.size.z;
            if (vol > bestVol && b.size.x < 4f && b.size.z < 6f) { bestVol = vol; tb = b; }
        }
        Vector3 eyeL = turret.InverseTransformPoint(eyeOutside);
        float rimY = turret.InverseTransformPoint(rimW).y;
        float roofY = float.NegativeInfinity;
        foreach (var h in Physics.RaycastAll(turret.TransformPoint(new Vector3(0f, rimY + 1f, 0.15f)), -turret.up, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!h.collider.transform.IsChildOf(turret.root)) continue;
            float y = turret.InverseTransformPoint(h.point).y;
            if (y < rimY - 0.12f && y > rimY - 0.7f) roofY = Mathf.Max(roofY, y);
        }
        if (float.IsNegativeInfinity(roofY)) roofY = rimY - 0.3f;
        float roofIn = roofY - 0.08f;
        float ringY = roofIn - 0.8f;          // 포탑 링 (차체 천장 높이)
        float floorY = roofIn - 1.85f;        // 회전 바닥판 (티거는 링보다 꽤 낮게 매달려 천장까지 약 1.8m)
        float hullFloor = floorY - 0.3f;      // 차체 바닥
        float rx = Mathf.Clamp(tb.extents.x - 0.12f, 0.7f, 1.05f);
        float rzB = Mathf.Clamp(-tb.min.z - 0.12f, 0.7f, 1.3f);
        float rzF = Mathf.Clamp(tb.max.z - 0.5f, 0.6f, 1.0f);
        Vector2 cup = new Vector2(eyeL.x, eyeL.z);
        float cr = Mathf.Clamp(cupR - 0.04f, 0.22f, 0.3f);
        {
            // 뒤 벽: 바깥 모델 크기에는 포탑 뒤 수납함까지 들어 있어 안이 실제보다 30cm 가까이 깊었음 (1.30m).
            // 실제 티거처럼 방호틀 끝 바로 뒤에 벽이 오게, 전차장 큐폴라(뒤 왼쪽)가 벽 안에 들어가는 만큼만 남김
            float u = Mathf.Clamp(cup.x / rx, -0.9f, 0.9f);
            float needB = (Mathf.Max(0f, -cup.y) + cr + 0.06f) / Mathf.Sqrt(1f - u * u);
            rzB = Mathf.Min(rzB, Mathf.Max(1.0f, needB));
        }
        float eyeIn = rimY - 0.05f;
        _turret = turret; _eyeInY = eyeIn; _cupXZ = new Vector2(eyeL.x, eyeL.z);
        Vector3 T = gunPitch != null ? turret.InverseTransformPoint(gunPitch.position) : new Vector3(0f, roofIn - 0.45f, 0.4f);
        // 88mm는 포의 상하 축(포이)보다 포미가 한참 뒤에 있음: 포미 뒷면이 포탑 링 가운데 바로 앞에 오게 뒤로 뺌
        float B = Mathf.Clamp(T.z - 0.34f + 0.05f, 0.3f, 0.95f);
        _breechBack = B;
        _rx = rx; _rzF = rzF; _rzB = rzB; _ringYIn = ringY; _roofIn = roofIn;
        Debug.Log($"[TigerInterior] 포탑 안: 폭 ±{rx:0.00}m, 앞 {rzF:0.00} 뒤 {rzB:0.00}, 천장 {roofIn:0.00}, 링 {ringY:0.00}, 바닥판 {floorY:0.00}");

        Vector3 WallAt(float th, float scale = 1f)
        {
            float x = rx * Mathf.Sin(th), z = Mathf.Cos(th) * (Mathf.Cos(th) > 0f ? rzF : rzB);
            return new Vector3(x, 0f, Mathf.Min(z, rzF * 0.92f)) * scale;
        }
        bool InEllipse(float x, float z, float s)
        {
            float rz = z > 0f ? rzF : rzB;
            return (x * x) / (rx * rx * s * s) + (z * z) / (rz * rz * s * s) < 1f && z < rzF * 0.92f * s;
        }
        Vector3 OnWall(float deg, float y, float inset)
        {
            var p = WallAt(deg * Mathf.Deg2Rad);
            return p * (1f - inset / Mathf.Max(0.3f, p.magnitude)) + Vector3.up * y;
        }
        Quaternion Facing(float deg) => Quaternion.Euler(0f, deg, 0f);
        Vector3 Inward(Vector3 p) { var d = new Vector3(-p.x, 0f, -p.z); return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.back; }

        // 포탑 링: 원형 (차체 천장에 뚫린 구멍). 포탑이 어느 쪽을 보든 맞음
        float R = Mathf.Clamp(Mathf.Min(rx, rzB, rzF * 0.92f) * 0.97f, 0.6f, 0.95f);
        var b0 = new MB();   // 포탑과 함께 도는 것
        // 전차장 몸 자리: 큐폴라 가운데 반지름 0.26m, 자리 방석 위 ~ 눈높이
        b0.ko = true; b0.koName = "포탑"; b0.koXZ = cup; b0.koR = 0.26f; b0.koY0 = eyeIn - 0.85f; b0.koY1 = eyeIn + 0.03f;
        var bh = new MB();   // 차체에 고정된 것 (포탑 축 위치, 차체 방향 기준 좌표)
        const int WS = 72;

        // ── 포탑 벽·천장·링 기어
        for (int i = 0; i < WS; i++)
        {
            float t0 = i * Mathf.PI * 2f / WS, t1 = (i + 1) * Mathf.PI * 2f / WS;
            Vector3 p0 = WallAt(t0), p1 = WallAt(t1);
            b0.Quad(paint, p0 + Vector3.up * ringY, p1 + Vector3.up * ringY, p1 + Vector3.up * roofIn, p0 + Vector3.up * roofIn);
            // 포탑 벽 아래 턱 (벽에서 링까지 덮는 판)
            Vector3 r0 = new Vector3(Mathf.Sin(t0), 0f, Mathf.Cos(t0)) * R, r1 = new Vector3(Mathf.Sin(t1), 0f, Mathf.Cos(t1)) * R;
            b0.Quad(paint, p0 + Vector3.up * ringY, p1 + Vector3.up * ringY, r1 + Vector3.up * ringY, r0 + Vector3.up * ringY);
            // 링 기어 (차체에 고정): 원형 띠 + 톱니
            Vector3 q0 = r0 * 0.98f, q1 = r1 * 0.98f;
            bh.Quad(dark, q0 + Vector3.up * (ringY - 0.12f), q1 + Vector3.up * (ringY - 0.12f), q1 + Vector3.up * (ringY - 0.01f), q0 + Vector3.up * (ringY - 0.01f));
            Vector3 qm = (q0 + q1) * 0.5f;
            bh.Box(black, qm * 0.985f + Vector3.up * (ringY - 0.06f), new Vector3(0.025f, 0.09f, 0.03f), Quaternion.LookRotation(Inward(qm), Vector3.up));
            if (i % 2 == 0) b0.Cyl(steel, p0 * 0.985f + Vector3.up * (roofIn - 0.05f), Inward(p0), 0.012f, 0.02f, 6);   // 볼트 줄
        }
        const float cell = 0.04f;
        for (float x = -rx; x < rx; x += cell)
            for (float z = -rzB; z < rzF; z += cell)
            {
                float cx = x + cell * 0.5f, cz = z + cell * 0.5f;
                if (!InEllipse(cx, cz, 1f)) continue;
                Vector3 a = new Vector3(x, 0f, z), b = new Vector3(x + cell, 0f, z), c = new Vector3(x + cell, 0f, z + cell), d = new Vector3(x, 0f, z + cell);
                if (new Vector2(cx - cup.x, cz - cup.y).magnitude > cr + 0.01f)
                    b0.Quad(paint, a + Vector3.up * roofIn, b + Vector3.up * roofIn, c + Vector3.up * roofIn, d + Vector3.up * roofIn);
                if (new Vector2(cx, cz).magnitude < R * 0.82f)   // 회전 바닥판 (원형) (링보다 작게 매달림 → 가장자리 틈으로 차체가 보임)
                    b0.Quad(floorM, a + Vector3.up * floorY, b + Vector3.up * floorY, c + Vector3.up * floorY, d + Vector3.up * floorY);
            }
        b0.Box(paint, new Vector3(0f, roofIn - 0.025f, -0.2f), new Vector3(rx * 1.7f, 0.05f, 0.06f));      // 천장 보강대
        b0.Box(paint, new Vector3(0.25f, roofIn - 0.025f, 0f), new Vector3(0.06f, 0.05f, rzF + rzB * 0.6f));
        for (int i = 0; i < WS; i++)   // 바닥판 테두리
        {
            float t0 = i * Mathf.PI * 2f / WS, t1 = (i + 1) * Mathf.PI * 2f / WS;
            Vector3 p0 = new Vector3(Mathf.Sin(t0), 0f, Mathf.Cos(t0)) * R * 0.82f, p1 = new Vector3(Mathf.Sin(t1), 0f, Mathf.Cos(t1)) * R * 0.82f;
            b0.Quad(dark, p0 + Vector3.up * (floorY - 0.05f), p1 + Vector3.up * (floorY - 0.05f), p1 + Vector3.up * (floorY + 0.03f), p0 + Vector3.up * (floorY + 0.03f));
        }
        for (int k = 0; k < 6; k++)   // 바닥판 지지대
        {
            float th = (k * 60f + 30f) * Mathf.Deg2Rad;
            Vector3 rd = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
            b0.Bar(dark, rd * R * 0.97f + Vector3.up * ringY, rd * R * 0.82f + Vector3.up * floorY, 0.035f);
        }

        // ── 링 아래 차체 + 양옆 탄약고
        // 앞칸은 포탑 링 앞으로 넉넉히 (실제 티거 조종수·무전수는 포탑 바구니 앞에 앉음. 예전 R+0.5는 너무 짧아 좌석이 바구니 밑으로 들어갔음)
        float hx = R + 0.55f, hz0 = -R - 0.5f, hz1 = R + 0.9f, hTop = ringY - 0.12f;
        _hx = hx; _hz0 = hz0; _hz1 = hz1; _hFloor = hullFloor; _hTop = hTop;
        bh.Quad(steel, new Vector3(-hx, hullFloor, hz0), new Vector3(hx, hullFloor, hz0), new Vector3(hx, hTop, hz0), new Vector3(-hx, hTop, hz0));
        bh.Quad(steel, new Vector3(-hx, hullFloor, hz1), new Vector3(hx, hullFloor, hz1), new Vector3(hx, hTop, hz1), new Vector3(-hx, hTop, hz1));
        bh.Quad(steel, new Vector3(-hx, hullFloor, hz0), new Vector3(-hx, hullFloor, hz1), new Vector3(-hx, hTop, hz1), new Vector3(-hx, hTop, hz0));
        bh.Quad(steel, new Vector3(hx, hullFloor, hz0), new Vector3(hx, hullFloor, hz1), new Vector3(hx, hTop, hz1), new Vector3(hx, hTop, hz0));
        bh.Quad(floorM, new Vector3(-hx, hullFloor, hz0), new Vector3(hx, hullFloor, hz0), new Vector3(hx, hullFloor, hz1), new Vector3(-hx, hullFloor, hz1));
        for (float x = -hx; x < hx; x += 0.06f)
            for (float z = hz0; z < hz1; z += 0.06f)
                if (new Vector2(x + 0.03f, z + 0.03f).magnitude > R)
                    bh.Quad(steel, new Vector3(x, hTop, z), new Vector3(x + 0.06f, hTop, z), new Vector3(x + 0.06f, hTop, z + 0.06f), new Vector3(x, hTop, z + 0.06f));
        for (int s = -1; s <= 1; s += 2)
        {
            float bx0 = s * (R * 0.9f), bx1 = s * (hx - 0.04f);
            float binTop = hTop - 0.08f, binBot = hullFloor + 0.25f;
            for (float z = -0.55f; z <= 0.76f; z += 0.65f)   // 칸막이 (밝은 회색)
                bh.Box(paint, new Vector3((bx0 + bx1) * 0.5f, (binTop + binBot) * 0.5f, z), new Vector3(Mathf.Abs(bx1 - bx0), binTop - binBot, 0.015f));
            bh.Box(paint, new Vector3((bx0 + bx1) * 0.5f, binBot - 0.01f, 0.1f), new Vector3(Mathf.Abs(bx1 - bx0), 0.02f, 1.35f));
            int col = 0;
            float topRow = binBot + 0.06f; while (topRow + 0.105f < binTop - 0.05f) topRow += 0.105f;
            for (float x = Mathf.Min(bx0, bx1) + 0.07f; x < Mathf.Max(bx0, bx1) - 0.04f; x += 0.1f)
                _binPoints.Add(new Vector3(x, topRow, -0.5f + 0.45f));
            for (float y = binBot + 0.06f; y < binTop - 0.05f; y += 0.105f)
                for (float x = Mathf.Min(bx0, bx1) + 0.07f; x < Mathf.Max(bx0, bx1) - 0.04f; x += 0.1f)
                {
                    bool he = ((col++ + (s > 0 ? 1 : 0)) % 3) == 0;
                    const float z0 = -0.5f;
                    bh.Cyl(caseM, new Vector3(x, y, z0 + 0.285f), Vector3.forward, 0.046f, 0.57f, 10);         // 탄피
                    bh.Cyl(caseM, new Vector3(x, y, z0 - 0.005f), Vector3.forward, 0.05f, 0.012f, 10);         // 탄피 바닥 테
                    bh.Cyl(brass, new Vector3(x, y, z0 + 0.6f), Vector3.forward, 0.045f, 0.03f, 10);           // 탄대
                    bh.Cyl(he ? heM : apM, new Vector3(x, y, z0 + 0.73f), Vector3.forward, 0.044f, 0.24f, 10, 0.034f);
                    bh.Cyl(he ? dark : whiteM, new Vector3(x, y, z0 + 0.89f), Vector3.forward, 0.034f, 0.08f, 10, 0.01f);   // 고폭탄 신관은 쇠색, 철갑탄 탄두 끝은 흰색
                }
            bh.Bar(dark, new Vector3(bx0, binTop - 0.02f, 0.05f), new Vector3(bx1, binTop - 0.02f, 0.05f), 0.025f);   // 고정 막대
        }
        BuildHullDetail(bh, paint, steel, dark, black, leather, canvas, gasCan, red, hx, hz0, hz1, hullFloor, hTop, R);

        // ── 큐폴라: 링 + 관측창 구멍 + 잠망경 하우징 + 뚜껑 안쪽
        float winHalfH = 0.035f, winHalfDeg = 16.5f;
        float yWin0 = eyeIn - winHalfH, yWin1 = eyeIn + winHalfH, ringTop = rimY + 0.02f;
        const int CS = 84;
        Vector3 c0 = new Vector3(cup.x, 0f, cup.y);
        for (int i = 0; i < CS; i++)
        {
            float a0 = i * 360f / CS, a1 = (i + 1) * 360f / CS, mid = (a0 + a1) * 0.5f;
            Vector3 d0 = new Vector3(Mathf.Sin(a0 * Mathf.Deg2Rad), 0f, Mathf.Cos(a0 * Mathf.Deg2Rad)) * cr;
            Vector3 d1 = new Vector3(Mathf.Sin(a1 * Mathf.Deg2Rad), 0f, Mathf.Cos(a1 * Mathf.Deg2Rad)) * cr;
            bool window = false;
            for (int k = 0; k < 7; k++) if (Mathf.Abs(Mathf.DeltaAngle(mid, k * 360f / 7f)) < winHalfDeg) window = true;
            b0.Quad(paint, c0 + d0 + Vector3.up * roofIn, c0 + d1 + Vector3.up * roofIn, c0 + d1 + Vector3.up * yWin0, c0 + d0 + Vector3.up * yWin0);
            b0.Quad(paint, c0 + d0 + Vector3.up * yWin1, c0 + d1 + Vector3.up * yWin1, c0 + d1 + Vector3.up * ringTop, c0 + d0 + Vector3.up * ringTop);
            if (!window) b0.Quad(paint, c0 + d0 + Vector3.up * yWin0, c0 + d1 + Vector3.up * yWin0, c0 + d1 + Vector3.up * yWin1, c0 + d0 + Vector3.up * yWin1);
            b0.Tri(dark, c0 + Vector3.up * ringTop, c0 + d1 + Vector3.up * ringTop, c0 + d0 + Vector3.up * ringTop);
            b0.Quad(dark, c0 + d0 * 1.12f + Vector3.up * (roofIn - 0.03f), c0 + d1 * 1.12f + Vector3.up * (roofIn - 0.03f), c0 + d1 + Vector3.up * (roofIn - 0.03f), c0 + d0 + Vector3.up * (roofIn - 0.03f));
        }
        _cr = cr; _slits.Clear();
        for (int k = 0; k < 7; k++)
        {
            float az = k * 360f / 7f;
            Quaternion r = Quaternion.Euler(0f, az, 0f);
            Vector3 dir = r * Vector3.forward;
            Vector3 c = new Vector3(cup.x, eyeIn, cup.y) + dir * (cr - 0.035f);
            float w = 2f * cr * Mathf.Tan(winHalfDeg * Mathf.Deg2Rad);
            _slits.Add(new Slit { c = c - dir * 0.01f, r = r, w = w, h = winHalfH * 2f });
            b0.Box(dark, c + Vector3.up * (winHalfH + 0.025f), new Vector3(w + 0.05f, 0.05f, 0.08f), r);
            b0.Box(dark, c - Vector3.up * (winHalfH + 0.035f) - dir * 0.01f, new Vector3(w + 0.05f, 0.07f, 0.1f), r * Quaternion.Euler(-12f, 0f, 0f));
            b0.Box(dark, c + r * Vector3.right * (w * 0.5f + 0.015f), new Vector3(0.03f, winHalfH * 2f + 0.1f, 0.08f), r);
            b0.Box(dark, c - r * Vector3.right * (w * 0.5f + 0.015f), new Vector3(0.03f, winHalfH * 2f + 0.1f, 0.08f), r);
            b0.Cyl(steel, c - Vector3.up * (winHalfH + 0.075f) - dir * 0.03f, dir, 0.008f, 0.03f, 6);
        }
        // 뚜껑 안쪽 손잡이·스프링 실린더·잠금 고리: 예전엔 큐폴라 한가운데 눈높이 바로 위를 가로질러 1인칭 머리·몸을 뚫고 지나갔음
        // → 뚜껑 가장자리(뒤쪽 테두리)로 옮기고 뚜껑 면에 바짝 붙임
        float lidY = ringTop - 0.012f, edgeZ = cup.y - cr * 0.78f;
        b0.Bar(black, new Vector3(cup.x - 0.09f, lidY, edgeZ), new Vector3(cup.x + 0.09f, lidY, edgeZ + 0.01f), 0.014f);
        b0.Cyl(steel, new Vector3(cup.x - cr * 0.7f, lidY - 0.01f, cup.y + cr * 0.45f), new Vector3(-0.55f, 0f, 0.85f), 0.018f, 0.14f, 10);
        b0.Tube(black, new List<Vector3> { new Vector3(cup.x + cr * 0.55f, lidY, edgeZ + 0.06f), new Vector3(cup.x + cr * 0.6f, lidY - 0.02f, edgeZ + 0.05f), new Vector3(cup.x + cr * 0.72f, lidY - 0.02f, edgeZ + 0.12f), new Vector3(cup.x + cr * 0.76f, lidY, edgeZ + 0.16f) }, 0.007f);

        // ── 포수 자리 (포 왼쪽): 앉은 눈높이(엉덩이 위 약 0.78m)가 조준경 접안부에 오게
        float gx = T.x + SightX - 0.06f, gz = T.z - B + SightFwd - 0.555f - 0.3f;   // 조준경 접안부 바로 뒤
        // 전차장 자리(큐폴라 아래)와 겹치지 않게: 전차장 자리에서 0.65m 이상 앞으로
        {
            float dx = gx - cup.x, minD = 0.65f;
            if (Mathf.Abs(dx) < minD && gz < cup.y + Mathf.Sqrt(minD * minD - dx * dx))
                gz = cup.y + Mathf.Sqrt(minD * minD - dx * dx);
        }
        float seatY = Mathf.Clamp(T.y + 0.07f - 0.8f, floorY + 0.35f, floorY + 0.75f);
        _gunnerSeat = new Vector3(gx, seatY + 0.04f, gz);
        _roofIn = roofIn;
        // 핸들 둘 다 예전보다 30cm 앞으로 (포수 몸에서 너무 뒤·가까이 붙어 있었음). 포수 손은 이 위치를 따라감
        // 핸들은 포수 자리를 기준으로 (예전엔 포 기준이라 자리가 전차장 때문에 밀리면 핸들만 엉뚱한 데 떠 있었음):
        //  고저 핸들 = 오른손 앞, 조준경 바로 밑 크래들 옆에 붙음 / 선회 핸들 = 왼손 앞, 선회 기어함에 붙음
        _elevWheel = new Vector3(T.x + SightX - 0.03f, seatY + 0.42f, gz + 0.36f);
        // 선회 핸들: 몸 앞 왼쪽 무릎 위. 포탑 링(톱니)과 겹치지 않게 링 안쪽으로 (예전엔 링 높이·링 반지름에 걸쳐 톱니에 파묻혔음)
        _travWheel = new Vector3(gx - 0.1f, seatY + 0.22f, gz + 0.3f);
        {
            Vector2 h2 = new Vector2(_travWheel.x, _travWheel.z);
            float maxR = R - 0.2f;
            if (h2.magnitude > maxR) { h2 = h2.normalized * maxR; _travWheel.x = h2.x; _travWheel.z = h2.y; }
            _travWheel.y = Mathf.Min(_travWheel.y, ringY - 0.15f);
        }
        Debug.Log($"[TigerInterior] 포수 자리 ({gx:0.00}, {seatY:0.00}, {gz:0.00}), 고저 핸들 {_elevWheel:F2}, 선회 핸들 {_travWheel:F2}, 조준경 접안부 z {T.z - B + SightFwd - 0.555f:0.00}");
        _loaderStand = new Vector3(T.x + 0.6f, floorY, T.z - 0.34f - B - 0.35f);   // 방호틀 오른쪽 바깥, 포미 뒷면 조금 뒤
        _floorY = floorY;
        _shellCase = caseM; _shellHead = heM; _shellTip = dark; _shellHeadAP = apM; _shellTipAP = whiteM;
        b0.Box(leather, new Vector3(gx, seatY, gz), new Vector3(0.3f, 0.08f, 0.3f));
        b0.Box(leather, new Vector3(gx, seatY + 0.3f, gz - 0.18f), new Vector3(0.3f, 0.34f, 0.06f), Quaternion.Euler(-8f, 0f, 0f));
        b0.Bar(dark, new Vector3(gx, floorY, gz), new Vector3(gx, seatY - 0.04f, gz), 0.045f);
        b0.Box(dark, new Vector3(gx, floorY + 0.01f, gz), new Vector3(0.22f, 0.02f, 0.22f));
        b0.Wheel(black, dark, _elevWheel, Vector3.right, 0.13f);
        {
            // 고저 핸들 받침: 예전엔 핸들만 공중에 떠 있었음 (포수가 앉아 있으면 몸에 가려 안 보였는데, 대신 장전하러 자리를 뜨면 드러남)
            // 핸들 축 → 직각 기어 상자 → 앞으로 뻗은 구동축 → 포이(trunnion) 왼쪽의 고저 기어함 → 포 받침대에 고정
            Vector3 ew = _elevWheel;
            Vector3 elbow = ew + new Vector3(0.075f, 0f, 0f);
            // 구동축은 조준경 밑 고저 기어함(포 모형 쪽, 포이 옆)으로 올라감
            Vector3 mount = new Vector3(T.x + SightX, T.y - 0.07f, T.z - 0.1f);
            Vector3 gear = new Vector3(elbow.x, elbow.y, Mathf.Max(elbow.z + 0.12f, mount.z - 0.12f));
            b0.Cyl(dark, ew + new Vector3(0.04f, 0f, 0f), Vector3.right, 0.016f, 0.08f, 8);
            b0.Box(steel, elbow, new Vector3(0.07f, 0.09f, 0.09f));
            b0.Bar(dark, elbow, gear, 0.026f);
            b0.Box(steel, gear, new Vector3(0.1f, 0.12f, 0.12f));
            b0.Bar(dark, gear, mount, 0.026f);                                   // 기어함 → 조준경 밑 받침
            b0.Box(steel, mount, new Vector3(0.09f, 0.06f, 0.09f));
        }
        b0.Wheel(black, dark, _travWheel, new Vector3(0.15f, 0.5f, -1f), 0.11f);   // 손잡이가 포수 쪽
        b0.Box(steel, _travWheel + new Vector3(0f, -0.07f, 0.23f), new Vector3(0.14f, 0.24f, 0.3f));
        b0.Box(steel, _travWheel + new Vector3(0f, -0.07f, 0.43f), new Vector3(0.1f, 0.1f, 0.12f));
        b0.Box(dark, new Vector3(gx + 0.05f, floorY + 0.06f, gz + 0.42f), new Vector3(0.26f, 0.1f, 0.2f), Quaternion.Euler(-15f, 0f, 0f));
        b0.Tube(black, new List<Vector3> { _travWheel + new Vector3(0f, -0.19f, 0.23f), new Vector3(_travWheel.x, floorY + 0.25f, _travWheel.z + 0.28f), new Vector3(gx + 0.05f, floorY + 0.1f, gz + 0.32f) }, 0.012f);

        // ── 전차장 자리 + 인터콤
        b0.Box(leather, new Vector3(cup.x, eyeIn - 0.95f, cup.y + 0.02f), new Vector3(0.34f, 0.08f, 0.3f));
        b0.Box(leather, new Vector3(cup.x, eyeIn - 0.68f, cup.y - 0.2f), new Vector3(0.32f, 0.3f, 0.06f));
        b0.Bar(dark, new Vector3(cup.x, floorY, cup.y), new Vector3(cup.x, eyeIn - 0.99f, cup.y), 0.045f);
        float icomDeg = Mathf.Atan2(cup.x, cup.y) * Mathf.Rad2Deg + 35f;
        Vector3 icom = OnWall(icomDeg, roofIn - 0.35f, 0.07f);
        b0.Box(dark, icom, new Vector3(0.16f, 0.2f, 0.09f), Facing(icomDeg));
        b0.Cyl(black, icom + Vector3.up * 0.05f, Inward(icom), 0.018f, 0.12f, 8);
        {
            // 헤드셋 줄: 예전엔 인터콤 상자에서 큐폴라 아래(전차장 몸통 자리)로 뻗어 1인칭 몸을 뚫고 지나갔음 → 벽에 붙여 내려 고리에 감아 둠
            var cord = new List<Vector3> { icom - Vector3.up * 0.1f };
            for (int i = 1; i <= 6; i++)
                cord.Add(OnWall(icomDeg + Mathf.Sin(i * 1.7f) * 3f, roofIn - 0.45f - i * 0.05f, 0.04f));
            b0.Tube(black, cord, 0.006f);
            Vector3 hook = OnWall(icomDeg, roofIn - 0.78f, 0.03f);
            b0.Bar(dark, hook, hook + Inward(hook) * 0.04f + Vector3.up * 0.02f, 0.006f);
            b0.Box(black, OnWall(icomDeg + 4f, roofIn - 0.8f, 0.035f), new Vector3(0.025f, 0.05f, 0.025f), Facing(icomDeg));   // 플러그
        }

        // ── 장전수 쪽: 접이식 자리, MG 탄띠 주머니 칸
        b0.Box(leather, new Vector3(R * 0.72f, ringY - 0.05f, -0.1f), new Vector3(0.28f, 0.05f, 0.24f), Quaternion.Euler(0f, 0f, -70f));   // 장전수 접이식 자리 (벽에 접어 둠)
        b0.Bar(dark, new Vector3(R * 0.78f, ringY - 0.2f, -0.1f), new Vector3(R * 0.78f, ringY + 0.1f, -0.1f), 0.03f);
        for (int i = 0; i < 5; i++)
        {
            float deg = 60f + i * 13f;
            Vector3 p = OnWall(deg, roofIn - 0.42f, 0.08f);
            b0.Box(canvas, p, new Vector3(0.14f, 0.16f, 0.12f), Facing(deg));
            b0.Box(dark, p + Vector3.up * 0.09f, new Vector3(0.15f, 0.015f, 0.13f), Facing(deg));
        }
        b0.Bar(dark, OnWall(55f, roofIn - 0.33f, 0.02f), OnWall(118f, roofIn - 0.33f, 0.02f), 0.015f);

        // ── 벽 장비
        foreach (float deg in new[] { -95f, 95f })   // 권총 사격구 마개 + 사슬
        {
            Vector3 p = OnWall(deg, roofIn - 0.62f, 0.03f);
            b0.Cyl(steel, p, Inward(p), 0.09f, 0.06f, 16);
            b0.Cyl(black, p + Inward(p) * 0.04f, Inward(p), 0.03f, 0.04f, 10);
            b0.Tube(dark, new List<Vector3> { p + Vector3.down * 0.09f, p + Vector3.down * 0.16f + Inward(p) * 0.03f, p + Vector3.down * 0.2f }, 0.004f, 4);
        }
        {   // 소화기
            Vector3 p = OnWall(150f, ringY + 0.3f, 0.1f);
            b0.Cyl(red, p, Vector3.up, 0.065f, 0.45f, 14);
            b0.Cyl(black, p + Vector3.up * 0.26f, Vector3.up, 0.03f, 0.08f, 10);
            b0.Cyl(dark, p + Vector3.up * 0.12f, Vector3.up, 0.07f, 0.025f, 14);
            b0.Cyl(dark, p - Vector3.up * 0.12f, Vector3.up, 0.07f, 0.025f, 14);
        }
        for (int i = 0; i < 3; i++)   // 방독면 통
        {
            Vector3 p = OnWall(-165f + i * 12f, roofIn - 0.33f, 0.08f);
            b0.Cyl(gasCan, p, Vector3.up, 0.055f, 0.27f, 12);
            for (int r = -1; r <= 1; r++) b0.Cyl(dark, p + Vector3.up * (r * 0.07f), Vector3.up, 0.058f, 0.012f, 12);
        }
        {   // MP40 + 탄창 주머니
            Vector3 p = OnWall(-65f, roofIn - 0.45f, 0.07f);
            Quaternion f = Facing(-65f + 90f);
            b0.Box(black, p, new Vector3(0.05f, 0.08f, 0.32f), f);
            b0.Cyl(black, p + f * Vector3.forward * 0.26f, f * Vector3.forward, 0.012f, 0.22f, 8);
            b0.Box(black, p + f * new Vector3(0f, -0.1f, 0.04f), new Vector3(0.03f, 0.16f, 0.035f), f);
            b0.Box(canvas, OnWall(-45f, roofIn - 0.5f, 0.06f), new Vector3(0.1f, 0.24f, 0.18f), Facing(-45f));
            b0.Box(canvas, OnWall(-36f, roofIn - 0.5f, 0.06f), new Vector3(0.1f, 0.24f, 0.18f), Facing(-36f));
        }
        {   // MG34 탄띠 자루 걸이 (오른쪽 벽 아래, 난간 밑) + 예비 총열 통 2개
            for (int i = 0; i < 4; i++)
            {
                float deg = 72f + i * 10f;
                Vector3 p = OnWall(deg, ringY + 0.28f, 0.07f);
                b0.Box(canvas, p, new Vector3(0.11f, 0.16f, 0.1f), Facing(deg));
                b0.Box(dark, p + Vector3.up * 0.09f, new Vector3(0.12f, 0.015f, 0.105f), Facing(deg));      // 뚜껑 띠
                b0.Box(dark, OnWall(deg, ringY + 0.39f, 0.02f), new Vector3(0.03f, 0.03f, 0.04f), Facing(deg));   // 걸이 고리
            }
            for (int j = 0; j < 2; j++)
            {
                Vector3 a = OnWall(103f, ringY + 0.5f + j * 0.07f, 0.06f), b = OnWall(122f, ringY + 0.5f + j * 0.07f, 0.06f);
                b0.Bar(dark, a, b, 0.028f);                                                               // 총열 통 (Laufschützer)
                b0.Cyl(black, a, (a - b).normalized, 0.032f, 0.02f, 10);
                b0.Cyl(black, b, (b - a).normalized, 0.032f, 0.02f, 10);
            }
        }
        {   // 구급함
            Vector3 p = OnWall(125f, roofIn - 0.4f, 0.06f);
            b0.Box(paint, p, new Vector3(0.26f, 0.17f, 0.1f), Facing(125f));
            b0.Box(red, p + Inward(p) * 0.051f, new Vector3(0.07f, 0.022f, 0.004f), Facing(125f));
            b0.Box(red, p + Inward(p) * 0.051f, new Vector3(0.022f, 0.07f, 0.004f), Facing(125f));
        }
        // 배전함 + 케이블
        Vector3 jb = OnWall(-130f, roofIn - 0.25f, 0.06f);
        b0.Box(dark, jb, new Vector3(0.2f, 0.16f, 0.08f), Facing(-130f));
        b0.Box(black, jb + Vector3.up * 0.09f, new Vector3(0.06f, 0.03f, 0.04f), Facing(-130f));
        // 실내등: 큐폴라 반대편 천장 (큐폴라 가까이 두면 고개를 숙일 때 눈앞에 하얗게 번쩍였음)
        Vector2 awayDir = cup.sqrMagnitude > 0.01f ? -cup.normalized : new Vector2(0.6f, 0.8f);
        Vector3 lamp = new Vector3(awayDir.x * rx * 0.55f, roofIn - 0.04f, awayDir.y * Mathf.Min(rzF, rzB) * 0.55f);
        b0.Tube(black, new List<Vector3> { jb + Vector3.up * 0.08f, jb + Vector3.up * 0.2f, new Vector3(jb.x * 0.7f, roofIn - 0.02f, jb.z * 0.7f), new Vector3(lamp.x - 0.1f, roofIn - 0.02f, lamp.z - 0.05f), lamp }, 0.008f);
        b0.Tube(black, new List<Vector3> { jb - Vector3.up * 0.08f, jb - Vector3.up * 0.25f, OnWall(-150f, ringY + 0.05f, 0.04f), OnWall(-180f, ringY + 0.05f, 0.04f) }, 0.009f);
        {
            // 배전함 → 인터콤: 천장 가운데(큐폴라 아래)를 가로지르지 않고 벽 위쪽 둘레를 따라 클립으로 고정
            float d = Mathf.DeltaAngle(-130f, icomDeg);
            var run = new List<Vector3> { jb + new Vector3(0f, 0.08f, 0f), OnWall(-130f, roofIn - 0.1f, 0.03f) };
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(d) / 12f));
            for (int i = 1; i <= n; i++)
            {
                Vector3 q = OnWall(-130f + d * i / n, roofIn - 0.1f, 0.03f);
                run.Add(q);
                if (i < n) b0.Box(dark, q, new Vector3(0.03f, 0.03f, 0.03f), Facing(-130f + d * i / n));   // 클립
            }
            run.Add(icom + Vector3.up * 0.1f);
            b0.Tube(black, run, 0.007f);
        }
        // 실내등 (철망) + 환풍기
        b0.Cyl(bulb, lamp + Vector3.down * 0.02f, Vector3.up, 0.022f, 0.035f, 10);
        b0.Cyl(dark, lamp + Vector3.up * 0.01f, Vector3.up, 0.06f, 0.02f, 12);
        for (int i = 0; i < 4; i++) { float a = i * Mathf.PI / 2f; b0.Bar(dark, lamp + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.05f, lamp + Vector3.down * 0.06f, 0.006f); }
        Vector3 fan = new Vector3(rx * 0.35f, roofIn - 0.05f, rzF * 0.3f);
        b0.Cyl(steel, fan, Vector3.up, 0.12f, 0.1f, 18);
        for (int i = 0; i < 3; i++) b0.Cyl(dark, fan + Vector3.down * (0.04f + i * 0.012f), Vector3.up, 0.12f - i * 0.035f, 0.008f, 18, -1f, false);
        b0.Bar(dark, fan + new Vector3(-0.12f, -0.055f, 0f), fan + new Vector3(0.12f, -0.055f, 0f), 0.01f);
        b0.Bar(dark, fan + new Vector3(0f, -0.055f, -0.12f), fan + new Vector3(0f, -0.055f, 0.12f), 0.01f);
        // 포방패 안쪽 판
        b0.Box(dark, new Vector3(T.x, T.y, rzF * 0.92f - 0.06f), new Vector3(0.9f, 0.7f, 0.1f));
        for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4f; b0.Cyl(steel, new Vector3(T.x + Mathf.Cos(a) * 0.38f, T.y + Mathf.Sin(a) * 0.28f, rzF * 0.92f - 0.115f), Vector3.forward, 0.018f, 0.02f, 6); }

        // ── 포탑 안 세부 (실물 단면도 참고) ──
        Material hyd = Mat("int_steel", new Color(0.36f, 0.4f, 0.3f), 0.3f, 0.4f);   // 짙은 올리브 (유압 장치)
        // 환풍기에서 오른쪽 벽으로 이어지는 흰 주름 호스 (포연 배출), 쇠띠로 천장에 고정
        {
            var hose = new List<Vector3>
            {
                fan + new Vector3(0.13f, -0.04f, 0f),
                Vector3.Lerp(fan, OnWall(72f, roofIn - 0.05f, 0.1f), 0.5f) + Vector3.down * 0.02f,
                OnWall(72f, roofIn - 0.05f, 0.1f),
                OnWall(88f, roofIn - 0.06f, 0.08f),
                OnWall(100f, roofIn - 0.08f, 0.08f),
                OnWall(100f, roofIn - 0.2f, 0.08f),
            };
            b0.Tube(whiteM, hose, 0.03f, 10);
            for (int i = 0; i + 1 < hose.Count; i++)
            {
                Vector3 d = hose[i + 1] - hose[i]; float len = d.magnitude; if (len < 0.04f) continue;
                int nr = Mathf.Max(1, Mathf.RoundToInt(len / 0.05f));
                for (int k = 1; k < nr; k++) b0.Cyl(whiteM, Vector3.Lerp(hose[i], hose[i + 1], k / (float)nr), d, 0.034f, 0.012f, 10);   // 주름
            }
            for (int i = 1; i < hose.Count - 1; i++)
            {
                b0.Cyl(dark, hose[i], hose[i + 1] - hose[i - 1], 0.037f, 0.018f, 10);                         // 고정 쇠띠
                b0.Bar(dark, hose[i] + Vector3.up * 0.03f, new Vector3(hose[i].x, roofIn, hose[i].z), 0.012f);   // 천장 걸이
            }
            Vector3 end = hose[hose.Count - 1];
            b0.Cyl(dark, end + Vector3.down * 0.03f, Vector3.up, 0.038f, 0.05f, 10, 0.045f);                 // 끝 깔때기
        }
        // 천장-벽 이음 리벳 줄 (포 정면 쪽은 포방패라 빼고)
        for (int deg = -180; deg < 180; deg += 12)
        {
            if (Mathf.Abs(deg) < 40) continue;
            Vector3 p = OnWall(deg, roofIn - 0.015f, 0.012f);
            b0.Cyl(steel, p, Inward(p), 0.011f, 0.01f, 6);
        }
        // 포탑 벽 보강 띠 + 전선 고정 클립 (오른쪽 앞 벽, 장전수 쪽)
        b0.Bar(paint, OnWall(42f, ringY + 0.12f, 0.02f), OnWall(95f, ringY + 0.12f, 0.02f), 0.02f);
        for (int deg = 46; deg <= 92; deg += 9)
        {
            Vector3 p = OnWall(deg, ringY + 0.12f, 0.035f);
            b0.Box(dark, p, new Vector3(0.035f, 0.04f, 0.02f), Facing(deg));
        }
        {
            var cab = new List<Vector3>();
            for (int deg = 44; deg <= 94; deg += 5) cab.Add(OnWall(deg, ringY + 0.14f, 0.04f));
            b0.Tube(black, cab, 0.008f);
        }
        // 유압 선회 장치 (포탑 바구니 바닥 가운데, 포 바로 아래): 엔진 축 → 유압 펌프 → 선회 모터
        {
            Vector3 u0 = new Vector3(Mathf.Clamp(T.x + 0.08f, -0.25f, 0.25f), floorY, 0.08f);
            b0.Box(dark, u0 + Vector3.up * 0.015f, new Vector3(0.46f, 0.03f, 0.4f));                       // 받침판
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                b0.Cyl(steel, u0 + new Vector3(sx * 0.2f, 0.035f, sz * 0.17f), Vector3.up, 0.013f, 0.015f, 6);   // 받침 볼트
            b0.Box(hyd, u0 + Vector3.up * 0.16f, new Vector3(0.34f, 0.26f, 0.28f));                          // 펌프 몸체
            b0.Box(hyd, u0 + new Vector3(0f, 0.3f, 0f), new Vector3(0.28f, 0.03f, 0.22f));                     // 위 뚜껑
            for (int i = 0; i < 4; i++) b0.Box(hyd, u0 + new Vector3(-0.172f, 0.08f + i * 0.05f, 0f), new Vector3(0.012f, 0.02f, 0.22f));   // 냉각 핀
            b0.Cyl(hyd, u0 + new Vector3(0.24f, 0.15f, 0f), Vector3.right, 0.1f, 0.16f, 16);                  // 선회 모터
            b0.Cyl(dark, u0 + new Vector3(0.33f, 0.15f, 0f), Vector3.right, 0.06f, 0.03f, 12);                 // 모터 끝 덮개
            b0.Cyl(hyd, u0 + new Vector3(-0.05f, 0.4f, 0.06f), Vector3.up, 0.07f, 0.17f, 14);                  // 작동유 통
            b0.Cyl(dark, u0 + new Vector3(-0.05f, 0.495f, 0.06f), Vector3.up, 0.03f, 0.025f, 8);               // 주입구 마개
            b0.Cyl(black, u0 + new Vector3(0f, -0.14f, 0f), Vector3.up, 0.04f, 0.26f, 10);                     // 차체 쪽 구동축 (바닥 아래로)
            b0.Cyl(dark, u0 + new Vector3(0.1f, 0.2f, -0.145f), Vector3.forward, 0.035f, 0.02f, 10);           // 압력계
            b0.Cyl(whiteM, u0 + new Vector3(0.1f, 0.2f, -0.157f), Vector3.forward, 0.028f, 0.004f, 10);
            // 포수 발판(선회 페달)으로 가는 유압관 2가닥
            Vector3 ped = new Vector3(gx + 0.05f, floorY + 0.06f, gz + 0.42f);
            for (int k = 0; k < 2; k++)
            {
                float o = (k - 0.5f) * 0.05f;
                Vector3 a = u0 + new Vector3(-0.17f, 0.06f + o, -0.06f + o);
                b0.Tube(black, new List<Vector3> { a, a + new Vector3(-0.08f, -0.04f, 0f), new Vector3(Mathf.Lerp(a.x, ped.x, 0.6f), floorY + 0.025f, Mathf.Lerp(a.z, ped.z, 0.5f) + o), ped + new Vector3(0.12f, -0.03f, o) }, 0.01f);
            }
        }

        _root = Emit(b0, turret, "TigerInterior_Turret");
        BuildVisionGlass();
        Transform hullParent = hull != null ? hull : turret.parent;
        if (hullParent != null)
        {
            var anchor = new GameObject("TigerInterior_HullAnchor").transform;
            anchor.SetParent(hullParent, false);
            anchor.position = turret.position;
            anchor.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(hullParent.forward, turret.up), turret.up);
            _hullRoot = anchor;
            _hullMesh = Emit(bh, anchor, "TigerInterior_Hull");
            // 차체 쪽 조명 (탄약고가 아주 어둡지 않게)
            AddLight(anchor, new Vector3(0f, ringY - 0.3f, 0f), LightType.Point, new Color(0.85f, 0.88f, 0.95f), 0.22f, 2.0f, Quaternion.identity);   // 차체 쪽은 아주 어둡게 (링 틈으로 새어 든 빛 정도)
        }

        // 조명: 실내등(따뜻), 관측창으로 드는 빛(차가움), 아주 약한 전체 채움
        // 실제 티거 안: 해치를 닫으면 빛은 거의 관측창으로만 듦. 아이보리 도색이 그 빛을 되비춰 겨우 보이는 정도.
        //  - 주 광원 = 관측창으로 드는 차가운 낮빛 (큐폴라 둘레 + 아래로 퍼지는 빛) → 위는 밝고 바닥·차체 탄약고는 어두움
        //  - 실내등은 은은하게만 (전투 중엔 어둡게 둠)
        AddLight(_root, lamp + Vector3.down * 0.08f, LightType.Point, new Color(1f, 0.8f, 0.52f), 0.35f, 2.4f, Quaternion.identity);
        AddLight(_root, new Vector3(cup.x, eyeIn + 0.02f, cup.y), LightType.Point, new Color(0.78f, 0.86f, 1f), 1.1f, 1.8f, Quaternion.identity);
        AddLight(_root, new Vector3(cup.x, eyeIn + 0.05f, cup.y), LightType.Spot, new Color(0.8f, 0.87f, 1f), 1.6f, 3.6f, Quaternion.Euler(90f, 0f, 0f));
        AddLight(_root, new Vector3(0f, roofIn, 0f), LightType.Directional, new Color(0.7f, 0.75f, 0.8f), 0.07f, 10f, Quaternion.Euler(70f, 30f, 0f));

        // ── 포와 함께 움직이는 것 (포의 상하 축 기준, +z = 포구 쪽)
        if (gunPitch != null)
        {
            // 포미 쪽 부품은 모두 B만큼 뒤로 (z - B). 포신 뿌리·주퇴기 통은 그만큼 길어짐
            float z0 = -B;
            var g = new MB();    // 크래들·방호틀·조준경·MG 등 (포와 함께 오르내리기만 함)
            g.ko = true; g.koName = "포"; g.koOffset = T; g.koXZ = cup; g.koR = 0.26f; g.koY0 = eyeIn - 0.85f; g.koY1 = eyeIn + 0.03f;
            var rc = new MB();   // 쏘면 뒤로 밀리는 것: 포미 고리·약실·개폐 크랭크·포신 뿌리 (+ 폐쇄기)
            rc.Box(steel, new Vector3(0f, 0f, z0 - 0.12f), new Vector3(0.46f, 0.44f, 0.34f));               // 포미 고리
            rc.Cyl(black, new Vector3(0f, 0f, z0 - 0.286f), Vector3.forward, 0.06f, 0.012f, 16);            // 약실 입구 (포신 축, 폐쇄기가 내려가면 보임)
            rc.Cyl(steel, new Vector3(0f, 0f, z0 - 0.29f), Vector3.forward, 0.075f, 0.006f, 16, -1f, false); // 약실 입구 테
            rc.Cyl(steel, new Vector3(0.25f, 0.05f, z0 - 0.22f), Vector3.right, 0.05f, 0.06f, 12);          // 개폐 크랭크
            rc.Bar(steel, new Vector3(0.28f, 0.05f, z0 - 0.22f), new Vector3(0.3f, -0.1f, z0 - 0.36f), 0.03f);
            rc.Cyl(black, new Vector3(0.3f, -0.1f, z0 - 0.38f), Vector3.right, 0.02f, 0.08f, 8);
            rc.Box(steel, new Vector3(0f, 0.24f, z0 - 0.38f), new Vector3(0.36f, 0.08f, 0.06f));            // 주퇴기 막대 연결판
            rc.Bar(steel, new Vector3(0.11f, 0.24f, z0 - 0.38f), new Vector3(0.11f, 0.24f, z0 + 0.2f), 0.03f);
            rc.Bar(steel, new Vector3(-0.11f, 0.24f, z0 - 0.38f), new Vector3(-0.11f, 0.24f, z0 + 0.2f), 0.03f);
            float barrel0 = z0 + 0.05f, barrel1 = 0.75f;
            rc.Cyl(steel, new Vector3(0f, 0f, (barrel0 + barrel1) * 0.5f), Vector3.forward, 0.14f, barrel1 - barrel0, 18);   // 포신 뿌리 (포미 ~ 포방패)
            rc.Cyl(steel, new Vector3(0f, 0f, z0 + 0.1f), Vector3.forward, 0.17f, 0.08f, 18);               // 포미 앞 고리
            g.Box(steel, new Vector3(0.2f, -0.06f, (z0 + 0.1f + 0.75f) * 0.5f), new Vector3(0.03f, 0.26f, 0.65f - z0));   // 크래들 옆판
            g.Box(steel, new Vector3(-0.2f, -0.06f, (z0 + 0.1f + 0.75f) * 0.5f), new Vector3(0.03f, 0.26f, 0.65f - z0));
            float cyl0 = z0 - 0.35f, cyl1 = 0.7f;
            g.Cyl(dark, new Vector3(0.11f, 0.24f, (cyl0 + 0.2f + cyl1) * 0.5f), Vector3.forward, 0.065f, cyl1 - cyl0 - 0.2f, 14);    // 주퇴기
            g.Cyl(dark, new Vector3(-0.11f, 0.24f, (cyl0 + 0.2f + cyl1) * 0.5f), Vector3.forward, 0.065f, cyl1 - cyl0 - 0.2f, 14);   // 복좌기
            for (int i = 0; i < 9; i++)   // 고저 섹터 기어 (포이 아래)
            {
                float a = (-22f + i * 5f) * Mathf.Deg2Rad;
                g.Box(dark, new Vector3(-0.23f, -0.34f * Mathf.Cos(a), -0.34f * Mathf.Sin(a) + 0.05f), new Vector3(0.03f, 0.04f, 0.035f), Quaternion.Euler(-a * Mathf.Rad2Deg, 0f, 0f));
            }
            float gy = -0.1f;   // 주퇴 방호틀 + 포수 쪽 방호판 + 탄피 자루 (포미 뒤로)
            // 방호틀·탄피 자루: 실제 티거처럼 포미 뒤에서 포탑 뒤 벽 가까이까지 길게
            // 전차장 자리(큐폴라 아래)를 지나는 뒷부분은 전차장 좌석 높이 아래로 꺾어 내려 1인칭 몸을 가로지르지 않게
            float side = Mathf.Abs(cup.x - T.x) - 0.26f - 0.04f;              // 포 축에서 전차장 몸 가장자리까지
            float gw = Mathf.Clamp(side, 0.24f, 0.32f);                        // 방호틀 반폭
            // 뒤끝 한계: 포탑 뒤 벽은 둥근 타원(옆 rx, 뒤 rzB)이라 가운데보다 양옆 모서리 쪽 벽이 훨씬 앞에 있음 → 방호틀 네 모서리가 벽에 닿지 않게.
            // 링 높이보다 아래로 내려간 부분은 더 좁은 바스켓(링 안쪽)이 한계
            float RearLimit(float xTur, float yTur, float margin = 0.045f)
            {
                if (yTur >= ringY - 0.02f)
                {
                    float u = Mathf.Clamp01(Mathf.Abs(xTur) / rx);
                    return -rzB * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u)) + margin;
                }
                float rc = R * 0.86f;
                return -Mathf.Sqrt(Mathf.Max(0f, rc * rc - xTur * xTur)) + margin;
            }
            float yLow = (eyeIn - 0.9f) - T.y;                                  // 전차장 몸 자리 아래 (포 좌표)
            float zBend = (cup.y + 0.52f) - T.z;                                // 전차장 몸 자리 앞 가장자리보다 조금 앞 (꺾여 내려가는 동안 몸 자리에 안 걸리게, 포 좌표)
            float GuardLen(float yRearLocal)
            {
                // 틀 네 모서리만 벽까지 (자루는 아래 바구니 벽에 맞춰 따로 짧게 줄임)
                float lim = Mathf.Max(RearLimit(T.x - gw, T.y + yRearLocal), RearLimit(T.x + gw, T.y + yRearLocal));
                return Mathf.Clamp((T.z + z0) - lim, 0.6f, 2.0f);
            }
            float gL = GuardLen(gy);
            bool dip = side < gw + 0.02f && yLow < gy && zBend > (z0 - gL) + 0.1f && zBend < z0 - 0.35f;
            if (dip) { gL = GuardLen(yLow); dip = zBend > (z0 - gL) + 0.1f; if (!dip) gL = GuardLen(gy); }
            float zEnd = z0 - gL;
            float yRear = dip ? yLow : gy;
            var railL = new List<Vector3>();
            var railR = new List<Vector3>();
            foreach (float s in new[] { 1f, -1f })
            {
                var r = s > 0f ? railR : railL;
                r.Add(new Vector3(s * (gw - 0.02f), gy, z0 - 0.3f));
                if (dip) { r.Add(new Vector3(s * gw, gy, zBend)); r.Add(new Vector3(s * gw, yLow, zBend - 0.18f)); }
                r.Add(new Vector3(s * gw, yRear, zEnd));
            }
            var frame = new List<Vector3>(railR);
            for (int k = railL.Count - 1; k >= 0; k--) frame.Add(railL[k]);
            g.Tube(paint, frame, 0.018f, 8);
            // 뒤끝 아래로 내린 다리·받침판: 아래쪽이 링 밑(좁은 바구니)으로 내려가 벽에 닿으면 짧게
            float drop = 0.2f;
            while (drop > 0.08f && zEnd + 0.05f < BagLimit(gw, yRear - drop)) drop -= 0.02f;
            g.Bar(paint, new Vector3(gw, yRear, zEnd), new Vector3(gw, yRear - drop, zEnd + 0.05f), 0.03f);
            g.Bar(paint, new Vector3(-gw, yRear, zEnd), new Vector3(-gw, yRear - drop, zEnd + 0.05f), 0.03f);
            g.Bar(paint, new Vector3(gw - 0.02f, gy, z0 - 0.3f), new Vector3(0.22f, gy + 0.05f, z0 + 0.05f), 0.025f);   // 방호틀을 크래들에 거는 팔
            g.Bar(paint, new Vector3(-gw + 0.02f, gy, z0 - 0.3f), new Vector3(-0.22f, gy + 0.05f, z0 + 0.05f), 0.025f);
            // 포수 쪽 방호판 (앞쪽 절반)
            // 전차장·포수 쪽 가림막: 튀어나온 탄피가 전차장 쪽으로 튀지 않게 레일을 따라 높게 세운 철판 (실물은 위 가장자리를 말아 둠).
            // 전차장 자리 아래로 꺾여 내려간 뒷부분은 몸 자리에 걸리지 않게 낮게
            {
                float sc = cup.x < T.x ? -1f : 1f;
                var shieldRail = sc < 0f ? railL : railR;
                float koBottom = (eyeIn - 0.85f) - T.y;   // 전차장 몸 자리 바닥 (포 좌표)
                for (int k = 0; k + 1 < shieldRail.Count; k++)
                {
                    Vector3 a = shieldRail[k], b = shieldRail[k + 1];
                    Vector3 d = b - a; float len = d.magnitude; if (len < 0.05f) continue;
                    bool lowSeg = dip && k >= 1;
                    float rise = lowSeg ? Mathf.Clamp(koBottom - Mathf.Max(a.y, b.y) - 0.03f, 0.02f, 0.25f) : 0.26f;
                    var rot = Quaternion.LookRotation(d / len, Vector3.up);
                    Vector3 mid = (a + b) * 0.5f + new Vector3(sc * 0.012f, (rise - 0.13f) * 0.5f, 0f);
                    g.Box(paint, mid, new Vector3(0.012f, rise + 0.13f, len + 0.015f), rot);
                    Vector3 up = Vector3.up * rise + new Vector3(sc * 0.012f, 0f, 0f);
                    g.Bar(paint, a + up, b + up, 0.022f);                                                      // 말아 올린 위 가장자리
                    if (rise > 0.15f)                                                                          // 세로 보강대
                        for (float f = 0.25f; f < 1f; f += 0.5f)
                        {
                            Vector3 q = Vector3.Lerp(a, b, f) + new Vector3(sc * 0.022f, 0f, 0f);
                            g.Bar(paint, q + Vector3.down * 0.12f, q + Vector3.up * rise, 0.018f);
                        }
                }
                // 뒤끝 모서리를 안쪽으로 둥글게 감아 막음
                Vector3 e = shieldRail[shieldRail.Count - 1];
                float riseE = dip ? Mathf.Clamp(koBottom - e.y - 0.03f, 0.02f, 0.25f) : 0.26f;
                g.Box(paint, new Vector3(e.x - sc * 0.06f, e.y + (riseE - 0.13f) * 0.5f, e.z + 0.012f), new Vector3(0.14f, riseE + 0.13f, 0.012f));
            }
            // 탄피 자루 (캔버스): 방호틀 아래에 길게 매달림. 앞쪽은 레일 높이, 뒤쪽(꺾인 곳)은 낮은 레일 아래
            float bw = gw * 2f - 0.1f;
            // 포 좌표 (x, y) 높이에서 벽에 닿지 않는 가장 뒤 z (양옆 모서리 기준)
            float BagLimit(float halfW, float yLocal) => Mathf.Max(RearLimit(T.x - halfW, T.y + yLocal), RearLimit(T.x + halfW, T.y + yLocal)) - T.z;
            void Bag(float zf, float zr, float top)
            {
                // 자루 몸통·바닥이 각자 높이에서 포탑 벽/바구니 벽에 닿지 않게 뒤끝을 줄임
                float zr1 = Mathf.Max(zr, BagLimit(bw * 0.5f, top - 0.34f));
                float len = zf - zr1; if (len < 0.15f) return;
                g.Box(canvas, new Vector3(0f, top - 0.17f, (zf + zr1) * 0.5f), new Vector3(bw, 0.3f, len), Quaternion.Euler(4f, 0f, 0f));
                float zr2 = Mathf.Max(zr1, BagLimit((bw - 0.12f) * 0.5f, top - 0.42f));
                float len2 = (zf - zr2) * 0.9f;
                if (len2 > 0.1f) g.Box(canvas, new Vector3(0f, top - 0.36f, zf - len2 * 0.5f - 0.03f), new Vector3(bw - 0.12f, 0.1f, len2), Quaternion.Euler(4f, 0f, 0f));
                if (zr1 > zr + 0.03f) g.Box(canvas, new Vector3(0f, top - 0.1f, (zr + zr1) * 0.5f), new Vector3(bw, 0.16f, zr1 - zr + 0.02f));   // 뒤쪽은 얕게
            }
            if (dip) { Bag(z0 - 0.35f, zBend - 0.02f, gy - 0.03f); Bag(zBend - 0.2f, zEnd + 0.05f, yLow - 0.03f); }
            else Bag(z0 - 0.35f, zEnd + 0.05f, gy - 0.03f);
            for (int k = 1; k <= 3; k++)   // 자루를 방호틀에 거는 고리
            {
                float zz = z0 - 0.3f - (gL - 0.35f) * k / 4f;
                float yy = dip && zz < zBend - 0.18f ? yLow : gy;
                g.Bar(dark, new Vector3(gw, yy, zz), new Vector3(bw * 0.5f, yy - 0.05f, zz), 0.012f);
                g.Bar(dark, new Vector3(-gw, yy, zz), new Vector3(-bw * 0.5f, yy - 0.05f, zz), 0.012f);
            }
            // ── 방호틀 세부 (실물: 흰 철판을 접은 상자형 틀 + 뒤끝 받침판 + 캔버스 자루) ──
            // 레일 아래로 늘어진 옆 철판 + 아래 접힌 테두리
            foreach (var rail in new[] { railR, railL })
            {
                float sgn = rail == railR ? 1f : -1f;
                for (int k = 0; k + 1 < rail.Count; k++)
                {
                    Vector3 a = rail[k], b = rail[k + 1];
                    Vector3 d = b - a; float len = d.magnitude; if (len < 0.05f) continue;
                    var rot = Quaternion.LookRotation(d / len, Vector3.up);
                    Vector3 mid = (a + b) * 0.5f + new Vector3(sgn * 0.006f, -0.075f, 0f);
                    g.Box(paint, mid, new Vector3(0.01f, 0.13f, len + 0.02f), rot);                                   // 옆 철판
                    g.Box(paint, mid + new Vector3(-sgn * 0.016f, -0.065f, 0f), new Vector3(0.035f, 0.008f, len), rot);  // 아래 접힌 테두리
                    int nb = Mathf.Max(1, Mathf.RoundToInt(len / 0.18f));
                    for (int t = 0; t <= nb; t++)                                                                     // 리벳
                    {
                        Vector3 q = Vector3.Lerp(a, b, (t + 0.5f) / (nb + 1f)) + new Vector3(sgn * 0.013f, -0.035f, 0f);
                        g.Cyl(steel, q, Vector3.right * sgn, 0.007f, 0.006f, 6);
                    }
                }
            }
            // 크래들에 거는 팔 이음쇠 (볼트 판)
            foreach (float s in new[] { 1f, -1f })
            {
                Vector3 j = new Vector3(s * (gw - 0.02f), gy, z0 - 0.3f);
                g.Box(dark, j + new Vector3(s * 0.012f, -0.02f, 0.03f), new Vector3(0.012f, 0.09f, 0.1f));
                for (int t = 0; t < 2; t++) g.Cyl(steel, j + new Vector3(s * 0.02f, -0.02f, 0.005f + t * 0.05f), Vector3.right * s, 0.009f, 0.008f, 6);
                Vector3 c2 = new Vector3(s * 0.22f, gy + 0.05f, z0 + 0.05f);
                g.Box(dark, c2, new Vector3(0.05f, 0.06f, 0.06f));                                                   // 크래들 쪽 받침
            }
            // 뒤끝 받침판: 튀어나온 탄피를 막아 자루로 떨어뜨림 (살짝 앞으로 기울임) + 고무 완충대
            g.Box(paint, new Vector3(0f, yRear - drop * 0.5f, zEnd + 0.03f), new Vector3(gw * 2f, drop + 0.02f, 0.012f), Quaternion.Euler(-14f, 0f, 0f));
            g.Box(black, new Vector3(0f, yRear - drop * 0.25f, zEnd + 0.07f), new Vector3(gw * 2f - 0.12f, drop * 0.5f, 0.045f), Quaternion.Euler(-14f, 0f, 0f));
            g.Bar(paint, new Vector3(-gw, yRear - drop - 0.01f, zEnd + 0.06f), new Vector3(gw, yRear - drop - 0.01f, zEnd + 0.06f), 0.014f);
            for (int t = -1; t <= 1; t += 2) g.Cyl(steel, new Vector3(t * (gw - 0.1f), yRear - 0.05f, zEnd + 0.095f), Vector3.forward, 0.01f, 0.01f, 6);
            // 자루 입구 쇠테 (앞쪽) + 자루를 두르는 가죽 띠
            g.Bar(dark, new Vector3(-bw * 0.5f, gy - 0.03f, z0 - 0.36f), new Vector3(bw * 0.5f, gy - 0.03f, z0 - 0.36f), 0.01f);
            for (int k = 1; k <= 4; k++)
            {
                float zz = z0 - 0.35f - (gL - 0.4f) * k / 5f;
                bool low = dip && zz < zBend - 0.2f;
                if (dip && zz < zBend && zz > zBend - 0.2f) continue;   // 꺾이는 틈
                float top = (low ? yLow : gy) - 0.03f;
                if (zz < BagLimit(bw * 0.5f, top - 0.34f) + 0.02f) continue;   // 자루가 얕아진 뒤쪽엔 띠 없음
                g.Box(leather, new Vector3(0f, top - 0.17f, zz), new Vector3(bw + 0.012f, 0.31f, 0.035f), Quaternion.Euler(4f, 0f, 0f));
                g.Box(leather, new Vector3(0f, top - 0.36f, zz - 0.03f), new Vector3(bw - 0.11f, 0.11f, 0.035f), Quaternion.Euler(4f, 0f, 0f));
            }
            // 자루 안의 빈 탄피 몇 개 (위로 반쯤 보임): 88mm 탄피 길이 약 0.57m, 지름 약 0.09m
            {
                float zFrontEnd = dip ? zBend : zEnd;
                float zc0 = z0 - 0.42f;
                if (zc0 - 0.58f > zFrontEnd + 0.05f)
                {
                    float topY = gy - 0.03f - 0.02f;
                    var cases = new[] { (x: -0.07f, yaw: 4f, m: caseM), (x: 0.075f, yaw: -6f, m: brass) };
                    foreach (var c in cases)
                    {
                        Vector3 ax = Quaternion.Euler(-4f, c.yaw, 0f) * Vector3.back;
                        Vector3 baseP = new Vector3(c.x, topY + 0.01f, zc0);
                        g.Cyl(c.m, baseP + ax * 0.28f, ax, 0.045f, 0.5f, 12, 0.038f);                 // 몸통 (입구 쪽으로 가늘어짐)
                        g.Cyl(c.m, baseP + ax * 0.55f, ax, 0.038f, 0.05f, 10, 0.03f);                 // 목
                        g.Cyl(c.m, baseP + ax * 0.02f, ax, 0.052f, 0.018f, 12);                       // 테 (림)
                        g.Cyl(brass, baseP - ax * 0.005f, ax, 0.012f, 0.006f, 8);                      // 뇌관
                    }
                }
            }
            Debug.Log($"[TigerInterior] 방호틀 길이 {gL:0.00}m, 반폭 {gw:0.00}m, 전차장 자리 아래로 꺾음 {dip} (꺾는 곳 z {zBend:0.00}, 낮은 높이 {yLow:0.00}) / 포 축 x {T.x:0.00}, 큐폴라 ({cup.x:0.00}, {cup.y:0.00})");
            // 동축 MG34: 포방패 쪽에서 뒤로 (총몸은 포미 옆까지)
            float mz = Mathf.Max(z0 * 0.5f, -0.45f);
            g.Box(black, new Vector3(0.36f, -0.02f, mz - 0.12f), new Vector3(0.06f, 0.11f, 0.34f));
            g.Cyl(black, new Vector3(0.36f, 0f, (mz + 0.05f + 0.65f) * 0.5f), Vector3.forward, 0.024f, 0.6f - mz, 10);
            for (int i = 0; i < 6; i++) g.Cyl(dark, new Vector3(0.36f, 0f, mz + 0.15f + i * 0.08f), Vector3.forward, 0.026f, 0.012f, 10);
            g.Box(black, new Vector3(0.36f, -0.1f, mz - 0.25f), new Vector3(0.035f, 0.11f, 0.04f), Quaternion.Euler(-15f, 0f, 0f));
            g.Box(canvas, new Vector3(0.36f, -0.18f, mz - 0.05f), new Vector3(0.13f, 0.15f, 0.2f));
            g.Box(dark, new Vector3(0.36f, -0.16f, mz - 0.18f), new Vector3(0.05f, 0.2f, 0.05f), Quaternion.Euler(20f, 0f, 0f));
            {
                // 송탄 덮개(위)·송탄판(왼쪽으로 튀어나옴), 총몸 뒤 마개, 방아쇠울
                g.Box(dark, new Vector3(0.36f, 0.05f, mz - 0.08f), new Vector3(0.072f, 0.03f, 0.17f));
                g.Box(dark, new Vector3(0.36f, 0.068f, mz - 0.02f), new Vector3(0.02f, 0.012f, 0.03f));            // 덮개 걸쇠
                g.Box(black, new Vector3(0.305f, 0.025f, mz - 0.08f), new Vector3(0.05f, 0.025f, 0.05f));
                g.Cyl(black, new Vector3(0.36f, -0.01f, mz - 0.305f), Vector3.forward, 0.03f, 0.025f, 10);
                g.Box(black, new Vector3(0.36f, -0.08f, mz - 0.2f), new Vector3(0.012f, 0.012f, 0.07f));
                // 탄띠: 왼쪽 아래 탄띠 자루에서 송탄판으로 휘어 올라옴 (7.92mm 탄이 줄줄이)
                Vector3 b0p = new Vector3(0.24f, -0.14f, mz - 0.06f), b1p = new Vector3(0.27f, 0.02f, mz - 0.07f), b2p = new Vector3(0.31f, 0.025f, mz - 0.08f);
                g.Box(canvas, new Vector3(0.22f, -0.22f, mz - 0.06f), new Vector3(0.1f, 0.14f, 0.16f));            // 탄띠 자루 (Gurtsack)
                for (int i = 0; i < 12; i++)
                {
                    float t = i / 11f;
                    Vector3 q = Vector3.Lerp(Vector3.Lerp(b0p, b1p, t), Vector3.Lerp(b1p, b2p, t), t);   // 2차 곡선
                    g.Cyl(brass, q, Vector3.forward, 0.006f, 0.055f, 6);                                     // 탄 (탄띠 방향과 직각)
                    g.Box(black, q + Vector3.up * 0.004f, new Vector3(0.013f, 0.004f, 0.06f));               // 탄띠 고리
                }
            }
            // 포수 조준경 TZF 9b: 포방패에서 포수 눈까지 긴 관
            // 접안부는 포미 옆이 아니라 포미 앞쪽(크래들 옆)에: 예전엔 폐쇄기 뒤까지 튀어나와 포수 머리보다 뒤에 있었음
            float zs = z0 + SightFwd;
            float s0 = zs - 0.4f, s1 = 0.6f;
            g.Cyl(steel, new Vector3(SightX, 0.06f, (s0 + s1) * 0.5f), Vector3.forward, 0.05f, s1 - s0, 14);
            g.Cyl(dark, new Vector3(SightX, 0.06f, s1 - 0.05f), Vector3.forward, 0.06f, 0.1f, 14);           // 앞쪽 대물렌즈 고리 (포방패 쪽)
            for (float zz = s0 + 0.15f; zz < s1 - 0.1f; zz += 0.3f) g.Cyl(dark, new Vector3(SightX, 0.06f, zz), Vector3.forward, 0.058f, 0.025f, 14);   // 관 이음 고리
            // 접안부 머리: 쌍안식 (TZF 9b) — 큰 상자 + 눈 두 개(고무 눈받이) + 이마 받침 + 배율·조준선 조절 손잡이
            Vector3 head = new Vector3(SightX, 0.065f, zs - 0.38f);
            g.Box(dark, head, new Vector3(0.17f, 0.15f, 0.15f));
            g.Box(steel, head + new Vector3(0f, 0.085f, 0.02f), new Vector3(0.15f, 0.02f, 0.11f));            // 윗덮개
            foreach (float ex in new[] { -0.042f, 0.042f })
            {
                g.Cyl(black, new Vector3(SightX + ex, 0.065f, zs - 0.48f), Vector3.forward, 0.03f, 0.07f, 12);   // 접안 렌즈 관
                g.Cyl(black, new Vector3(SightX + ex, 0.065f, zs - 0.53f), Vector3.forward, 0.036f, 0.035f, 12); // 고무 눈받이
                g.Cyl(steel, new Vector3(SightX + ex, 0.065f, zs - 0.549f), Vector3.forward, 0.02f, 0.004f, 12); // 렌즈 (반짝)
            }
            g.Box(dark, new Vector3(SightX, 0.065f, zs - 0.47f), new Vector3(0.05f, 0.05f, 0.05f));            // 두 눈 사이 다리
            {
                // 말굽 모양 이마·눈 받침 (가죽 덧댄 고무): 두 눈받이 위를 둥글게 감쌈
                var arc = new List<Vector3>();
                for (int i = 0; i <= 12; i++)
                {
                    float a = Mathf.Lerp(-25f, 205f, i / 12f) * Mathf.Deg2Rad;
                    arc.Add(new Vector3(SightX + Mathf.Cos(a) * 0.1f, 0.06f + Mathf.Sin(a) * 0.075f, zs - 0.555f));
                }
                g.Tube(leather, arc, 0.022f, 8);
                g.Bar(dark, new Vector3(SightX, 0.135f, zs - 0.555f), new Vector3(SightX, 0.13f, zs - 0.45f), 0.016f);   // 받침을 머리 상자에 거는 팔
            }
            g.Cyl(steel, head + new Vector3(0.1f, 0f, 0.03f), Vector3.right, 0.028f, 0.04f, 10);               // 오른쪽: 조준선 조절 손잡이
            g.Cyl(steel, head + new Vector3(-0.1f, 0.02f, 0f), Vector3.right, 0.022f, 0.035f, 10);             // 왼쪽: 배율 전환 손잡이
            for (float zz = s0 + 0.2f; zz < s1; zz += 0.35f) g.Bar(dark, new Vector3(SightX, 0.03f, zz), new Vector3(-0.2f, -0.02f, zz), 0.022f);   // 조준경 받침
            // 고저 기어함 연결 받침 (포이 근처, 조준경 바로 밑): 포수 고저 핸들의 구동축이 여기로 들어옴. 포이 바로 옆이라 포를 올리고 내려도 거의 안 움직임
            g.Box(steel, new Vector3(SightX, -0.03f, -0.1f), new Vector3(0.11f, 0.08f, 0.18f));
            g.Bar(dark, new Vector3(SightX, -0.03f, -0.1f), new Vector3(-0.2f, -0.03f, -0.1f), 0.03f);
            _gunRoot = Emit(g, gunPitch, "TigerInterior_Gun");
            // 쐐기식 폐쇄기: 따로 움직임 (쏘면 아래로 열리고, 장전하면 위로 닫힘 — TigerInteriorCrew)
            var w = new MB();
            w.Box(dark, new Vector3(0f, -0.05f, z0 - 0.3f), new Vector3(0.3f, 0.52f, 0.06f));
            w.Box(steel, new Vector3(0f, -0.05f, z0 - 0.335f), new Vector3(0.2f, 0.3f, 0.012f));
            w.Cyl(black, new Vector3(0f, 0.12f, z0 - 0.34f), Vector3.forward, 0.02f, 0.02f, 8);      // 공이 덮개
            _recoil = Emit(rc, _gunRoot, "TigerInterior_Recoil");
            _wedge = Emit(w, _recoil, "TigerInterior_BreechWedge");
        }
    }
}
