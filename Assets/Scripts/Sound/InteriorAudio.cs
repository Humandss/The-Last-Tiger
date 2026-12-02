using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전차장이 해치 안으로 들어갔을 때의 소리 (CommanderHatch.Inside01에 따라 섞음):
///  - 엔진: 바깥에서 듣는 티거 엔진 소리(EXT)마다 같은 자리에 안에서 듣는 소리(INT) 짝을 하나씩 만들어 같은 음높이·위치로 함께 틀고,
///    안으로 들어갈수록 EXT를 줄이고 INT를 키움 (Resources/Sound/Interior/SW_Panzer_VI_engine_INT_*)
///  - 주포·포탑 선회음: PlayerTankSoundController가 안에 있을 때 INT 소리를 씀 (Fire88 / TurretLoop)
///  - 바깥 소리(포탄·폭발·주변 전투·다른 전차): 저역 통과 필터로 먹먹하게. 내 전차 소리와 승무원 음성·무전은 그대로
/// 원래 소리 코드가 매 프레임 볼륨·필터를 정하는 경우에도 겹쳐 줄어들지 않게, 내가 마지막에 넣은 값과 비교해 원래 값을 따로 기억함.
/// </summary>
[DefaultExecutionOrder(10002)]
public class InteriorAudio : MonoBehaviour
{
    public static AudioClip[] Fire88 { get; private set; }
    public static AudioClip TurretLoop { get; private set; }

    [SerializeField] private float insideCutoff = 800f;   // 안에서 들리는 바깥 소리의 고음 한계(Hz)
    [SerializeField] private float interiorEngineGain = 1f;
    [SerializeField] private float exteriorEngineLeft = 0.12f;   // 안에서도 남는 바깥 엔진 소리 (전차 밖에서 울리는 웅웅거림)

    private static readonly Dictionary<string, string> EngineMap = new Dictionary<string, string>
    {
        { "SW_Panzer_VI_engine_EXT_idle_01", "SW_Panzer_VI_engine_INT_idle_01" },
        { "SW_Panzer_VI_engine_EXT_RPM_low_01", "SW_Panzer_VI_engine_INT_RPM_low_01" },
        { "SW_Panzer_VI_engine_EXT_RPM_speed_01", "SW_Panzer_VI_engine_INT_speed_01" },
        { "SW_Panzer_VI_engine_EXT_throttle_01", "SW_Panzer_VI_engine_INT_throttle_01" },
    };
    private static readonly string[] KeepClear = { "voice", "radio", "crew", "subtitle", "ui", "bgm", "music", "brief", "hatch", "interior" };

    private class Twin { public AudioSource src, twin; public float lastSet = -1f, baseVol; }
    private class Muffle { public AudioLowPassFilter f; public bool added; public float lastSet = -1f, baseCut = 22000f; }

    private readonly Dictionary<string, AudioClip> _intClips = new Dictionary<string, AudioClip>();
    private static readonly Dictionary<string, AudioClip> _pickCache = new Dictionary<string, AudioClip>();

    /// <summary>
    /// 한 번 울리는 소리(시동·엔진 고장·시동 실패 등)를 고를 때: 해치 안이면 이름의 _EXT_를 _INT_로 바꾼 안쪽 녹음
    /// (Resources/Sound/Interior)이 있으면 그것을, 없거나 밖이면 원래 소리를 돌려줌
    /// </summary>
    public static AudioClip Pick(AudioClip ext)
    {
        if (ext == null || CommanderHatch.Inside01 < 0.5f || !ext.name.Contains("_EXT_")) return ext;
        string n = ext.name.Replace("_EXT_", "_INT_");
        if (!_pickCache.TryGetValue(n, out var c)) { c = Resources.Load<AudioClip>("Sound/Interior/" + n); _pickCache[n] = c; }
        return c != null ? c : ext;
    }
    private readonly Dictionary<AudioSource, Twin> _twins = new Dictionary<AudioSource, Twin>();
    private readonly Dictionary<AudioSource, Muffle> _muffles = new Dictionary<AudioSource, Muffle>();
    private PlayerTankSoundController _player;
    private Transform _playerRoot;
    private float _nextScan;

    private void Awake()
    {
        foreach (var kv in EngineMap)
        {
            var c = Resources.Load<AudioClip>("Sound/Interior/" + kv.Value);
            if (c != null) _intClips[kv.Key] = c;
        }
        var fire = new List<AudioClip>();
        for (int i = 1; i <= 4; i++) { var c = Resources.Load<AudioClip>("Sound/Interior/88mm_cannon_body_INT_0" + i); if (c != null) fire.Add(c); }
        Fire88 = fire.Count > 0 ? fire.ToArray() : null;
        TurretLoop = Resources.Load<AudioClip>("Sound/Interior/turret_traverse_loop_INT_01");
        if (_intClips.Count == 0) Debug.LogWarning("[InteriorAudio] Resources/Sound/Interior에 안쪽 엔진 소리가 없습니다 (Squad 44 묶음에서 꺼내야 함).");
    }

    private void OnDestroy()
    {
        foreach (var t in _twins.Values) if (t.twin != null) Destroy(t.twin.gameObject);
        foreach (var kv in _muffles) if (kv.Value.f != null && kv.Value.added) Destroy(kv.Value.f);
        Fire88 = null; TurretLoop = null; _pickCache.Clear();
    }

    private void LateUpdate()
    {
        float inside = Mathf.SmoothStep(0f, 1f, CommanderHatch.Inside01);
        if (_player == null)
        {
            _player = FindAnyObjectByType<PlayerTankSoundController>();
            _playerRoot = _player != null ? _player.transform.root : null;
        }
        if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.3f; Scan(); }

