using System.Collections;
using System.Collections.Generic;
using Unity.Burst.CompilerServices;
using UnityEngine;

public class ShellSoundController : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;

    [Header("Sounds")]
    [SerializeField] private AudioClip[] hitClips;
    [SerializeField] private AudioClip[] ricochetClips;
    [SerializeField] private AudioClip[] explosionClips;

    [Header("Volume")]
    [SerializeField] private float hitVolume = 1f;
    [SerializeField] private float ricochetVolume = 1f;
    [SerializeField] private float explosionVolume = 1f;
    [SerializeField] private float fireVolume = 1f;

    // 땅 착탄음: Resources/Sound/GroundHit
    //  - ps_ap_close/mid/far_*, ps_he_close/mid/far_*, ps_debris_* : 거리별로 따로 녹음된 대구경탄 착탄음 (있으면 이쪽을 씀)
    //  - soil_*, debris_*, he_ground_* : 예전 소리 (위 파일이 없을 때 대신)
    //  둘 다 없으면 장갑 피격음으로 대신
    private AudioClip[] _soil, _debris, _heGround;
    private AudioClip[] _apClose, _apMid, _apFar, _heClose, _heMid, _heFar, _psDebris;
    private bool _groundLoaded;
    private static Transform _listener;

    private const float CloseRange = 80f, MidRange = 350f;   // 듣는 사람과의 거리로 가까운·중간·먼 녹음을 고름

    /// <summary>
    /// 땅에 맞았을 때: 철갑탄은 흙을 파고드는 "퍽" + 흙·돌 떨어지는 "후두둑", 고폭탄은 폭발 + 흙 튀는 소리. 쇳소리 없음.
    /// 듣는 거리에 따라 가까운·중간·먼 녹음 중에서 고름 (멀수록 둔하고 울림이 긴 소리). 흙 떨어지는 소리는 멀면 생략
    /// </summary>
    public void PlayGroundHit(Vector3 pos, bool highExplosive)
    {
        LoadGround();
        float d = ListenerDistance(pos);

        if (highExplosive)
        {
            AudioClip[] he = ByDistance(d, _heClose, _heMid, _heFar);
            if (he == null && _heGround.Length > 0) he = _heGround;
            if (he != null)
            {
                PlayRandom(he, pos, explosionVolume, DistantAudio.Range.Far);
                PlayDebris(pos, d, hitVolume * 0.6f, 0.15f);
                return;
            }
        }

        AudioClip[] ap = ByDistance(d, _apClose, _apMid, _apFar);
        if (ap == null && _soil.Length > 0) ap = _soil;
        if (ap == null) { PlayHit(pos); return; }
        PlayRandom(ap, pos, hitVolume, DistantAudio.Range.Ground);
        PlayDebris(pos, d, hitVolume * 0.5f, 0.12f);
    }

    /// <summary>흙·돌이 후두둑 떨어지는 소리: 중간 거리 안에서만</summary>
    private void PlayDebris(Vector3 pos, float distance, float volume, float delay)
    {
        if (distance > MidRange) return;
        AudioClip[] clips = _psDebris.Length > 0 ? _psDebris : _debris;
        if (clips.Length > 0) StartCoroutine(PlayLater(clips, pos, volume, delay));
    }

    /// <summary>거리에 맞는 녹음 묶음. 그 거리 것이 없으면 가장 가까운 다른 묶음, 전부 없으면 null</summary>
    private static AudioClip[] ByDistance(float d, AudioClip[] close, AudioClip[] mid, AudioClip[] far)
    {
        AudioClip[] a = d < CloseRange ? close : d < MidRange ? mid : far;
        AudioClip[] b = d < CloseRange ? mid : d < MidRange ? close : mid;
        AudioClip[] c = d < CloseRange ? far : d < MidRange ? far : close;
        if (a != null && a.Length > 0) return a;
        if (b != null && b.Length > 0) return b;
        if (c != null && c.Length > 0) return c;
        return null;
    }

    private static float ListenerDistance(Vector3 pos)
    {
        if (_listener == null || !_listener.gameObject.activeInHierarchy)
        {
            var l = FindFirstObjectByType<AudioListener>();
            _listener = l != null ? l.transform : (Camera.main != null ? Camera.main.transform : null);
        }
        return _listener != null ? Vector3.Distance(_listener.position, pos) : 0f;
    }

    private IEnumerator PlayLater(AudioClip[] clips, Vector3 pos, float volume, float delay)
    {
        yield return new WaitForSeconds(delay);
        PlayRandom(clips, pos, volume, DistantAudio.Range.Ground);
    }

    private void LoadGround()
    {
        if (_groundLoaded) return;
        _groundLoaded = true;
        _soil = Load("soil_"); _debris = Load("debris_"); _heGround = Load("he_ground_");
        _apClose = Load("ps_ap_close_"); _apMid = Load("ps_ap_mid_"); _apFar = Load("ps_ap_far_");
        _heClose = Load("ps_he_close_"); _heMid = Load("ps_he_mid_"); _heFar = Load("ps_he_far_");
        _psDebris = Load("ps_debris_");
    }

    private static AudioClip[] Load(string prefix)
    {
        var list = new List<AudioClip>();
        foreach (var c in Resources.LoadAll<AudioClip>("Sound/GroundHit")) if (c.name.StartsWith(prefix)) list.Add(c);
        return list.ToArray();
    }

    // 장갑 피격("깡")은 1~2km까지 작고 둔하게, 도탄은 200m 안에서만 (DistantAudio)
    public void PlayHit(Vector3 pos) => PlayRandom(hitClips, pos, hitVolume, DistantAudio.Range.Impact);
    public void PlayRicochet(Vector3 pos) => PlayRandom(ricochetClips, pos, ricochetVolume, DistantAudio.Range.Short);

    private void PlayRandom(AudioClip[] clips, Vector3 pos, float volume, DistantAudio.Range range)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        PoolManager.Instance.PlaySound(clip, pos, volume, range);
    }


}
