using UnityEngine;

/// <summary>
/// 적 전차 엔진·궤도 소리 (3D, 거리 감쇠). TankAIController가 붙임.
///  - 소련 전차 엔진 소리는 사운드 팩(Squad 44)에 없어서, 구조가 비슷한 영국 전차 소리로 대신함 (Resources/Sound/EnemyEngine):
///      T-34 (V-2 V12 디젤)  → Cromwell (V12)  idle / low / high
///      IS-2 (V-2 V12 디젤, 무거움) → Churchill (묵직한 저음) idle / low, 빨리 달릴 땐 low를 조금 높여서
///    플레이어 티거(마이바흐)와 다른 소리라 귀로도 적과 아군이 구분됨
///  - 속도(위치 변화로 잼)에 따라 공회전 ↔ 주행음을 섞고 음높이를 살짝 올림. 움직이면 궤도 덜컹거림
///  - 엔진이 부서지거나 전차가 격파되면 서서히 꺼짐
/// </summary>
public class EnemyEngineAudio : MonoBehaviour
{
    private const string Dir = "Sound/EnemyEngine/";
    private const float FullSpeed = 8f;      // m/s (약 29km/h) 이상이면 최고 회전
    private const float MinDist = 25f, MaxDist = 800f;

    private AudioSource _idle, _low, _high, _tracks;
    private bool _heavy;
    private float _speed, _pitchJitter, _alive = 1f;
    private Vector3 _lastPos;
    private ModuleDamageController _engine;
    private ModuleManager _modules;
    private bool _dead;

    private void Start()
    {
        string n = name.ToUpperInvariant();
        if (n.Contains("WRECK")) { enabled = false; return; }
        _heavy = n.Contains("IS-2") || n.Contains("IS_2") || n.Contains("IS2");
        string kind = _heavy ? "heavy" : "medium";
        var idle = Resources.Load<AudioClip>(Dir + kind + "_idle");
        var low = Resources.Load<AudioClip>(Dir + kind + "_low");
        var high = Resources.Load<AudioClip>(Dir + kind + "_high") ?? low;
        var tracks = Resources.Load<AudioClip>(Dir + "tracks");
        if (idle == null || low == null) { enabled = false; return; }

        _pitchJitter = Random.Range(-0.04f, 0.04f);
        _idle = Make("EngineIdle", idle);
        _low = Make("EngineLow", low);
        _high = Make("EngineHigh", high);
        if (tracks != null) _tracks = Make("Tracks", tracks);
        _lastPos = transform.position;

        foreach (var m in GetComponentsInChildren<ModuleDamageController>(true))
            if (m.Type == ModuleType.Engine) { _engine = m; break; }
        _modules = GetComponent<ModuleManager>();
        if (_modules != null) _modules.OnTankDestroyed += OnDestroyedTank;
    }

    private void OnDestroy()
    {
        if (_modules != null) _modules.OnTankDestroyed -= OnDestroyedTank;
    }

    private void OnDestroyedTank() => _dead = true;

    private AudioSource Make(string label, AudioClip clip)
    {
        var go = new GameObject("Audio_" + label);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.dopplerLevel = 0f;
        s.spread = 60f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = MinDist;
        s.maxDistance = MaxDist;
        s.volume = 0f;
        // 같은 믹서로 (해치 안에서 바깥 소리를 먹먹하게 하는 처리 등이 같이 걸리게)
        foreach (var other in GetComponentsInChildren<AudioSource>(true))
            if (other != s && other.outputAudioMixerGroup != null) { s.outputAudioMixerGroup = other.outputAudioMixerGroup; break; }
        s.time = Random.Range(0f, Mathf.Max(0f, clip.length - 0.1f));   // 여러 대가 같은 박자로 울리지 않게
        s.Play();
        return s;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || _idle == null) return;

        Vector3 p = transform.position;
        float v = Vector3.ProjectOnPlane(p - _lastPos, Vector3.up).magnitude / dt;
        _lastPos = p;
        _speed = Mathf.Lerp(_speed, Mathf.Min(v, 20f), 1f - Mathf.Exp(-dt * 3f));

        bool engineOff = _dead || (_engine != null && _engine.State == ModuleState.Destroyed);
        _alive = Mathf.MoveTowards(_alive, engineOff ? 0f : 1f, dt / (engineOff ? 2.5f : 1.5f));   // 꺼질 땐 천천히 잦아듦

        float s01 = Mathf.Clamp01(_speed / FullSpeed);
        // 섞는 비율: 멈춤 = 공회전, 천천히 = low, 빨리 = high
        float wIdle = 1f - Mathf.SmoothStep(0f, 1f, s01 / 0.35f);
        float wHigh = Mathf.SmoothStep(0f, 1f, (s01 - 0.45f) / 0.55f);
        float wLow = Mathf.Clamp01(1f - wIdle - wHigh);
        float baseVol = _heavy ? 1f : 0.85f;
        _idle.volume = baseVol * 0.8f * wIdle * _alive;
        _low.volume = baseVol * wLow * _alive;
        _high.volume = baseVol * wHigh * _alive;
        float pitch = (0.92f + 0.16f * s01 + _pitchJitter) * Mathf.Lerp(0.7f, 1f, _alive);   // 꺼질 때 회전이 떨어지는 소리
        _idle.pitch = pitch;
        _low.pitch = pitch;
        _high.pitch = pitch * (_heavy && _high.clip == _low.clip ? 1.12f : 1f);
        if (_tracks != null)
        {
            _tracks.volume = 0.9f * Mathf.SmoothStep(0f, 1f, s01 / 0.25f) * (_dead ? 0f : 1f);
            _tracks.pitch = 0.8f + 0.35f * s01;
        }

        if (_alive <= 0f && _dead) { _idle.Stop(); _low.Stop(); _high.Stop(); if (_tracks != null) _tracks.Stop(); enabled = false; }
    }
}