        UpdateEngine(inside);
        UpdateMuffle(inside);
    }

    // ── 새 소리 찾기 ────────────────────────────────
    private void Scan()
    {
        if (_player != null)
            foreach (var s in _player.GetComponentsInChildren<AudioSource>(true))
                if (!_twins.ContainsKey(s) && !s.name.EndsWith("_INT")) _twins[s] = new Twin { src = s };
        // 내 전차 소리 가운데 바깥에서 나는 것(이름 끝 "_Ext": 엔진 증기, 스치는 포탄)은 안에서 먹먹하게
        if (_playerRoot != null)
            foreach (var s in _playerRoot.GetComponentsInChildren<AudioSource>(true))
                if (s.name.EndsWith("_Ext") && !_muffles.ContainsKey(s)) AddMuffle(s);

        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (s == null || _muffles.ContainsKey(s)) continue;
            if (_playerRoot != null && s.transform.IsChildOf(_playerRoot)) continue;   // 내 전차 소리
            if (s.GetComponentInParent<Canvas>() != null) continue;                     // 화면 UI 소리
            string n = (s.name + " " + s.transform.root.name).ToLowerInvariant();
            bool keep = false;
            foreach (var w in KeepClear) if (n.Contains(w)) { keep = true; break; }
            if (keep) continue;
            AddMuffle(s);
        }
    }

    private void AddMuffle(AudioSource s)
    {
        var f = s.GetComponent<AudioLowPassFilter>();
        var m = new Muffle();
        if (f == null) { f = s.gameObject.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 22000f; f.enabled = false; m.added = true; }
        else m.baseCut = f.cutoffFrequency;
        m.f = f;
        _muffles[s] = m;
    }

    // ── 엔진: EXT ↔ INT 짝 ───────────────────────────
    private void UpdateEngine(float inside)
    {
        foreach (var t in _twins.Values)
        {
            var s = t.src;
            if (s == null) continue;
            AudioClip intClip = null;
            if (s.clip != null) _intClips.TryGetValue(s.clip.name, out intClip);
            if (intClip == null)
            {
                if (t.twin != null && t.twin.isPlaying) t.twin.Stop();
                if (t.lastSet >= 0f) { s.volume = t.baseVol; t.lastSet = -1f; }   // 짝이 없어졌으면 원래 볼륨으로
                continue;
            }

            // 원래 코드가 이번 프레임에 볼륨을 새로 정했으면 그 값이 기준, 아니면 지난번 기준 그대로
            if (t.lastSet < 0f || !Mathf.Approximately(s.volume, t.lastSet)) t.baseVol = s.volume;
            float ext = Mathf.Lerp(1f, exteriorEngineLeft, inside);
            s.volume = t.baseVol * ext;
            t.lastSet = s.volume;

            if (t.twin == null) { t.twin = MakeTwin(s); s.priority = 0; }   // 내 엔진은 늘 들려야 함: 우선순위 최고 (소리가 32개 넘게 겹치면 낮은 것부터 꺼짐)
            var tw = t.twin;
            if (inside <= 0.001f || !s.isPlaying)
            {
                if (tw.isPlaying) tw.Stop();
                continue;
            }
            tw.pitch = s.pitch;
            tw.volume = t.baseVol * inside * interiorEngineGain;
            if (tw.clip != intClip || !tw.isPlaying)
            {
                tw.clip = intClip;
                tw.loop = s.loop;
                float len = Mathf.Max(0.01f, intClip.length - 0.05f);
                tw.time = s.clip != null ? Mathf.Repeat(s.time / Mathf.Max(0.01f, s.clip.length) * intClip.length, len) : 0f;
                tw.Play();
            }
        }
    }

    private static AudioSource MakeTwin(AudioSource s)
    {
        var go = new GameObject(s.name + "_INT");
        go.transform.SetParent(s.transform, false);
        var tw = go.AddComponent<AudioSource>();
        tw.playOnAwake = false;
        tw.outputAudioMixerGroup = s.outputAudioMixerGroup;
        tw.spatialBlend = s.spatialBlend;
        tw.rolloffMode = s.rolloffMode;
        tw.minDistance = s.minDistance;
        tw.maxDistance = s.maxDistance;
        tw.dopplerLevel = 0f;
        tw.priority = 0;   // 실내 엔진은 동시 재생 수가 넘쳐도 꺼지지 않게 (기관총·포성이 많을 때 엔진이 뚝 끊기던 원인)
        tw.spread = s.spread;
        return tw;
    }

    // ── 바깥 소리 먹먹하게 ───────────────────────────
    private void UpdateMuffle(float inside)
    {
        float ours = Mathf.Lerp(22000f, insideCutoff, Mathf.Pow(inside, 0.7f));
        List<AudioSource> dead = null;
        foreach (var kv in _muffles)
        {
            var m = kv.Value;
            if (kv.Key == null || m.f == null) { (dead ??= new List<AudioSource>()).Add(kv.Key); continue; }
            // 다른 코드(멀리서 들리는 소리 DistantAudio 등)가 이 필터를 쓰고 있으면 그 값을 기준으로 더 낮춤
            if (m.lastSet >= 0f && !Mathf.Approximately(m.f.cutoffFrequency, m.lastSet)) m.baseCut = m.f.cutoffFrequency;
            float want = Mathf.Min(m.baseCut, ours);
            m.f.cutoffFrequency = want;
            m.lastSet = want;
            if (m.added) m.f.enabled = inside > 0.001f;
        }
        if (dead != null) foreach (var d in dead) _muffles.Remove(d);
    }
}
