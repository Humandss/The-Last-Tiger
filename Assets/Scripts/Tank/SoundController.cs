using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class SoundController : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] protected AudioSource normalSource;
    [SerializeField] protected AudioSource loopSource;
    [SerializeField] private float normalSourceMinDist = 200f;
    [SerializeField] private float normalSourceMaxDist = 3000f;

    [Header("Turret Traverse")]
    [SerializeField] private AudioSource turretAudioSource;
    [SerializeField] private AudioClip turretMovingClip;
    [SerializeField] private float fadeSpeed = 3f;
    [SerializeField] private float targetVolume = 1f;

    [Header("Gun Fire")]
    [SerializeField] private AudioClip[] gunFireClip;
    [SerializeField] private float gunFireVolume = 1f;

    [Header("Ammo Rack")]
    [SerializeField] private AudioClip[] ammoPop;
    [SerializeField] private float ammoPopVolume = 1.0f;
    [SerializeField] private AudioClip[] ammoExplosion;
    [SerializeField] private float ammoExplosionVolume = 1.0f;

    [Header("Fire Effect")]
    [SerializeField] private AudioClip fireLoopClip;
    [SerializeField] private float fireLoopVolume = 1f;
    private AudioSource fireLoopSource;

    private bool isMoving = false;

    public void IsTurretMoving(bool isMoving) => SetTurretMoving(isMoving);
    public void PlayGunFireClips()
    {
        float cal = GunCaliber;
        var set = cal > 0f ? GunReport.Get(cal) : null;
        // IS-2(122mm): 본체도 큰 포 소리로 (해치 안의 내 전차는 그대로)
        AudioClip[] body = CurrentGunFireClips;
        if (set != null && set.Body != null && UseSpeedOfSound) body = set.Body;
        PlayEffectSounds(body, gunFireVolume);
        if (set != null) PlayGunEchoes(set);
    }

    // ── 포성 메아리 층 ─────────────────────────────
    private float _gunCaliber = -1f;
    /// <summary>이 전차 주포 구경(mm). 철갑탄 정보에서 읽음, 못 찾으면 0</summary>
    protected float GunCaliber
    {
        get
        {
            if (_gunCaliber >= 0f) return _gunCaliber;
            var fc = GetComponent<FireController>();
            if (fc == null) fc = GetComponentInChildren<FireController>(true);
            if (fc == null) fc = GetComponentInParent<FireController>();
            var sh = fc != null && fc.APShellPrefab != null ? fc.APShellPrefab.Shell : null;
            _gunCaliber = sh != null ? sh.caliber : 0f;
            return _gunCaliber;
        }
    }

    /// <summary>해치 안에서 바깥 울림이 얼마나 들리는지 (내 전차만 0.35)</summary>
    protected virtual float EchoMuffle => 1f;

    private void PlayGunEchoes(GunReport.Set set)
    {
        if (normalSource == null) return;
        float baseDelay = UseSpeedOfSound && PoolManager.Instance != null ? PoolManager.Instance.GetSoundDelay(transform.position) : 0f;
        // 거리 (멀수록 울림이 주가 됨)
        float dist = 0f;
        var cam = Camera.main;
        if (cam != null && UseSpeedOfSound) dist = Vector3.Distance(cam.transform.position, transform.position);
        float far01 = Mathf.Clamp01(dist / 1500f);
        float m = EchoMuffle;
        float vMid = Mathf.Lerp(0.55f, 0.9f, far01) * m * gunFireVolume;
        float vFar = Mathf.Lerp(0.4f, 1f, far01) * m * gunFireVolume;
        var mid = GunReport.Pick(set.Mid);
        var far = GunReport.Pick(set.Far);
        if (mid != null) StartCoroutine(CoPlayDelayed(mid, vMid, baseDelay + Random.Range(0.04f, 0.12f)));
        if (far != null) StartCoroutine(CoPlayDelayed(far, vFar, baseDelay + Random.Range(0.25f, 0.6f)));
    }

    /// <summary>지금 쓸 주포 발사음 (플레이어는 해치 안에 있으면 전차 안에서 듣는 소리)</summary>
    protected virtual AudioClip[] CurrentGunFireClips => gunFireClip;
    /// <summary>지금 쓸 포탑 선회음</summary>
    protected virtual AudioClip CurrentTurretClip => turretMovingClip;
    public void PlayAmmoExplosion() => PlayEffectSounds(ammoExplosion, ammoExplosionVolume);
    public void PlayAmmoPop() => PlayEffectSounds(ammoPop, ammoPopVolume);
    public void PlayFire() => StartFireLoop();
    public void StopFire() => StopFireLoop();

    private void StartFireLoop()
    {
        if (fireLoopSource == null)
            fireLoopSource = EnsureSourceExists(null, "Audio_FireLoop");

        if (fireLoopSource == null || fireLoopClip == null) return;
        if (fireLoopSource.isPlaying) return;
        fireLoopSource.clip   = fireLoopClip;
        fireLoopSource.loop   = true;
        fireLoopSource.volume = fireLoopVolume;
        if (!UseSpeedOfSound) fireLoopSource.spatialBlend = 1f;
        fireLoopSource.Play();
    }

    private void StopFireLoop()
    {
        if (fireLoopSource != null && fireLoopSource.isPlaying)
            fireLoopSource.Stop();
    }

    protected virtual void Awake()
    {
        EnsureDedicatedAudioSources();

        if (UseSpeedOfSound)
        {
            // 적 전차: 멀어도 작아서 안 들리지 않게, 대신 먹먹해지며 멀리서 들리는 느낌 (DistantAudio)
            DistantAudio.Apply(normalSource, normalSourceMaxDist);
            DistantAudio.ApplyNear(fireLoopSource);   // 불타는 소리는 가까이서만
        }
        else
        {
            normalSource.spatialBlend = 1f;
            normalSource.rolloffMode  = AudioRolloffMode.Logarithmic;
            normalSource.minDistance  = normalSourceMinDist;
            normalSource.maxDistance  = normalSourceMaxDist;
        }

        turretAudioSource.clip = turretMovingClip;
        turretAudioSource.loop = true;
        turretAudioSource.volume = 0f;
        turretAudioSource.Play();
    }

    protected virtual void Update()
    {
        // 포탑 선회음 바꾸기 (해치 안/밖): 소리가 거의 꺼져 있을 때만 바꿔서 툭 끊기지 않게
        AudioClip tc = CurrentTurretClip;
        if (tc != null && turretAudioSource.clip != tc && turretAudioSource.volume < 0.02f)
        {
            turretAudioSource.clip = tc;
            turretAudioSource.loop = true;
            turretAudioSource.Play();
        }
        float target = isMoving ? targetVolume : 0f;
        turretAudioSource.volume = Mathf.MoveTowards(
            turretAudioSource.volume, target, fadeSpeed * Time.deltaTime);
    }

    private void SetTurretMoving(bool moving)
    {
        isMoving = moving;
    }

    private void EnsureDedicatedAudioSources()
    {
        normalSource      = EnsureSourceExists(normalSource,      "Audio_Normal");
        loopSource        = EnsureSourceExists(loopSource,        "Audio_EngineLoop");
        turretAudioSource = EnsureSourceExists(turretAudioSource, "Audio_Turret");
        fireLoopSource    = EnsureSourceExists(fireLoopSource,    "Audio_FireLoop");
        fireLoopSource.loop = true;

        if (ReferenceEquals(loopSource, normalSource))
            loopSource = CreateDedicatedSource("Audio_EngineLoop_Auto", loopSource);

        if (ReferenceEquals(turretAudioSource, normalSource) || ReferenceEquals(turretAudioSource, loopSource))
            turretAudioSource = CreateDedicatedSource("Audio_Turret_Auto", turretAudioSource);

        if (loopSource != null)
            loopSource.loop = true;
    }

    private AudioSource EnsureSourceExists(AudioSource source, string childName)
    {
        if (source != null) return source;

        Transform child = transform.Find(childName);
        if (child == null)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            child = go.transform;
        }

        var src = child.GetComponent<AudioSource>();
        if (src == null) src = child.gameObject.AddComponent<AudioSource>();
        return src;
    }

    private AudioSource CreateDedicatedSource(string childName, AudioSource template)
    {
        Transform child = transform.Find(childName);
        if (child == null)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            child = go.transform;
        }

        var src = child.GetComponent<AudioSource>();
        if (src == null) src = child.gameObject.AddComponent<AudioSource>();

        if (template != null)
            CopyAudioSourceSettings(template, src);

        return src;
    }

    private static void CopyAudioSourceSettings(AudioSource from, AudioSource to)
    {
        to.outputAudioMixerGroup = from.outputAudioMixerGroup;
        to.mute = from.mute;
        to.bypassEffects = from.bypassEffects;
        to.bypassListenerEffects = from.bypassListenerEffects;
        to.bypassReverbZones = from.bypassReverbZones;
        to.playOnAwake = from.playOnAwake;
        to.loop = from.loop;
        to.priority = from.priority;
        to.volume = from.volume;
        to.pitch = from.pitch;
        to.panStereo = from.panStereo;
        to.spatialBlend = from.spatialBlend;
        to.reverbZoneMix = from.reverbZoneMix;
        to.dopplerLevel = from.dopplerLevel;
        to.spread = from.spread;
        to.minDistance = from.minDistance;
        to.maxDistance = from.maxDistance;
        to.rolloffMode = from.rolloffMode;
    }


    /// <summary>
    /// true: 음속 딜레이 적용 (적 탱크)
    /// false: 즉시 재생 (플레이어 - 딜레이 불필요)
    /// </summary>
    protected virtual bool UseSpeedOfSound => true;

    protected void PlayEffectSounds(AudioClip[] clips, float volume)
    {
        if (clips == null || clips.Length == 0 || normalSource == null) return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];

        if (UseSpeedOfSound && PoolManager.Instance != null)
        {
            float delay = PoolManager.Instance.GetSoundDelay(transform.position);
            if (delay < 0.02f)
                normalSource.PlayOneShot(clip, volume);
            else
                StartCoroutine(CoPlayDelayed(clip, volume, delay));
        }
        else
        {
            normalSource.PlayOneShot(clip, volume);
        }
    }

    private IEnumerator CoPlayDelayed(AudioClip clip, float volume, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (normalSource != null)
            normalSource.PlayOneShot(clip, volume);
    }
}
