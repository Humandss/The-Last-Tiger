using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파괴된 탱크 잔해에서 발생하는 화재/연기 이펙트를 중앙에서 관리.
/// - VFX Budget: 동시 활성 이펙트 수 하드캡, 초과 시 가장 오래된 것부터 강제 회수
/// - Distance Culling: 일정 거리 초과 이펙트 emission off
/// - Zoom 연동: 줌 배율에 따라 컬링 거리 동적 조정
/// </summary>
public class WreckEffectManager : MonoBehaviour
{
    public static WreckEffectManager Instance { get; private set; }

    [Header("Budget")]
    [Tooltip("동시에 활성화할 수 있는 최대 화재/연기 이펙트 수")]
    [SerializeField] private int maxConcurrentFires = 8;

    [Header("Culling")]
    [Tooltip("줌 아웃 기준 컬링 거리 (m)")]
    [SerializeField] private float baseCullDistance = 100f;
    [Tooltip("EvaluateAll 호출 주기 (초)")]
    [SerializeField] private float evalInterval = 1f;

    // ── 내부 상태 ──────────────────────────────────────────

    private float currentCullDistance;
    // 거리 컬링을 최소 이 거리부터만 (예전 100~300m는 교전 거리(0.5~1.5km)보다 훨씬 가까워서,
    // 쌍안경을 들었다 내릴 때마다 줌 배율에 따라 컬링 거리가 바뀌며 불타는 잔해의 불·연기가 꺼졌다 켜졌음)
    private const float FarCull = 2500f;
    // 경계에서 깜빡이지 않게: 끌 때는 컬링 거리의 15% 더 멀어져야 끔
    private const float Hysteresis = 1.15f;
    private Camera mainCam;
    private bool prevIsZooming;

    private readonly List<FireEntry> activeFires = new List<FireEntry>();

    private class FireEntry
    {
        public GameObject vfx;
        public Transform  anchor;     // 잔해 위치 추적용
        public bool       isEmitting; // 현재 emission 상태
    }

    // ── 초기화 ─────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        currentCullDistance = baseCullDistance;
    }

    private void Start()
    {
        if (CameraController.cameraInstance != null)
            mainCam = CameraController.cameraInstance.Cam;

        StartCoroutine(EvalLoop());
    }

    // ── 줌 변경 감지 (즉시 재평가) ─────────────────────────

    private void Update()
    {
        if (CameraController.cameraInstance == null) return;

        bool isZooming = CameraController.cameraInstance.IsZooming;
        if (isZooming == prevIsZooming) return;

        prevIsZooming = isZooming;
        EvaluateAll();
    }

    // ── 주기적 평가 루프 ───────────────────────────────────

    private IEnumerator EvalLoop()
    {
        var wait = new WaitForSeconds(evalInterval);
        while (true)
        {
            yield return wait;
            EvaluateAll();
        }
    }

    // ── Public API ─────────────────────────────────────────

    /// <summary>
    /// 화재/연기 이펙트 스폰 후 등록. TankFireEffects, AmmoRackEffects에서 호출.
    /// </summary>
    public void Register(GameObject vfx, Transform anchor)
    {
        if (vfx == null) return;

        activeFires.Add(new FireEntry
        {
            vfx        = vfx,
            anchor     = anchor,
            isEmitting = true
        });

        // 버젯 초과 시 가장 먼저 스폰된 이펙트 강제 회수
        if (activeFires.Count > maxConcurrentFires)
            Evict();
    }

    /// <summary>
    /// 화재/연기 이펙트 반환 전 등록 해제. StopFire에서 호출.
    /// </summary>
    public void Unregister(GameObject vfx)
    {
        if (vfx == null) return;
        activeFires.RemoveAll(e => e.vfx == vfx);
    }

    // ── 핵심 로직 ──────────────────────────────────────────

    private void EvaluateAll()
    {
        if (mainCam == null && CameraController.cameraInstance != null)
            mainCam = CameraController.cameraInstance.Cam;

        activeFires.RemoveAll(e => e.vfx == null || e.anchor == null);

        if (activeFires.Count == 0) return;

        UpdateCullDistance();

        Vector3 playerPos = mainCam != null ? mainCam.transform.position : Vector3.zero;

        for (int i = 0; i < activeFires.Count; i++)
        {
            FireEntry entry = activeFires[i];
            float dist = Vector3.Distance(playerPos, entry.anchor.position);
            if (entry.isEmitting) { if (dist > currentCullDistance * Hysteresis) SetEmission(entry, false); }
            else if (dist <= currentCullDistance) SetEmission(entry, true);
        }
    }

    private void UpdateCullDistance()
    {
        if (mainCam == null ||
            CameraController.cameraInstance == null ||
            !CameraController.cameraInstance.IsZooming)
        {
            currentCullDistance = Mathf.Max(baseCullDistance, FarCull);
            return;
        }

        float zoomMag = Mathf.Max(1f, CameraController.cameraInstance.BaseFov
                                      / Mathf.Max(1f, mainCam.fieldOfView));

        currentCullDistance = Mathf.Max(baseCullDistance * zoomMag, FarCull);
    }

    private void Evict()
    {
        FireEntry evicted = activeFires[0];
        activeFires.RemoveAt(0);

        // 한꺼번에 사라지지 않고 2초에 걸쳐 잦아들며 꺼짐 (예전: 그 자리에서 바로 회수 → 불이 뚝 끊김)
        if (evicted.vfx != null)
            EffectFader.FadeOutAndReturn(evicted.vfx, 2f);
    }

    private void SetEmission(FireEntry entry, bool enable)
    {
        if (entry.isEmitting == enable) return;
        entry.isEmitting = enable;

        ParticleSystem[] psList = entry.vfx.GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in psList)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = enable;
        }
    }
}
