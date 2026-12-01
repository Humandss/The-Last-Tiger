using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어 티거의 상황별 소리 (Squad 44 녹음, Resources/Sound/Interior). 해치 안/밖(CommanderHatch.Inside01)에 맞춰 바뀜:
///  - 주행: 궤도가 땅·자갈을 밟는 소리 (밖 = Gravel_speed_EXT, 안 = Gravel_speed_INT), 속도에 따라 크기·음높이
///  - 변속기: 서 있다 출발하거나 전진↔후진을 바꿀 때 티거 변속기 "덜컹" (SW_Panzer_VI_gearbox)
///  - 조준경 거리 조절: 포수가 거리 드럼을 돌릴 때마다 "딸깍" (Tank_sight_range, GunnerController.SetRange가 부름)
///  - 내 전차 피격: 안에 있으면 강철이 울리는 "쾅" (Armoured_vehicle_crash_hard_INT). 밖이면 조금 작게
///  - 엔진 손상: 냉각수 증기 새는 소리 (손상 = mid-hp, 파괴 = dead_engine), 파괴되는 순간 엔진이 "펑"
/// 밖에서 나는 소리(증기, 스치는 포탄)는 이름 끝을 "_Ext"로 붙여 InteriorAudio가 안에서 먹먹하게 함.
/// CommanderHatch가 함께 붙임.
/// </summary>
public class PlayerTankFoley : MonoBehaviour
{
    private static PlayerTankFoley _inst;

    [SerializeField] private float trackVolume = 0.55f;
    [SerializeField] private float gearVolume = 0.8f;
    [SerializeField] private float rangeClickVolume = 0.55f;
    [SerializeField] private float hitRingVolume = 0.9f;
    [SerializeField] private float steamVolume = 0.6f;

    [SerializeField] private float clankVolume = 0.5f;
    private AudioClip _gravelExt, _gravelInt, _steamMid, _steamDead, _tracksExt, _tracksInt;
    private AudioClip[] _gear, _range, _ring, _boom;
    private AudioSource _trackExt, _trackInt, _oneShot, _steam, _clankExt, _clankInt;
    private DriverController _driver;
    private Transform _player;
    private ModuleDamageController _engine;
    private float _gearCooldown, _clickCooldown;
    private int _lastDir;
    private bool _wasMoving;

    private void Awake()
    {
        _inst = this;
        _gravelExt = Clip("Gravel_speed_EXT_01");
        _gravelInt = Clip("Gravel_speed_INT_01");
        _tracksExt = Clip("AXIS_tracks2_EXT_01");
        _tracksInt = Clip("AXIS_tracks2_INT_01");
        _steamMid = Clip("Vehicle_damage_mid-hp_steam_01");
        _steamDead = Clip("Vehicle_damage_dead_engine_steam_01");
        _gear = Clips("SW_Panzer_VI_gearbox_0", 3);
        _range = Clips("Tank_sight_range_0", 6);
        _ring = Clips("Armoured_vehicle_crash_hard_INT_0", 6);
        _boom = Clips("engine_boom_light_initial_close_0", 4);
    }

    private void OnDestroy()
    {
        if (_engine != null) _engine.OnStateChanged -= OnEngineState;
        if (_inst == this) _inst = null;
    }

    private static AudioClip Clip(string n) => Resources.Load<AudioClip>("Sound/Interior/" + n);
    private static AudioClip[] Clips(string prefix, int n)
    {
        var l = new List<AudioClip>();
        for (int i = 1; i <= n; i++) { var c = Clip(prefix + i); if (c != null) l.Add(c); }
        return l.ToArray();
    }

    private bool Bind()
    {
        if (_player != null) return true;
        var p = GameObject.FindWithTag("Player");
        if (p == null) return false;
        _player = p.transform;
        _driver = p.GetComponentInChildren<DriverController>();
        _trackExt = MakeLoop("Audio_TrackRoll", _gravelExt);
        _trackInt = MakeLoop("Audio_TrackRoll_INT", _gravelInt);
        _clankExt = MakeLoop("Audio_TrackClank", _tracksExt);
        _clankInt = MakeLoop("Audio_TrackClank_INT", _tracksInt);
        _oneShot = MakeSource("Audio_TankFoley", _player);
        foreach (var m in p.GetComponentsInChildren<ModuleDamageController>(true))
            if (m.Type == ModuleType.Engine) { _engine = m; break; }
        if (_engine != null)
        {
            _engine.OnStateChanged += OnEngineState;
            _steam = MakeSource("Audio_Steam_Ext", _engine.transform);   // 엔진 데크에서 나는 바깥 소리
            _steam.loop = true;
            _steam.minDistance = 3f;
        }
        return true;
    }

