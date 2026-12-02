using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 전차장 해치: 마우스 휠로 큐폴라 밖(상체를 내밂) ↔ 안(해치 닫고 관측창으로 봄).
///  - 휠 아래 = 들어감 (해치 닫음), 휠 위 = 나감 (해치 엶). 쌍안경(우클릭) 확대 중에는 휠이 배율 조절이라 바뀌지 않음
///  - 들어가면 눈높이가 큐폴라 관측창 높이로 내려가고, 화면은 큐폴라 안쪽 벽에 뚫린 관측창 7개로만 밖이 보임
///    (티거 후기형 큐폴라: 잠망경 7개가 빙 둘러 있음. 시선을 돌리면 그 방향의 창이 보임)
///  - 안에서 우클릭 확대 = 관측창에 눈을 바짝 대고 봄 (배율 2.2배 고정, 창 하나가 화면 가운데 띠처럼 크게 보임)
///  - 안에 있는 동안 바깥 소리는 먹먹해지고 엔진·주포·포탑 소리는 전차 안에서 듣는 소리로 바뀜 (InteriorAudio)
///  - 밖에 나와 있으면 위험: 전차장 모듈 충돌체가 큐폴라 위(머리·상체 높이)로 올라가 직격·파편에 맞을 수 있고,
///    근처에 포탄이 떨어지거나 내 전차 장갑에 맞으면 튄 파편·돌조각에 다칠 수 있음 (ReportImpact, BallisticManager가 부름)
/// GameFlowBootstrap이 게임 씬에 자동으로 만든다.
/// </summary>
[DefaultExecutionOrder(8900)]   // 카메라 떨림 방지(9000)보다 먼저 눈높이를 정함
public class CommanderHatch : MonoBehaviour
{
    public static CommanderHatch Instance { get; private set; }

    /// <summary>0 = 밖(상체를 내밂) … 1 = 안. 오르내리는 동안 사이 값</summary>
    public static float Inside01 => Instance != null ? Instance._inside : 0f;
    /// <summary>들어가 있거나 들어가는 중</summary>
    public static bool WantsInside => Instance != null && Instance._want;

    [SerializeField] private float dropHeight = 0.32f;   // 안으로 들어가면 눈이 이만큼 내려감 (관측창 높이)
    [SerializeField] private float moveTime = 0.85f;     // 오르내리는 데 걸리는 시간
    [SerializeField] private float soundVolume = 0.85f;

    private float _inside;
    private bool _want;
    private float _duck;                    // 0 = 관측창 높이, 1 = 고개를 숙여 포탑 안을 내려다봄
    private bool _duckWant;
    private float _wheelCooldown;
    private const float DuckDepth = 0.42f;  // 숙이면 눈이 이만큼 더 내려감 (천장 아래로)
    private AudioSource _sfx;
    private AudioClip[] _open, _close, _squeak, _land, _enter;
    private float _landAt = -1f;

    [Header("밖에 나와 있을 때의 위험")]
    [SerializeField] private float apSplinterRadius = 4f;    // 철갑탄이 이 거리 안(장갑·땅)에 맞으면 파편에 다칠 수 있음
    [SerializeField] private float heSplinterRadius = 9f;    // 고폭탄
    [SerializeField] private float apMaxChance = 0.55f;      // 머리 바로 옆에 맞았을 때 다칠 확률
    [SerializeField] private float heMaxChance = 0.9f;
    [SerializeField] private Vector2 woundDamage = new Vector2(15f, 50f);   // 멀리 ~ 바로 옆 (전차장 HP 75)

