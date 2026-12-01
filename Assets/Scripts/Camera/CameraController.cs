using UnityEngine;

public class CameraController : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private Camera commanderCam;
    public static CameraController cameraInstance { get; private set; }

    [Header("Zoom")]
    [SerializeField] private KeyCode zoomHoldKey = KeyCode.Mouse1;
    [SerializeField] private bool wheelOnlyWhileZooming = true;
    [SerializeField] private float[] zoomMagnifications = new float[] { 4f, 6f, 8f };
    [SerializeField] private float baseFov = 60f;
    [SerializeField] private float zoomFovSmooth = 16f;
    [SerializeField] private float minFovClamp = 5f;
    [SerializeField] private float maxFovClamp = 90f;
    [SerializeField] private bool lockCursorWhileZooming = true;
    [SerializeField] private bool hideCursorWhileZooming = true;
    [SerializeField] private bool lockCursorWhenNotZooming = true;
    [SerializeField] private bool hideCursorWhenNotZooming = true;
    [Tooltip("해치 안(큐폴라 관측창)에서 확대할 때의 배율. 관측창에 눈을 바짝 대고 보는 정도")]
    [SerializeField] private float cupolaZoomMag = 2.2f;
    private bool isZooming;
    private int zoomIndex = 1;
    private float targetFov;

    [Header("Sensitivity")]
    [SerializeField] private bool scaleSensitivityByFov = true;
    [SerializeField] private float zoomSensMinMul = 0.12f;
    [SerializeField] private float zoomSensExponent = 0.85f;

    [Header("Shake")]
    [SerializeField] private Vector3 maxKickEuler = new Vector3(3f, 3f, 3f);
    [SerializeField] private bool randomizeYawRoll = true;
    [SerializeField] private float kickInSpeed = 40f;
    [SerializeField] private float returnSpeed = 20f;
    [SerializeField] private float damping = 16f;
    [SerializeField] private float noiseFreq = 22f;
    [SerializeField] private float noiseAmount = 0.20f;
    [SerializeField] private bool affectPitch = true;
    [SerializeField] private bool affectYaw = true;
    [SerializeField] private bool affectRoll = true;

    [Header("Hit Shake")]
    [SerializeField] private Vector3 maxHitKickEuler = new Vector3(8f, 6f, 4f);
    [SerializeField] private float hitKickInSpeed = 25f;
    [SerializeField] private float hitReturnSpeed = 4f;

    [Header("Shake Return Smoothing")]
    [Tooltip("복귀 마무리 부드럽게 — SmoothDamp time. 작을수록 빠른 복귀, 클수록 부드러운 마무리")]
    [SerializeField] private float shakeReturnSmoothTime = 0.18f;
    [Tooltip("이 임계값 이내면 SmoothDamp로 부드럽게 마무리, 초과면 기존 MoveTowards로 빠르게")]
    [SerializeField] private float shakeReturnSmoothThreshold = 1.5f;

    private Quaternion _baseLocalRot;
    private Vector3 _curEuler;
    private Vector3 _targetEuler;
    private float _noiseSeed;
    private bool _returning;
    private float _curKickInSpeed;
    private float _curReturnSpeed;
    private Vector3 _shakeSmoothVelocity; // SmoothDamp 내부 상태

    private CursorLockMode _prevCursorLock;
    private bool _prevCursorVisible;
    private bool _cursorStateCaptured;

    private void Awake()
    {
        if (!commanderCam) commanderCam = GetComponentInChildren<Camera>();

        if (commanderCam != null)
        {
            baseFov = commanderCam.fieldOfView;
            targetFov = baseFov;
        }
        if (cameraInstance != null && cameraInstance != this)
        {
            Destroy(this);
            return;
        }
        cameraInstance = this;
        zoomIndex = Mathf.Clamp(zoomIndex, 0, zoomMagnifications.Length - 1);
        _baseLocalRot = transform.localRotation;
        _noiseSeed = Random.value * 1000f;
        _curKickInSpeed = kickInSpeed;
        _curReturnSpeed = returnSpeed;
    }

    private void OnEnable()
    {
        _baseLocalRot = transform.localRotation;
    }

    private void OnDisable()
    {
        RestoreCursorState();
    }

    private void Update()
    {
        if (GameplayInput.Blocked)
        {
            RestoreCursorState();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            UpdateZoomFov(Time.deltaTime);
            return;
        }

        HandleZoomInput();
        UpdateZoomFov(Time.deltaTime);
        RefreshCursorState();
    }

    private void LateUpdate()
    {
        UpdateShake(Time.deltaTime);
    }

    private void HandleZoomInput()
    {
        if (Input.GetKeyDown(zoomHoldKey))
        {
            isZooming = !isZooming;
            RefreshCursorState();
        }

        bool inCupola = CommanderHatch.Inside01 > 0.5f;
        bool canWheel = (!wheelOnlyWhileZooming || isZooming) && !inCupola;   // 해치 안에선 배율 고정, 휠은 해치 여닫기
        WheelDownAtMinZoom = false;
        if (canWheel)
        {
            float wheel = Input.mouseScrollDelta.y;
            // 쌍안경이 이미 가장 낮은 배율인데 휠을 더 내림 → 해치 안으로 내려가라는 뜻 (CommanderHatch가 봄)
            if (wheel < -0.01f && zoomIndex == 0 && isZooming) WheelDownAtMinZoom = true;
            if (wheel > 0.01f)
                zoomIndex = Mathf.Clamp(zoomIndex + 1, 0, zoomMagnifications.Length - 1);
            else if (wheel < -0.01f)
                zoomIndex = Mathf.Clamp(zoomIndex - 1, 0, zoomMagnifications.Length - 1);
        }

        targetFov = isZooming
            && ZoomViewActive
            ? Mathf.Clamp(baseFov / Mathf.Max(1f, inCupola ? cupolaZoomMag : GetCurrentZoomMag()), minFovClamp, maxFovClamp)
            : Mathf.Clamp(baseFov, minFovClamp, maxFovClamp);
    }

    private void RefreshCursorState()
    {
        bool wantLock = isZooming ? lockCursorWhileZooming : lockCursorWhenNotZooming;
        bool wantHide = isZooming ? hideCursorWhileZooming : hideCursorWhenNotZooming;

        if (!wantLock && !wantHide)
        {
            RestoreCursorState();
            return;
        }

        if (!_cursorStateCaptured)
        {
            _prevCursorLock = Cursor.lockState;
            _prevCursorVisible = Cursor.visible;
            _cursorStateCaptured = true;
        }

        if (wantLock)
            Cursor.lockState = CursorLockMode.Locked;
        else if (Cursor.lockState == CursorLockMode.Locked)
            Cursor.lockState = CursorLockMode.None;

        Cursor.visible = !wantHide;
    }

    private void RestoreCursorState()
    {
        if (!_cursorStateCaptured) return;

        Cursor.lockState = _prevCursorLock;
        Cursor.visible = _prevCursorVisible;
        _cursorStateCaptured = false;
    }

    private void UpdateZoomFov(float dt)
    {
        if (commanderCam == null) return;
        float a = 1f - Mathf.Exp(-Mathf.Max(0.01f, zoomFovSmooth) * dt);
        commanderCam.fieldOfView = Mathf.Lerp(commanderCam.fieldOfView, targetFov, a);
    }

    private float GetCurrentZoomMag()
    {
        if (zoomMagnifications == null || zoomMagnifications.Length == 0) return 1f;
        return Mathf.Max(1f, zoomMagnifications[Mathf.Clamp(zoomIndex, 0, zoomMagnifications.Length - 1)]);
    }

    private float GetMaxZoomMag()
    {
        if (zoomMagnifications == null || zoomMagnifications.Length == 0) return 1f;
        float max = 1f;
        for (int i = 0; i < zoomMagnifications.Length; i++)
            max = Mathf.Max(max, zoomMagnifications[i]);
        return max;
    }

    public float GetSensitivityMultiplier()
    {
        if (!scaleSensitivityByFov || commanderCam == null) return 1f;
        float ratio = Mathf.Clamp01(commanderCam.fieldOfView / Mathf.Max(1f, baseFov));
        float scaled = Mathf.Pow(Mathf.Max(0.0001f, ratio), Mathf.Max(0.01f, zoomSensExponent));
        return Mathf.Clamp(scaled, zoomSensMinMul, 1f);
    }

    public void TriggerShake(float intensity = 1f)
    {
        intensity = Mathf.Max(0f, intensity);

        float yawSign = randomizeYawRoll ? (Random.value < 0.5f ? -1f : 1f) : 1f;
        float rollSign = randomizeYawRoll ? (Random.value < 0.5f ? -1f : 1f) : 1f;

        Vector3 kick = new Vector3(
            maxKickEuler.x * intensity,
            maxKickEuler.y * intensity * yawSign * Random.Range(0.6f, 1f),
            maxKickEuler.z * intensity * rollSign * Random.Range(0.4f, 1f)
        );

        _curEuler += kick * 0.35f;
        _curEuler = ClampPerAxis(_curEuler, maxKickEuler * 2.5f);
        _targetEuler = kick;
        _returning = false;
    }

    public void TriggerHitShake(Vector3 hitDirection, float intensity = 1f)
    {
        float yawSign = Random.value < 0.5f ? -1f : 1f;
        float rollSign = Random.value < 0.5f ? -1f : 1f;

        Vector3 kick = new Vector3(
            maxHitKickEuler.x * intensity,
            maxHitKickEuler.y * intensity * yawSign * Random.Range(0.5f, 1f),
            maxHitKickEuler.z * intensity * rollSign * Random.Range(0.3f, 1f)
        );

        _curEuler = kick;
        _curEuler = ClampPerAxis(_curEuler, maxHitKickEuler * 3f);
        _targetEuler = kick;
        _curKickInSpeed = hitKickInSpeed;
        _curReturnSpeed = hitReturnSpeed;
        _returning = false;
    }

    private void UpdateShake(float dt)
    {
        if (_returning)
        {
            // 복귀 단계: 임계값 안쪽이면 SmoothDamp로 부드럽게 마무리,
            // 임계값 바깥이면 MoveTowards로 빠르게 줄임 → 마지막 0 근처 전환 매끄러움
            if (_curEuler.magnitude <= shakeReturnSmoothThreshold)
            {
                _curEuler = Vector3.SmoothDamp(
                    _curEuler, _targetEuler,
                    ref _shakeSmoothVelocity,
                    shakeReturnSmoothTime);
            }
            else
            {
                _curEuler = Vector3.MoveTowards(_curEuler, _targetEuler, _curReturnSpeed * dt);
            }
        }
        else
        {
            // 킥인 단계: 그대로 MoveTowards (선명한 충격감)
            _curEuler = Vector3.MoveTowards(_curEuler, _targetEuler, _curKickInSpeed * dt);
        }

        if (!_returning && (_curEuler - _targetEuler).sqrMagnitude <= 0.0001f)
        {
            _returning = true;
            _targetEuler = Vector3.zero;
            _shakeSmoothVelocity = Vector3.zero;
        }

        Vector3 noise = Vector3.zero;
        if (_returning && _curEuler.sqrMagnitude > 0.00001f && noiseAmount > 0f)
        {
            float t = Time.time * noiseFreq + _noiseSeed;
            float nx = Mathf.PerlinNoise(t, 0.13f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(0.37f, t) * 2f - 1f;
            float nz = Mathf.PerlinNoise(t, 0.71f) * 2f - 1f;
            float amp = _curEuler.magnitude * noiseAmount;
            noise = new Vector3(nx, ny, nz) * amp * Mathf.Exp(-damping * dt);
        }

        Vector3 final = _curEuler + noise;
        if (!affectPitch) final.x = 0f;
        if (!affectYaw) final.y = 0f;
        if (!affectRoll) final.z = 0f;

        transform.localRotation = _baseLocalRot * Quaternion.Euler(final);
    }

    private static Vector3 ClampPerAxis(Vector3 v, Vector3 maxAbs)
    {
        v.x = Mathf.Clamp(v.x, -Mathf.Abs(maxAbs.x), Mathf.Abs(maxAbs.x));
        v.y = Mathf.Clamp(v.y, -Mathf.Abs(maxAbs.y), Mathf.Abs(maxAbs.y));
        v.z = Mathf.Clamp(v.z, -Mathf.Abs(maxAbs.z), Mathf.Abs(maxAbs.z));
        return v;
    }

    public bool IsZooming => isZooming;
    /// <summary>이번 프레임: 쌍안경 최저 배율에서 휠을 더 내림 (해치 안으로 내려감)</summary>
    public bool WheelDownAtMinZoom { get; private set; }
    /// <summary>
    /// 확대 화면이 실제로 켜져 있음. 밖에서는 1인칭 전차장이 쌍안경을 눈까지 들어 올린 뒤에야 켜짐
    /// (IsZooming = 확대하려는 뜻, 팔이 쌍안경을 들기 시작함). 해치 안이거나 1인칭 몸이 없으면 바로
    /// </summary>
    public bool ZoomViewActive => isZooming && (CommanderHatch.Inside01 > 0.5f || FirstPersonCommanderBody.BinocularsAtEyes);
    public Camera Cam => commanderCam;
    public float BaseFov => baseFov; // WreckEffectManager 줌 배율 계산용

    // 0: no zoom, 1: strongest zoom stage
    public float ZoomAmount01
    {
        get
        {
            if (!ZoomViewActive || commanderCam == null) return 0f;
            float maxMag = GetMaxZoomMag();
            float curMag = Mathf.Max(1f, baseFov / Mathf.Max(0.001f, commanderCam.fieldOfView));
            return Mathf.Clamp01(Mathf.InverseLerp(1f, maxMag, curMag));
        }
    }
}