    private AudioSource MakeSource(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = 6f;
        s.maxDistance = 300f;
        s.dopplerLevel = 0f;
        return s;
    }

    private AudioSource MakeLoop(string name, AudioClip clip)
    {
        var s = MakeSource(name, _player);
        s.clip = clip;
        s.loop = true;
        s.volume = 0f;
        if (clip != null) { s.time = Random.Range(0f, clip.length * 0.9f); s.Play(); }
        return s;
    }

    private void Update()
    {
        if (!Bind()) return;
        float inside = Mathf.SmoothStep(0f, 1f, CommanderHatch.Inside01);
        float speed = _driver != null ? _driver.CurrentSpeed : 0f;
        float sp01 = Mathf.Clamp01(Mathf.Abs(speed) / 11f);   // 티거 최고 속도 약 40km/h

        // 궤도 구르는 소리
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 3f, Mathf.Abs(speed)));
        float vol = trackVolume * k * (0.55f + 0.45f * sp01);
        float pitch = 0.85f + 0.3f * sp01;
        if (_trackExt != null) { _trackExt.volume = vol * (1f - inside); _trackExt.pitch = pitch; }
        if (_trackInt != null) { _trackInt.volume = vol * inside; _trackInt.pitch = pitch; }
        // 쇠 궤도가 기동륜·보기륜에 감기며 "덜컹덜컹" (독일 전차 궤도 녹음, 속도가 빠를수록 크고 빠르게)
        float cvol = clankVolume * k * (0.35f + 0.65f * sp01);
        float cpitch = 0.8f + 0.35f * sp01;
        if (_clankExt != null) { _clankExt.volume = cvol * (1f - inside); _clankExt.pitch = cpitch; }
        if (_clankInt != null) { _clankInt.volume = cvol * inside; _clankInt.pitch = cpitch; }

        // 변속기: 출발할 때, 전진↔후진을 바꿀 때
        _gearCooldown -= Time.deltaTime;
        float want = _driver != null ? _driver.TargetThrottle : 0f;
        int dir = want > 0.1f ? 1 : want < -0.1f ? -1 : 0;
        bool moving = Mathf.Abs(speed) > 0.4f;
        if (dir != 0 && _gearCooldown <= 0f && ((!moving && !_wasMoving && dir != _lastDir) || (dir == -_lastDir && Mathf.Abs(speed) < 2.5f)))
        {
            PlayOne(_gear, gearVolume * Mathf.Lerp(0.5f, 1f, inside));
            _gearCooldown = 1.2f;
        }
        if (dir != 0) _lastDir = dir;
        else if (!moving) _lastDir = 0;
        _wasMoving = moving;

        _clickCooldown -= Time.deltaTime;
    }

    private void PlayOne(AudioClip[] clips, float vol)
    {
        if (_oneShot == null || clips == null || clips.Length == 0) return;
        _oneShot.PlayOneShot(clips[Random.Range(0, clips.Length)], vol);
    }

    // ── 밖에서 부르는 것 ─────────────────────────────
    /// <summary>포수가 조준경 거리를 한 칸 돌림</summary>
    public static void RangeClick()
    {
        if (_inst == null || !_inst.Bind() || _inst._clickCooldown > 0f) return;
        _inst._clickCooldown = 0.06f;
        _inst.PlayOne(_inst._range, _inst.rangeClickVolume * Mathf.Lerp(0.6f, 1f, CommanderHatch.Inside01));
    }

    /// <summary>포탄이 어딘가에 맞음. 내 전차에 맞았으면 강철이 울리는 소리</summary>
    public static void ReportHit(Collider hitCollider)
    {
        if (_inst == null || hitCollider == null || !_inst.Bind()) return;
        if (!hitCollider.transform.IsChildOf(_inst._player)) return;
        _inst.PlayOne(_inst._ring, _inst.hitRingVolume * Mathf.Lerp(0.45f, 1f, CommanderHatch.Inside01));
    }

    private void OnEngineState(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        if (next == ModuleState.Destroyed && prev != ModuleState.Destroyed)
            PlayOne(_boom, 0.9f);
        if (_steam == null) return;
        AudioClip c = next == ModuleState.Destroyed ? _steamDead : next == ModuleState.Damaged ? _steamMid : null;
        if (c == null) { _steam.Stop(); return; }
        if (_steam.clip == c && _steam.isPlaying) return;
        _steam.clip = c;
        _steam.volume = steamVolume;
        _steam.Play();
    }
}
