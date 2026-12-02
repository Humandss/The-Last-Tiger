using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 게임 씬 성능 조정 (씬 파일은 건드리지 않음 → 이 컴포넌트를 빼면 원래대로). GameFlowBootstrap이 붙임.
///  ① 지형: 나무는 1.8km까지만 (5km였음. 교전은 1.5km 안, 그 너머는 안개), 지형 그림자는 한쪽 면만
///  ② 줌 보정: 쌍안경·조준경·관측창으로 확대하면 화면이 좁아져 먼 나무·건물(LOD 548개)이 전부 가장 정밀한 모델로 바뀌고
///     지형도 촘촘해짐 → 확대할 때 크게 끊겼음. 확대 배율만큼 LOD 기준·지형 정밀도를 낮춰 "확대 전과 같은 양"만 그림
///  ③ 저사양(노트북 내장·보급형 그래픽): 시작할 때 렌더 해상도·그림자·풀·나무 거리를 낮춤
///  ④ 빌드에서 프레임이 계속 낮으면(40 미만) 렌더 해상도를 조금씩 낮추고, 넉넉하면 다시 올림 (최저 70%)
/// </summary>
public class RuntimePerformanceTuner : MonoBehaviour
{
    [SerializeField] private float treeDistance = 1800f;
    [SerializeField] private float treeBillboardDistance = 60f;

    [Header("동적 해상도 (빌드에서만)")]
    [SerializeField] private float lowFps = 40f, highFps = 70f;
    [SerializeField] private float minRenderScale = 0.7f;

    private float _baseLodBias, _refFov = -1f;
    private Terrain[] _terrains;
    private float[] _basePixelError;
    private UniversalRenderPipelineAsset _urp;
    private float _maxRenderScale = 1f, _origRenderScale = 1f;
    private float _fpsAcc, _fpsTime, _lowFor, _highFor;
    private int _fpsFrames;

    /// <summary>
    /// 빌드(전시용 실행 파일)는 그래픽 품질 "보통"(Balanced)으로 시작. 에디터는 그대로(High Fidelity).
    ///  보통 = 그림자 50m·1단계·1024, MSAA 끔, LOD 기준 1 (높음 = 그림자 150m·3단계·2048, MSAA 2배, LOD 기준 2)
    ///  RTX 4060 노트북에서 높음으로는 많이 끊겼음. 높음으로 돌리려면 아래 BuildQuality를 "High Fidelity"로.
    /// </summary>
    public const string BuildQuality = "Balanced";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyBuildQuality()
    {
        if (Application.isEditor) return;
        int i = System.Array.IndexOf(QualitySettings.names, BuildQuality);
        if (i >= 0 && QualitySettings.GetQualityLevel() != i) QualitySettings.SetQualityLevel(i, true);
        // 수직동기화 끔: 보통(Balanced)은 V-Sync가 켜져 있어, 144Hz 노트북 화면에서 프레임이 화면 주기를 못 따라가면
        // 72 ↔ 48fps로 오락가락하며 툭툭 끊겼음. 대신 프레임 상한을 화면 주사율(60~144)로 둬서 그래픽카드가 쓸데없이 달리지 않게
        QualitySettings.vSyncCount = 0;
        int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
        Application.targetFrameRate = Mathf.Clamp(hz > 0 ? hz : 120, 60, 144);
        Debug.Log($"[Perf] 빌드 그래픽 품질: {QualitySettings.names[QualitySettings.GetQualityLevel()]}, V-Sync 끔, 프레임 상한 {Application.targetFrameRate} (화면 {hz}Hz)");
    }

    /// <summary>약한 그래픽(내장 그래픽·VRAM 4GB 미만)으로 판단했는지</summary>
    public static bool LowSpec { get; private set; }

    private void Start()
    {
        _terrains = Terrain.activeTerrains;
        _basePixelError = new float[_terrains.Length];
        for (int i = 0; i < _terrains.Length; i++)
        {
            var t = _terrains[i];
            if (t == null) continue;
            // GPU 인스턴싱은 켜지 않음: 씬 지형이 인스턴싱 꺼진 채로 빌드되면 빌드에서 인스턴싱용 지형 셰이더가 빠짐
            //  (Graphics 설정 '쓰지 않는 인스턴싱 변형 제거') → 실행 중에 켜면 빌드에서 지형이 통째로 안 보임 (노트북 빌드에서 발생)
            t.treeDistance = Mathf.Min(t.treeDistance, treeDistance);
            t.treeBillboardDistance = Mathf.Max(t.treeBillboardDistance, treeBillboardDistance);
            t.shadowCastingMode = ShadowCastingMode.On;
            _basePixelError[i] = t.heightmapPixelError;
            Debug.Log($"[Perf] 지형 {t.name}: 나무 {t.treeDistance:0}m까지 (2D 나무판은 {t.treeBillboardDistance:0}m부터), 그림자 한쪽 면");
        }

        _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (_urp != null) _origRenderScale = _maxRenderScale = _urp.renderScale;

        string gpu = SystemInfo.graphicsDeviceName ?? "";
        string g = gpu.ToLowerInvariant();
        bool integrated = g.Contains("intel") || g.Contains("iris") || g.Contains("uhd") || g.Contains("radeon(tm) graphics") || g.Contains("vega");
        LowSpec = integrated || SystemInfo.graphicsMemorySize < 4000;
        if (LowSpec) ApplyLowSpec();
        _baseLodBias = QualitySettings.lodBias;
        Debug.Log($"[Perf] 그래픽: {gpu} ({SystemInfo.graphicsMemorySize}MB) → {(LowSpec ? "저사양 설정" : "기본 설정")}, LOD 기준 {_baseLodBias:0.##}");
    }

