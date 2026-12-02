using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// 게임 씬 시작 때(작전 명령서·교범이 떠 있는 검은 화면 동안) 무거운 것들을 미리 만들어 둠 → 전투 중 처음 쓸 때 끊기지 않게.
///  ① 코드로 만드는 이펙트 (포구 화염, 도탄 불꽃·흙, 기관총, 유폭·화재, 실내 피격·연기)의 재질·파티클
///  ② 씬의 프리팹 이펙트(폭발·화재·연기·포탄 등)를 풀에 꺼진 채로 몇 개씩 만들어 둠
///  ③ 이펙트들을 카메라 앞에 보이지 않을 만큼 흐리게 한 번 그려 셰이더를 그래픽카드에 올려 둠 (+ 로드된 셰이더 전부 준비)
///  ④ 비명·귀울림·실내 피격음·장전음·무전 음성 같은 소리를 메모리에 미리 올림
///  ⑤ 빌드에서는 일반 로그에 스택 트레이스를 붙이지 않음 (로그가 몰릴 때 끊기는 원인)
/// 프레임마다 조금씩 나눠서 함 (한 번에 하면 그 순간 화면이 멈춤). GameFlowBootstrap이 붙임.
/// </summary>
public class GamePrewarm : MonoBehaviour
{
    [SerializeField] private int poolCountPerPrefab = 3;

    private static readonly string[] AudioFolders =
    {
        "Sound/CrewScream", "Sound/ShellShock", "Sound/Interior", "Sound/GroundHit", "Sound/GunReport",
        "Sound/Reload", "Voice/Crew"
    };

    /// <summary>미리 만들기가 끝났는지</summary>
    public static bool Done { get; private set; }

    private void Awake() => Done = false;

    private void Start()
    {
        if (!Application.isEditor) Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        Done = false;
        float t0 = Time.realtimeSinceStartup;
        yield return null;

        // ① 코드 이펙트
        Safe(() => MuzzleBlastFx.Prewarm());
        yield return null;
        Safe(() => RicochetSparks.Prewarm());
        yield return null;
        Safe(() => EnemyMgFx.Prewarm());
        yield return null;
        Safe(() => CookOffFx.Ready());
        yield return null;
        Safe(() => InteriorHitFx.Prewarm());
        Safe(() => { var s = FindObjectOfType<InteriorSmokeFx>(); if (s != null) s.Prewarm(); });
        yield return null;

        // ② 프리팹 이펙트 풀
        int pooled = 0;
        if (PoolManager.Instance != null)
        {
            foreach (var prefab in FindEffectPrefabs())
            {
                Safe(() => PoolManager.Instance.Prewarm(prefab, poolCountPerPrefab));
                pooled++;
                yield return null;
            }
        }

        // ③ 셰이더: 코드 이펙트를 카메라 앞에 거의 투명하게 한 번 그림 + 로드된 셰이더 준비
        DrawOnceInvisible();
        yield return null;
        yield return null;
        Safe(Shader.WarmupAllShaders);
        yield return null;

        // ④ 소리
        int clips = 0;
        foreach (var folder in AudioFolders)
        {
            AudioClip[] all = null;
            Safe(() => all = Resources.LoadAll<AudioClip>(folder));
            if (all == null) continue;
            foreach (var c in all)
            {
                if (c == null) continue;
                if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
                clips++;
            }
            yield return null;
        }

        Done = true;
        Debug.Log($"[Prewarm] 미리 만들기 끝: 프리팹 이펙트 {pooled}종 × {poolCountPerPrefab}, 소리 {clips}개, {Time.realtimeSinceStartup - t0:0.0}초");
    }

    /// <summary>씬 안 컴포넌트들이 들고 있는 이펙트 프리팹 (파티클이 든 프리팹만, 씬 오브젝트 제외)</summary>
    private static List<GameObject> FindEffectPrefabs()
    {
        var found = new HashSet<GameObject>();
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var mb in FindObjectsOfType<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            for (var type = mb.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (var f in type.GetFields(F | BindingFlags.DeclaredOnly))
                {
                    if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                    if (f.FieldType == typeof(GameObject)) Add(found, f.GetValue(mb) as GameObject);
                    else if (f.FieldType == typeof(GameObject[]) && f.GetValue(mb) is GameObject[] arr) foreach (var g in arr) Add(found, g);
                    else if (typeof(Component).IsAssignableFrom(f.FieldType) && f.GetValue(mb) is Component c && c != null) Add(found, c.gameObject);
                }
            }
        }
        return new List<GameObject>(found);
    }

    private static void Add(HashSet<GameObject> set, GameObject g)
    {
        if (g == null || g.scene.IsValid()) return;   // 씬 오브젝트가 아니라 프리팹만
        if (g.GetComponentInChildren<ParticleSystem>(true) == null) return;
        // 전차·사람 같은 큰 프리팹은 제외 (꺼진 복사본이 씬에 남으면 "꺼진 전차까지 찾는" 코드가 집어 갈 수 있음)
        if (g.GetComponentInChildren<ModuleManager>(true) != null || g.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>(true) != null
            || g.GetComponentInChildren<Animator>(true) != null || g.GetComponentInChildren<Camera>(true) != null) return;
        set.Add(g);
    }

    /// <summary>코드로 만든 파티클(DontDestroyOnLoad, 방출 꺼짐)마다 카메라 앞에 거의 투명한 입자 하나 → 셰이더가 실제로 한 번 그려짐</summary>
    private static void DrawOnceInvisible()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 p = cam.transform.position + cam.transform.forward * 3f;
        foreach (var ps in FindObjectsOfType<ParticleSystem>())
        {
            if (ps == null || ps.transform.parent != null || ps.emission.enabled || ps.main.playOnAwake) continue;
            if (ps.gameObject.scene.name != "DontDestroyOnLoad") continue;
            ps.Emit(new ParticleSystem.EmitParams
            {
                position = p, velocity = Vector3.zero, startSize = 0.01f, startLifetime = 0.05f,
                startColor = new Color(1f, 1f, 1f, 0.004f)
            }, 1);
        }
    }

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Debug.LogWarning($"[Prewarm] 건너뜀: {e.Message}"); }
    }
}