    private ModuleDamageController _cmd;
    private CapsuleCollider _cmdCol;
    private Vector3 _cmdCenter0;
    private float _raise = -1f, _lastRaiseK = -1f;
    private GunnerController _gunner;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        _sfx = gameObject.AddComponent<AudioSource>();
        _sfx.playOnAwake = false;
        _sfx.spatialBlend = 0f;
        _open = Load("Tank_seat_foley_hatch_open_0", 4);
        _close = Load("Tank_seat_foley_hatch_close_0", 6);
        _squeak = Load("Tank_seat_foley_hatch_squeak_0", 5);
        _land = Load("Tank_seat_foley_hatch_land_heavy_0", 3);
        _enter = Load("Tank_enter_0", 3);
        gameObject.AddComponent<CupolaVisionOverlay>();
        gameObject.AddComponent<InteriorAudio>();
        gameObject.AddComponent<PlayerTankFoley>();   // 주행·변속기·거리 드럼·피격 울림·엔진 증기
    }

    private void OnDestroy()
    {
        if (Instance == this) { Instance = null; CommanderCameraStabilizer.HatchDrop = 0f; }
    }

    private static AudioClip[] Load(string prefix, int n)
    {
        var list = new System.Collections.Generic.List<AudioClip>();
        for (int i = 1; i <= n; i++)
        {
            var c = Resources.Load<AudioClip>("Sound/Interior/" + prefix + i);
            if (c != null) list.Add(c);
        }
        return list.ToArray();
    }

    private void Update()
    {
        // 컷씬은 전차장이 해치 밖에 선 모습으로 찍으므로 바로 밖으로
        if (BossCutscene.Active || IntroCutscene.Active)
        {
            _want = false; _inside = 0f;
            CommanderCameraStabilizer.HatchDrop = 0f;
            return;
        }

        // 휠 세 단계: 밖(상체를 내밂) ↔ 큐폴라 안(관측창) ↔ 고개를 숙여 포탑 안을 내려다봄 (포미·장전수·포수가 보임)
        // 휠 아래 = 한 단계 아래로, 휠 위 = 한 단계 위로. 휠을 한 번 굴릴 때 여러 칸 넘어가지 않게 잠깐 쉼
        var cc = CameraController.cameraInstance;
        _wheelCooldown -= Time.deltaTime;
        // 확대 중에도:
        //  - 밖(쌍안경): 휠 위/아래는 배율. 가장 낮은 배율에서 휠을 더 내리면 해치 안으로 (CameraController.WheelDownAtMinZoom)
        //  - 안(관측창 확대): 배율이 고정이라 휠 위 = 밖으로 나감 (숙이기 단계는 건너뜀), 휠 아래는 무시
        if (!GameplayInput.Blocked && cc != null && _wheelCooldown <= 0f)
        {
            float wheel = Input.mouseScrollDelta.y;
            bool zoom = cc.IsZooming;
            if (wheel < -0.01f)
            {
                if (!_want && (!zoom || cc.WheelDownAtMinZoom)) { GoInside(); _wheelCooldown = 0.35f; }
                else if (_want && !zoom && !_duckWant && _inside > 0.9f) { _duckWant = true; _wheelCooldown = 0.35f; Play(_enter, 0.35f); }
            }
            else if (wheel > 0.01f && _want)
            {
                if (_duckWant && !zoom) { _duckWant = false; _wheelCooldown = 0.35f; Play(_enter, 0.35f); }
                else if (!zoom || _inside > 0.5f) { _duckWant = false; GoOutside(); _wheelCooldown = 0.35f; }
            }
        }
        if (!_want) _duckWant = false;

        _inside = Mathf.MoveTowards(_inside, _want ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, moveTime));
        // 숙인 상태에서 쌍안경(관측창) 확대를 하면 다시 관측창 높이로 올라감
        float duckWant = _duckWant && _inside > 0.9f && !(cc != null && cc.IsZooming) ? 1f : 0f;
        _duck = Mathf.MoveTowards(_duck, duckWant, Time.deltaTime * 2.2f);
        CommanderCameraStabilizer.HatchDrop = (_drop > 0f ? _drop : dropHeight) * Mathf.SmoothStep(0f, 1f, _inside) + DuckDepth * Mathf.SmoothStep(0f, 1f, _duck);
        UpdateCupolaCut();
        UpdateNearClip();

        if (_landAt > 0f && Time.time >= _landAt) { _landAt = -1f; Play(_land, 0.9f); }
        UpdateCommanderCollider();
        UpdateLid();
    }

    // ── 큐폴라 뚜껑 (티거 후기형: 들어 올려 옆으로 돌림) ─────────
    // 들어갈 때: 몸이 먼저 내려가고 뚜껑을 돌려 덮은 뒤 내려앉음. 나올 때: 뚜껑을 들어 돌려 놓은 뒤 몸이 올라옴
    private CupolaHatchLid _lid;
    private bool _lidTried;
    private float _drop = -1f;          // 실제 큐폴라 테두리에서 잰 내려갈 높이 (눈이 테두리 바로 아래 = 관측창 높이)
    private float _nearOrig = -1f;

    // 안에 있을 때는 카메라 바로 앞(큐폴라 벽·닫힌 뚜껑·테두리)을 그리지 않음 → 관측창에 밖만 보임
    private void UpdateNearClip()
    {
        var cc = CameraController.cameraInstance;
        if (cc == null || cc.Cam == null) return;
        if (_nearOrig < 0f) _nearOrig = cc.Cam.nearClipPlane;
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.9f, _inside));
        float want = Mathf.Lerp(_nearOrig, Mathf.Max(_nearOrig, 0.55f), k);
        // 3D 포탑 내부가 보이는 동안은 자르지 않음: 내부 벽이 앞을 다 가려 관측창으로만 밖이 보이므로 필요 없고,
        // 자르는 면은 시선을 따라 돌아서 잘리다 만 바깥 큐폴라·해치 조각이 시점을 따라 움직여 보였음
        if (TigerInteriorView.Active) want = _cupolaCut ? Mathf.Min(_nearOrig, 0.1f) : Mathf.Max(_nearOrig, 0.45f);   // 큐폴라를 못 잘랐으면 가까운 것만 잘라 냄
        if (!Mathf.Approximately(cc.Cam.nearClipPlane, want)) cc.Cam.nearClipPlane = want;
    }
    // ── 안에 있을 때 바깥 포탑 모델의 큐폴라 부분만 빼고 그림 ─────────────
    // 티거 포탑은 큐폴라·해치까지 한 덩어리 모델이라, 안에서 관측창 밖을 보면 바깥 큐폴라 벽이 창을 막음.
    // 포탑 전체를 숨기면 어색하고(포신만 떠 있음), 가까운 것을 잘라 내면 자르는 면이 시선을 따라 돌아 조각이 따라다님
    // → 큐폴라 원기둥 안쪽 면만 뺀 사본 메시를 만들어 들어가 있는 동안만 바꿔 끼움 (모델 Read/Write 필요)
    private Transform _cupTurret;
    private Vector3 _cupRimLocal;
    private float _cupR = 0.29f;
    private bool _cupolaCut;
    private readonly Dictionary<MeshFilter, Mesh> _cutOrig = new Dictionary<MeshFilter, Mesh>();
    private static readonly Dictionary<Mesh, Mesh> _cutCache = new Dictionary<Mesh, Mesh>();

    private void UpdateCupolaCut()
    {
        bool want = TigerInteriorView.Active && _cupTurret != null;
        if (want == _cupolaCut) return;
        if (want)
        {
            Transform gun = _gunner != null ? _gunner.GunPitchTransform : null;
            Vector3 up = Vector3.up;   // 포탑 좌표
            float R = _cupR + 0.12f, bottom = _cupRimLocal.y - 0.5f;
            int cut = 0;
            foreach (var mf in _cupTurret.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || mf.gameObject.layer == TigerInteriorView.Layer) continue;
                if (gun != null && mf.transform.IsChildOf(gun)) continue;
                if (mf.GetComponentInParent<CupolaHatchLid>() != null) continue;
                if (!mesh.isReadable) continue;
                Matrix4x4 toTurret = _cupTurret.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                // 이 부품이 큐폴라 근처에 있는지 먼저 (멀면 건너뜀)
                Bounds b = mesh.bounds; Vector3 bc = toTurret.MultiplyPoint3x4(b.center);
                if (new Vector2(bc.x - _cupRimLocal.x, bc.z - _cupRimLocal.z).magnitude > b.extents.magnitude * 1.5f + R + 1f) continue;
                if (!_cutCache.TryGetValue(mesh, out var cm))
                {
                    cm = MakeCut(mesh, toTurret, R, bottom);
                    _cutCache[mesh] = cm;
                }
                if (cm == null) continue;
                _cutOrig[mf] = mesh;
                mf.sharedMesh = cm;
                cut++;
            }
            _cupolaCut = cut > 0;
            if (!_cupolaCut) { _cupolaCut = false; }
            Debug.Log($"[CommanderHatch] 안에서 바깥 큐폴라 빼고 그림: 부품 {cut}개 (반지름 {R:0.00}m)");
            if (!_cupolaCut) return;
        }
        else
        {
            foreach (var kv in _cutOrig) if (kv.Key != null) kv.Key.sharedMesh = kv.Value;
            _cutOrig.Clear();
            _cupolaCut = false;
        }
    }

    /// <summary>큐폴라 원기둥(가운데에서 반지름 R, 높이 bottom 위) 안에 든 삼각형을 뺀 사본. 뺄 게 없으면 null</summary>
    private Mesh MakeCut(Mesh src, Matrix4x4 toTurret, float R, float bottom)
    {
        var verts = src.vertices;
        var inside = new bool[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = toTurret.MultiplyPoint3x4(verts[i]);
            inside[i] = p.y > bottom && new Vector2(p.x - _cupRimLocal.x, p.z - _cupRimLocal.z).magnitude < R;
        }
        var dst = Instantiate(src);
        dst.name = src.name + "_NoCupola";
        bool any = false;
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            var tris = src.GetTriangles(sm);
            var keep = new List<int>(tris.Length);
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (inside[tris[t]] && inside[tris[t + 1]] && inside[tris[t + 2]]) { any = true; continue; }
                keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]);
            }
            dst.SetTriangles(keep, sm);
        }
        if (!any) { Destroy(dst); return null; }
        return dst;
    }

    private float _lidOpen = 1f;

    private void UpdateLid()
    {
        if (_lid == null)
        {
            if (_lidTried || IntroCutscene.Active || _inside > 0.001f) return;   // 시작 컷씬 뒤, 밖에 서 있을 때 한 번 만듦
            var cc = CameraController.cameraInstance;
            if (_gunner == null) _gunner = FindAnyObjectByType<GunnerController>();
            Transform turret = _gunner != null ? _gunner.TurretTransform : null;
            if (cc == null || cc.Cam == null || turret == null) return;
            _lidTried = true;
            Vector3 eye = cc.Cam.transform.position;
            bool found = IntroCutscene.FindCupola(turret.root, eye, out Vector3 rim, out float r);
            if (!found) { rim = eye - turret.up * 0.75f; r = 0.29f; }
            // 들어가면 눈이 큐폴라 테두리보다 5cm 아래로 (관측창이 테두리 바로 밑에 있음)
            _drop = Mathf.Clamp(Vector3.Dot(eye - rim, turret.up) + 0.05f, 0.3f, 0.95f);
            _cupTurret = turret; _cupRimLocal = turret.InverseTransformPoint(rim); _cupR = Mathf.Min(r, 0.29f);
            Debug.Log($"[CommanderHatch] 큐폴라 {(found ? "찾음" : "못 찾음(어림값)")} — 들어가면 눈을 {_drop:0.00}m 내림");
            var mr = turret.GetComponentInChildren<MeshRenderer>();
            _lid = CupolaHatchLid.Build(turret, rim, Mathf.Min(r, 0.29f), turret.forward, mr != null ? mr.sharedMaterial : null);
            // 안에 들어갔을 때 보이는 포탑 내부 (큐폴라 관측창 7개는 진짜 구멍)
            TigerInteriorView.Build(turret, _gunner.GunPitchTransform, _gunner.HullTransform, eye, rim, r, cc.Cam);
            _lid.Open01 = _lidOpen;
        }
        float target = _want ? 1f - Mathf.InverseLerp(0.4f, 0.95f, _inside) : 1f - Mathf.InverseLerp(0.05f, 0.6f, _inside);
        _lidOpen = Mathf.MoveTowards(_lidOpen, target, Time.deltaTime * 2.5f);
        _lid.Open01 = _lidOpen;
        // 인게임에서는 뚜껑을 보이지 않게 (밖에 있을 때 시야에 걸려서). 안에서는 어차피 가까운 것을 안 그림.
        // 여닫는 소리와 타이밍은 그대로. 타이틀·시작 컷씬의 뚜껑은 따로라 그대로 보임
        if (_lid.gameObject.activeSelf) _lid.gameObject.SetActive(false);
    }

    // ── 노출: 전차장 충돌체 올리기 ─────────────────────
    private void UpdateCommanderCollider()
    {
        if (_cmdCol == null)
        {
            if (_cmd != null) return;   // 찾았는데 캡슐이 아님
            var player = GameObject.FindWithTag("Player");
            if (player == null) return;
            foreach (var m in player.GetComponentsInChildren<ModuleDamageController>(true))
                if (m.Type == ModuleType.Commander) { _cmd = m; break; }
            if (_cmd == null) return;
            _cmdCol = _cmd.GetComponent<CapsuleCollider>();
            if (_cmdCol == null) { Debug.LogWarning("[CommanderHatch] 전차장 모듈에 캡슐 충돌체가 없어 해치 밖 노출을 반영하지 않습니다."); return; }
            _cmdCenter0 = _cmdCol.center;
        }
        if (_gunner == null) _gunner = FindAnyObjectByType<GunnerController>();
        var cc = CameraController.cameraInstance;
        Transform turret = _gunner != null ? _gunner.TurretTransform : null;
        if (turret == null || cc == null || cc.Cam == null) return;

        // 올릴 높이: 처음(밖에 있을 때) 한 번, 캡슐 꼭대기가 눈높이 조금 위까지 오게
        if (_raise < 0f)
        {
            if (_inside > 0.001f) return;
            float top = _cmdCol.bounds.max.y;
            _raise = Mathf.Clamp(cc.Cam.transform.position.y + 0.08f - top, 0f, 1.3f);
            Debug.Log($"[CommanderHatch] 해치 밖에선 전차장 충돌체를 {_raise:0.00}m 올림 (큐폴라 위로 노출)");
        }
        float k = 1f - Mathf.SmoothStep(0f, 1f, _inside);
        if (Mathf.Abs(k - _lastRaiseK) < 0.002f) return;
        _lastRaiseK = k;
        _cmdCol.center = _cmdCenter0 + _cmdCol.transform.InverseTransformVector(turret.up * (_raise * k));
    }

    /// <summary>전차장이 해치 밖으로 얼마나 나와 있나 (1 = 완전히 밖, 0 = 안). 적 기관총이 봄</summary>
    public static float Exposure01 => 1f - Mathf.Clamp01(Inside01 * 2f);

    /// <summary>포탄이 어딘가에 맞았음 (BallisticManager). 해치 밖에 나와 있으면 가까이 맞은 만큼 파편에 다칠 수 있음</summary>
    public static void ReportImpact(Vector3 point, bool he)
    {
        if (Instance != null) Instance.Impact(point, he);
    }

    private void Impact(Vector3 point, bool he)
    {
        if (_cmd == null || _inside > 0.5f || _cmd.Hp <= 0f) return;
        if (BossCutscene.Active || IntroCutscene.Active) return;
        var cc = CameraController.cameraInstance;
        if (cc == null || cc.Cam == null) return;
        Vector3 head = cc.Cam.transform.position;
        float radius = he ? heSplinterRadius : apSplinterRadius;
        float d = Vector3.Distance(point, head);
        if (d > radius) return;

        // 맞은 곳과 머리 사이가 장갑·땅·벽으로 막혀 있으면 (예: 포탑 반대편에 맞음) 안전
        Vector3 toPoint = point - head;
        float len = toPoint.magnitude;
        if (len > 0.35f && Physics.Raycast(head, toPoint / len, len - 0.3f, LayerMask.GetMask("Default", "Armor Collider", "Ground"), QueryTriggerInteraction.Ignore))
            return;

        float near = 1f - d / radius;
        float exposure = 1f - Mathf.Clamp01(_inside * 2f);
        float chance = near * near * (he ? heMaxChance : apMaxChance) * exposure;
        if (Random.value >= chance) return;
        float dmg = Mathf.Lerp(woundDamage.x, woundDamage.y, near) * (he ? 1.25f : 1f);
        _cmd.TakeDamage(dmg, DamageType.Fragment);
        cc.TriggerHitShake(toPoint, 0.6f);
        Debug.Log($"[CommanderHatch] 해치 밖 전차장이 파편에 맞음: {d:0.0}m 거리, 피해 {dmg:0}");
    }

    public void GoInside()
    {
        if (_want) return;
        _want = true;
        Play(_enter, 0.6f);
        Play(_close, 1f);
        _landAt = Time.time + moveTime * 0.75f;      // 뚜껑이 큐폴라 테두리에 닫히며 "쿵"
    }

    public void GoOutside()
    {
        if (!_want) return;
        _want = false;
        _landAt = -1f;
        Play(_squeak, 0.7f);
        Play(_open, 1f);
        Play(_enter, 0.5f);
    }

    private void Play(AudioClip[] clips, float vol)
    {
        if (_sfx == null || clips == null || clips.Length == 0) return;
        _sfx.PlayOneShot(clips[Random.Range(0, clips.Length)], vol * soundVolume);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Instance = null; }
}

