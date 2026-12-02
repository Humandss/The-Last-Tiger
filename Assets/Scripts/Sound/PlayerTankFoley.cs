using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어 티거의 상황별 소리 (Squad 44 녹음, Resources/Sound/Interior). 해치 안/밖(CommanderHatch.Inside01)에 맞춰 바뀜:
///  - 주행: 궤도가 땅·자갈을 밟는 소리 (밖 = Gravel_speed_EXT, 안 = Gravel_speed_INT), 속도에 따라 크기·음높이
///  - 변속기: 서 있다 출발하거나 전진↔후진을 바꿀 때 티거 변속기 "덜컹" (SW_Panzer_VI_gearbox)
///  - 조준경 거리 조절: 포수가 거리 드럼을 돌릴 때마다 "딸깍" (Tank_sight_range, GunnerController.SetRange가 부름)
///  - 내 전차 피격: 안에 있으면 강철이 울리는 "쾅" (Armoured_vehicle_crash_hard_INT). 밖이면 조금 작게
///  - 관통당함: 안에 있으면 철갑탄이 뚫고 들어오는 "콰직" (AP_impact_hull_INT) + 파편이 실내에 튀어 부딪히는 "차르르" (metal_debris_armored_medium).
///    밖에 있으면 작게. 비관통·도탄: 안에서만 강철이 "깡" 하고 튕기는 소리 (Ricochet_impact_hull_INT)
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
    private AudioClip[] _gear, _range, _ring, _boom, _penInt, _spall, _ricInt;
    [SerializeField] private float penetrationVolume = 1f;
    [SerializeField] private float spallVolume = 0.75f;
    [SerializeField] private float nonPenInsideVolume = 0.8f;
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
        _penInt = Clips("AP_impact_hull_INT_0", 4);
        _ricInt = Clips("Ricochet_impact_hull_INT_0", 4);
        _spall = Clips("metal_debris_armored_medium_0", 7);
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

    /// <summary>철갑탄이 장갑에 맞은 결과. 내 전차면 관통 = 뚫고 들어오는 소리 + 실내에 튀는 파편, 비관통·도탄 = 안에서 "깡"</summary>
    public static void ReportArmorResult(Collider hitCollider, bool penetrated, Vector3 point, Vector3 dir, float caliber)
    {
        if (_inst == null || hitCollider == null || !_inst.Bind()) return;
        if (!hitCollider.transform.IsChildOf(_inst._player)) return;
        float inside = CommanderHatch.Inside01;
        if (penetrated)
        {
            _inst.PlayOne(_inst._penInt, _inst.penetrationVolume * Mathf.Lerp(0.4f, 1f, inside));
            if (inside > 0.5f) InteriorHitFx.Play(point, dir, caliber);   // 해치 안 화면: 불꽃 파편·연기·실내등 깜빡임·흔들림
            _inst.StartCoroutine(_inst.SpallAfter(Random.Range(0.05f, 0.15f), _inst.spallVolume * Mathf.Lerp(0.25f, 1f, inside)));
        }
        else if (inside > 0.5f) _inst.PlayOne(_inst._ricInt, _inst.nonPenInsideVolume * inside);
    }

    // ── 승무원 비명 (해치 안에서만, Squad 44: Sound/CrewScream/Pain·Death) ──
    [SerializeField] private float screamVolume = 0.7f;
    private AudioClip[] _pain, _death;
    private int _lastScream = -1;
    /// <summary>다른 승무원이 다치거나 전사함 (전차장 본인은 ShellShockFx가 따로)</summary>
    public static void CrewHurt(bool dead)
    {
        if (_inst == null || !_inst.Bind()) { Debug.Log("[CrewScream] PlayerTankFoley 없음"); return; }   // 소리 자리를 아직 안 만들었으면 지금 만듦
        if (CommanderHatch.Inside01 < 0.5f) { Debug.Log($"[CrewScream] 해치 밖이라 {(dead ? "비명" : "신음")} 생략"); return; }
        if (_inst._pain == null) { _inst._pain = Resources.LoadAll<AudioClip>("Sound/CrewScream/Pain"); _inst._death = Resources.LoadAll<AudioClip>("Sound/CrewScream/Death"); }
        var set = dead ? _inst._death : _inst._pain;
        if (set == null || set.Length == 0 || _inst._oneShot == null) return;
        int i = Random.Range(0, set.Length);
        if (set.Length > 1 && i == _inst._lastScream) i = (i + 1) % set.Length;
        _inst._lastScream = i;
        Debug.Log($"[CrewScream] {(dead ? "전사 비명" : "부상 신음")}: {set[i].name}");
        _inst.StartCoroutine(_inst.ScreamAfter(set[i], Random.Range(0.15f, 0.4f)));   // 관통음 바로 뒤에
    }
    private System.Collections.IEnumerator ScreamAfter(AudioClip c, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (_oneShot != null) _oneShot.PlayOneShot(c, screamVolume);
    }

    private System.Collections.IEnumerator SpallAfter(float delay, float vol)
    {
        yield return new WaitForSeconds(delay);
        PlayOne(_spall, vol);
        if (Random.value < 0.5f) { yield return new WaitForSeconds(Random.Range(0.25f, 0.5f)); PlayOne(_spall, vol * 0.55f); }   // 굴러다니는 파편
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
