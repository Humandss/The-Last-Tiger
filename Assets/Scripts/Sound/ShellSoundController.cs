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

    // 땅 착탄음: Resources/Sound/GroundHit (soil_*, debris_*, he_ground_*). 없으면 장갑 피격음으로 대신
    private AudioClip[] _soil, _debris, _heGround;
    private bool _groundLoaded;

    /// <summary>
    /// 땅에 맞았을 때: 철갑탄은 흙을 파고드는 "퍽" + 흙·돌 떨어지는 "후두둑", 고폭탄은 짧은 폭발 + 흙 튀는 소리. 쇳소리 없음
    /// </summary>
    public void PlayGroundHit(Vector3 pos, bool highExplosive)
    {
        LoadGround();
        if (highExplosive && _heGround.Length > 0)
        {
            PlayRandom(_heGround, pos, explosionVolume, DistantAudio.Range.Far);
            if (_debris.Length > 0) StartCoroutine(PlayLater(_debris, pos, hitVolume * 0.6f, 0.15f));
            return;
        }
        if (_soil.Length == 0) { PlayHit(pos); return; }
        PlayRandom(_soil, pos, hitVolume, DistantAudio.Range.Ground);
        if (_debris.Length > 0) StartCoroutine(PlayLater(_debris, pos, hitVolume * 0.5f, 0.12f));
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