/// <summary>
/// 큐폴라 안에서 본 화면: 어두운 안쪽 벽 + 관측창 7개(밖이 보이는 구멍).
/// 창 위치는 포탑 기준 방향(정면부터 360/7°마다)을 카메라에 투영해서 정하므로, 시선을 돌리거나 확대하면 그대로 따라 움직이고 커짐.
/// 화면 전체를 덮는 저해상도 텍스처를 매 프레임 다시 칠함 (창 둘레 테두리·창 안쪽 그림자·유리 얼룩 포함).
/// </summary>
[DefaultExecutionOrder(10001)]   // 카메라와 1인칭 몸이 다 움직인 뒤
public class CupolaVisionOverlay : MonoBehaviour
{
    private const int Blocks = 7;
    private const float HalfWidthDeg = 17f;     // 관측창 하나의 좌우 폭 (반)
    private const float HalfHeightDeg = 4.5f;   // 위아래 (반)
    private const int TexW = 640;

    private Canvas _canvas;
    private CanvasGroup _group;
    private RawImage _img;
    private Texture2D _tex;
    private Color32[] _bg, _px;
    private int _w, _h;
    private GunnerController _gunner;

    private void Start()
    {
        var go = new GameObject("CupolaVisionOverlay");
        go.transform.SetParent(transform, false);
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = -110;                 // 쌍안경 화면(-100)과 HUD보다 아래, 세상보다는 위
        _group = go.AddComponent<CanvasGroup>();
        _group.alpha = 0f; _group.blocksRaycasts = false; _group.interactable = false;
        var imgGo = new GameObject("Interior");
        imgGo.transform.SetParent(go.transform, false);
        _img = imgGo.AddComponent<RawImage>();
        _img.raycastTarget = false;
        var rt = _img.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private void OnDestroy() { if (_tex != null) Destroy(_tex); }

    private void LateUpdate()
    {
        if (_group == null) return;
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.95f, CommanderHatch.Inside01));
        if (TigerInteriorView.Active) k = 0f;   // 3D 포탑 내부가 있으면 그걸로 봄 (이 2D 화면은 예비)
        _group.alpha = k;
        if (k <= 0.001f) return;