    private void ApplyLowSpec()
    {
        QualitySettings.lodBias = Mathf.Min(QualitySettings.lodBias, 1f);
        foreach (var t in _terrains)
        {
            if (t == null) continue;
            t.treeDistance = Mathf.Min(t.treeDistance, 1200f);
            t.detailObjectDistance = Mathf.Min(t.detailObjectDistance, 50f);
            t.detailObjectDensity = Mathf.Min(t.detailObjectDensity, 0.6f);
        }
        // 렌더 파이프라인 설정은 에셋 자체를 바꾸는 것이라 에디터에서는 건드리지 않음 (에셋 파일이 바뀌어 버림)
        if (_urp != null && !Application.isEditor)
        {
            _urp.renderScale = _maxRenderScale = Mathf.Min(_urp.renderScale, 0.85f);
            _urp.msaaSampleCount = 1;
            _urp.shadowDistance = Mathf.Min(_urp.shadowDistance, 60f);
        }
    }

    private void LateUpdate()
    {
        ZoomCompensation();
        DynamicResolution();
    }

    // ② 확대 배율만큼 LOD·지형 정밀도 보정
    private void ZoomCompensation()
    {
        var cc = CameraController.cameraInstance;
        Camera cam = cc != null ? cc.Cam : Camera.main;
        if (cam == null) return;
        float fov = cam.fieldOfView;
        if (fov > _refFov) _refFov = fov;   // 가장 넓게 본 시야 = 확대 안 한 상태
        float k = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(_refFov * 0.5f * Mathf.Deg2Rad);   // 1 = 그대로, 0.1 = 10배 확대
        k = Mathf.Clamp(k, 0.05f, 1f);
        // 완전히 보정하면 확대한 먼 숲·건물이 너무 거칠어 보여서 절반쯤만 (제곱근): 8배 확대면 LOD 기준 2 → 0.7
        float soft = Mathf.Sqrt(k);
        float bias = Mathf.Max(0.1f, _baseLodBias * soft);
        if (!Mathf.Approximately(QualitySettings.lodBias, bias)) QualitySettings.lodBias = bias;
        for (int i = 0; i < _terrains.Length; i++)
        {
            var t = _terrains[i];
            if (t == null) continue;
            float pe = Mathf.Min(_basePixelError[i] * 4f, _basePixelError[i] / soft);
            if (!Mathf.Approximately(t.heightmapPixelError, pe)) t.heightmapPixelError = pe;
        }
    }

    // ④ 동적 해상도
    private void DynamicResolution()
    {
        if (Application.isEditor || _urp == null || Time.timeScale <= 0f) return;
        float dt = Time.unscaledDeltaTime;
        _fpsAcc += dt; _fpsFrames++;
        if (_fpsAcc < 0.5f) return;
        float fps = _fpsFrames / _fpsAcc;
        _fpsAcc = 0f; _fpsFrames = 0;
        _lowFor = fps < lowFps ? _lowFor + 0.5f : 0f;
        _highFor = fps > highFps ? _highFor + 0.5f : 0f;
        if (_lowFor >= 2f && _urp.renderScale > minRenderScale + 0.01f)
        {
            _urp.renderScale = Mathf.Max(minRenderScale, _urp.renderScale - 0.1f);
            _lowFor = 0f;
            Debug.Log($"[Perf] 프레임 {fps:0} → 렌더 해상도 {_urp.renderScale:0.00}");
        }
        else if (_highFor >= 6f && _urp.renderScale < _maxRenderScale - 0.01f)
        {
            _urp.renderScale = Mathf.Min(_maxRenderScale, _urp.renderScale + 0.05f);
            _highFor = 0f;
            Debug.Log($"[Perf] 프레임 {fps:0} → 렌더 해상도 {_urp.renderScale:0.00}");
        }
    }

    private void OnDestroy()
    {
        QualitySettings.lodBias = _baseLodBias > 0f ? _baseLodBias : QualitySettings.lodBias;
        if (_terrains != null)
            for (int i = 0; i < _terrains.Length; i++) if (_terrains[i] != null) _terrains[i].heightmapPixelError = _basePixelError[i];
        if (_urp != null && !Application.isEditor) _urp.renderScale = _origRenderScale;
    }
}
