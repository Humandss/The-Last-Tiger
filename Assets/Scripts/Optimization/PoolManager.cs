using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PoolManager : MonoBehaviour
{
    public static PoolManager Instance { get; private set; }

    // ── GameObject Pool ─────────────────────────────────────

    [SerializeField] private bool isExpandable = true;

    private readonly Dictionary<GameObject, Queue<GameObject>> prefabToPool
        = new Dictionary<GameObject, Queue<GameObject>>();

    private readonly Dictionary<GameObject, GameObject> instanceToPrefab
        = new Dictionary<GameObject, GameObject>();

    // ── Sound Pool ──────────────────────────────────────────

    [Header("Sound Pool")]
    [SerializeField] private int soundPoolInitialSize = 16;
    [SerializeField] private int soundPoolMaxSize = 32;

    [Header("Speed of Sound")]
    [SerializeField] private float speedOfSound  = 343f;   // m/s
    [SerializeField] private float maxSoundDelay = 5f;     // 너무 먼 거리 딜레이 상한 (초)
    [SerializeField] private float minSoundDelay = 0.02f;  // 이 미만은 즉시 재생 (약 7m)

    private readonly Queue<AudioSource> soundPool = new Queue<AudioSource>();
    private readonly Queue<AudioSource> activeSounds = new Queue<AudioSource>();
    private readonly Dictionary<AudioSource, Coroutine> soundCoroutines = new Dictionary<AudioSource, Coroutine>();

    private AudioListener _listener;

    // ── 초기화 ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        for (int i = 0; i < soundPoolInitialSize; i++)
            soundPool.Enqueue(CreateAudioSource());

        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => _listener = null;
    }

    // ── Sound Pool API ──────────────────────────────────────

    /// <param name="range">들리는 거리 종류: Far(포성·폭발, 멀리까지) / Impact(장갑 피격, 1~2km) / Short(도탄 등, 200m)</param>
    public void PlaySound(AudioClip clip, Vector3 position, float volume = 1f, DistantAudio.Range range = DistantAudio.Range.Far)
    {
        if (clip == null) return;

        float delay = CalcSoundDelay(position);

        if (delay < minSoundDelay)
        {
            // 즉시 재생 — AudioSource 바로 할당
            PlayImmediate(clip, position, volume, range);
        }
        else
        {
            // 딜레이 중에는 AudioSource를 점유하지 않음
            // → evict(강제 반환)로 소리가 취소되는 문제 방지
            StartCoroutine(CoPlayDelayed(clip, position, volume, delay, range));
        }
    }

    private IEnumerator CoPlayDelayed(AudioClip clip, Vector3 position, float volume, float delay, DistantAudio.Range range)
    {
        yield return new WaitForSeconds(delay);
        PlayImmediate(clip, position, volume, range);
    }

    private void PlayImmediate(AudioClip clip, Vector3 position, float volume, DistantAudio.Range range)
    {
        AudioSource source = GetAudioSource();
        if (source == null) return;
        DistantAudio.Configure(source, range);

        source.transform.position = position;
        source.clip   = clip;
        source.volume = volume;
        source.gameObject.SetActive(true);
        source.Play();
        activeSounds.Enqueue(source);

        Coroutine coroutine = StartCoroutine(CoReturnSound(source, clip.length));
        soundCoroutines[source] = coroutine;
    }

    /// <summary>
    /// 외부에서 음속 딜레이만 계산할 때 사용 (SoundController 등)
    /// </summary>
    public float GetSoundDelay(Vector3 worldPos)
    {
        if (_listener == null)
            _listener = FindAnyObjectByType<AudioListener>();

        if (_listener == null) return 0f;

        float dist = Vector3.Distance(worldPos, _listener.transform.position);
        return Mathf.Clamp(dist / speedOfSound, 0f, maxSoundDelay);
    }

    private float CalcSoundDelay(Vector3 worldPos) => GetSoundDelay(worldPos);

    private AudioSource GetAudioSource()
    {
        if (soundPool.Count > 0)
            return soundPool.Dequeue();

        if (activeSounds.Count < soundPoolMaxSize)
            return CreateAudioSource();

        // 버젯 초과 시 가장 오래된 활성 소스를 강제 회수
        AudioSource oldest = activeSounds.Dequeue();
        if (soundCoroutines.TryGetValue(oldest, out var coroutine))
        {
            StopCoroutine(coroutine);
            soundCoroutines.Remove(oldest);
        }
        oldest.Stop();
        oldest.clip = null;
        return oldest;
    }

    private AudioSource CreateAudioSource()
    {
        GameObject obj = new GameObject("PooledAudioSource");
        obj.transform.SetParent(transform);
        AudioSource source = obj.AddComponent<AudioSource>();
        DistantAudio.Apply(source);   // 포탄 착탄·폭발: 3D 방향 + 완만한 감쇠 + 거리 따라 먹먹하게
        obj.SetActive(false);
        return source;
    }

    private IEnumerator CoReturnSound(AudioSource source, float duration)
    {
        yield return new WaitForSeconds(duration);
        source.Stop();
        source.clip = null;
        source.gameObject.SetActive(false);
        soundCoroutines.Remove(source);
        soundPool.Enqueue(source);
    }

    // ── GameObject Pool API ─────────────────────────────────

    // 꺼낼 때마다 +1. 늦게 도착한 ReturnDelayed가 "이미 다시 꺼내 쓰는 중인" 오브젝트를 돌려보내는 버그 방지
    private readonly Dictionary<GameObject, int> spawnGeneration = new Dictionary<GameObject, int>();

    /// <summary>현재 몇 번째로 꺼내 쓰는 중인지 (EffectFader 등이 늦은 반납을 막을 때 사용)</summary>
    public int GetGeneration(GameObject instance)
        => instance != null && spawnGeneration.TryGetValue(instance, out int g) ? g : 0;

    public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null)
        {
            Debug.LogError($"[PoolManager.Spawn] prefab is NULL");
            return null;
        }

        if (!prefabToPool.TryGetValue(prefab, out var queue))
        {
            queue = new Queue<GameObject>();
            prefabToPool.Add(prefab, queue);
        }

        while (queue.Count > 0 && queue.Peek() == null) queue.Dequeue();   // 씬이 바뀌며 파괴된 것은 버림

        GameObject obj;
        if (queue.Count > 0)
        {
            obj = queue.Dequeue();
        }
        else
        {
            if (!isExpandable)
            {
                Debug.LogWarning($"[PoolManager.Spawn] {prefab.name} pool is not expandable.");
                return null;
            }
            obj = CreateInstance(prefab);
        }

        obj.transform.SetPositionAndRotation(position, rotation);
        spawnGeneration[obj] = GetGeneration(obj) + 1;
        obj.SetActive(true);
        return obj;
    }

    public void Return(GameObject instance)
    {
        if (instance == null) return;

        if (!instanceToPrefab.TryGetValue(instance, out var prefab))
        {
            Debug.LogWarning("[PoolManager.Return] Unknown instance, destroying.");
            Destroy(instance);
            return;
        }

        if (!prefabToPool.TryGetValue(prefab, out var queue))
        {
            queue = new Queue<GameObject>();
            prefabToPool.Add(prefab, queue);
        }

        // 이미 반납된(꺼져 있는) 오브젝트를 또 넣으면 큐에 두 번 들어가 두 이펙트가 한 오브젝트를 나눠 쓰게 됨
        if (!instance.activeSelf) return;

        instance.SetActive(false);
        queue.Enqueue(instance);
    }

    public void ReturnDelayed(GameObject instance, float delay)
    {
        if (instance == null) return;
        StartCoroutine(CoReturnDelayed(instance, delay, GetGeneration(instance)));
    }

    /// <summary>
    /// 미리 꺼진 채로 만들어 풀에 넣어 둠 (처음 쓸 때 Instantiate로 멈칫하지 않게). 꺼진 부모 아래에서 만들어
    /// Awake·소리·파티클이 미리 돌지 않음. 이미 그만큼 있으면 더 만들지 않음.
    /// </summary>
    public void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null) return;
        if (!prefabToPool.TryGetValue(prefab, out var queue)) { queue = new Queue<GameObject>(); prefabToPool.Add(prefab, queue); }
        if (_prewarmHolder == null) { _prewarmHolder = new GameObject("PoolPrewarmHolder"); _prewarmHolder.SetActive(false); }
        for (int i = queue.Count; i < count; i++)
        {
            var obj = Instantiate(prefab, _prewarmHolder.transform);
            obj.SetActive(false);
            obj.transform.SetParent(null, false);
            instanceToPrefab[obj] = prefab;
            queue.Enqueue(obj);
        }
    }
    private GameObject _prewarmHolder;

    private GameObject CreateInstance(GameObject prefab)
    {
        GameObject obj = Instantiate(prefab);
        instanceToPrefab[obj] = prefab;
        return obj;
    }

    private IEnumerator CoReturnDelayed(GameObject instance, float delay, int generation)
    {
        yield return new WaitForSeconds(delay);
        if (instance == null) yield break;
        if (GetGeneration(instance) != generation) yield break;   // 그 사이 다시 꺼내 쓰는 중 → 돌려보내지 않음
        Return(instance);
    }
}