        var cc = CameraController.cameraInstance;
        Camera cam = cc != null ? cc.Cam : null;
        if (_gunner == null) _gunner = FindAnyObjectByType<GunnerController>();
        Transform turret = _gunner != null ? _gunner.TurretTransform : null;
        if (cam == null || turret == null) return;

        EnsureTexture();
        System.Array.Copy(_bg, _px, _px.Length);
        for (int i = 0; i < Blocks; i++)
            DrawBlock(cam, turret, i * 360f / Blocks);
        _tex.SetPixels32(_px);
        _tex.Apply(false);
    }

    private void EnsureTexture()
    {
        int h = Mathf.Max(90, Mathf.RoundToInt(TexW * Screen.height / (float)Mathf.Max(1, Screen.width)));
        if (_tex != null && _w == TexW && _h == h) return;
        if (_tex != null) Destroy(_tex);
        _w = TexW; _h = h;
        _tex = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "CupolaInterior" };
        _img.texture = _tex;
        _bg = new Color32[_w * _h];
        _px = new Color32[_w * _h];
        // 큐폴라 안쪽 벽: 어두운 강철, 위쪽(창 높이)이 조금 밝고 아래로 어두워짐 + 얼룩
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                float v = y / (float)_h;
                float n = Mathf.PerlinNoise(x * 0.045f, y * 0.045f) * 0.6f + Mathf.PerlinNoise(x * 0.23f, y * 0.23f) * 0.4f;
                float l = Mathf.Lerp(7f, 21f, Mathf.Clamp01(1f - Mathf.Abs(v - 0.55f) * 1.6f)) * (0.75f + 0.5f * n);
                _bg[y * _w + x] = new Color32((byte)l, (byte)(l * 1.02f), (byte)(l * 0.98f), 255);
            }
    }

    private Vector3 Dir(Transform turret, float az, float el) =>
        turret.rotation * (Quaternion.Euler(-el, az, 0f) * Vector3.forward);

    private void DrawBlock(Camera cam, Transform turret, float az)
    {
        Vector3 eye = cam.transform.position;
        Vector3 c = cam.WorldToViewportPoint(eye + Dir(turret, az, 0f) * 10f);
        if (c.z < 0.05f) return;
        Vector3 l = cam.WorldToViewportPoint(eye + Dir(turret, az - HalfWidthDeg, 0f) * 10f);
        Vector3 r = cam.WorldToViewportPoint(eye + Dir(turret, az + HalfWidthDeg, 0f) * 10f);
        Vector3 t = cam.WorldToViewportPoint(eye + Dir(turret, az, HalfHeightDeg) * 10f);
        Vector3 b = cam.WorldToViewportPoint(eye + Dir(turret, az, -HalfHeightDeg) * 10f);
        // 창 끝이 카메라 뒤로 넘어가면 화면 밖으로 밀어냄
        float lx = l.z > 0.01f ? l.x : (r.x > c.x ? -2f : 3f);
        float rx = r.z > 0.01f ? r.x : (l.x < c.x ? 3f : -2f);
        float x0 = Mathf.Min(lx, rx) * _w, x1 = Mathf.Max(lx, rx) * _w;
        float y0 = Mathf.Min(t.y, b.y) * _h, y1 = Mathf.Max(t.y, b.y) * _h;
        if (x1 < -8 || x0 > _w + 8 || y1 < -8 || y0 > _h + 8) return;

        float frame = Mathf.Max(3f, _h * 0.012f);            // 창 둘레 쇠 테두리 두께(픽셀)
        float shade = Mathf.Max(4f, (y1 - y0) * 0.18f);      // 창 안쪽 가장자리 그림자
        int ix0 = Mathf.Max(0, Mathf.FloorToInt(x0 - frame)), ix1 = Mathf.Min(_w - 1, Mathf.CeilToInt(x1 + frame));
        int iy0 = Mathf.Max(0, Mathf.FloorToInt(y0 - frame)), iy1 = Mathf.Min(_h - 1, Mathf.CeilToInt(y1 + frame));
        float sw = Mathf.Max(1f, x1 - x0), sh = Mathf.Max(1f, y1 - y0);
        for (int y = iy0; y <= iy1; y++)
        {
            float py = y + 0.5f;
            for (int x = ix0; x <= ix1; x++)
            {
                float px = x + 0.5f;
                bool inX = px >= x0 && px <= x1, inY = py >= y0 && py <= y1;
                int i = y * _w + x;
                if (inX && inY)
                {
                    // 유리: 가장자리는 그림자, 가운데는 투명. 옅은 녹청색 기운과 얼룩
                    float d = Mathf.Min(Mathf.Min(px - x0, x1 - px), Mathf.Min(py - y0, y1 - py));
                    float smudge = Mathf.PerlinNoise((px - x0) / sw * 9f + az, (py - y0) / sh * 3f);
                    float a = Mathf.Lerp(190f, 18f, Mathf.Clamp01(d / shade)) + smudge * 30f;
                    _px[i] = new Color32(26, 34, 30, (byte)Mathf.Clamp(a, 0f, 255f));
                }
                else
                {
                    // 테두리: 위쪽은 빛을 받아 밝고 아래쪽은 어두운 쇠 턱
                    byte v = py > y1 ? (byte)46 : py < y0 ? (byte)5 : (byte)28;
                    _px[i] = new Color32(v, v, (byte)(v * 0.96f), 255);
                }
            }
        }
    }
}
