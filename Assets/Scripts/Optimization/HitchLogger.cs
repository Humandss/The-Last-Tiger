using UnityEngine;

/// <summary>
/// 끊김 기록 (에디터·개발 빌드에서만): 한 프레임이 70ms를 넘으면 Player.log에 한 줄 남김.
///  - GC: 그 프레임에 가비지 정리가 돌았는지 (돌았으면 메모리 할당이 원인)
///  - 상황: 해치 안/밖, 확대 중인지, 렌더 해상도, 메모리
/// 10초마다 평균 fps와 끊김 횟수도 한 줄 남김. 노트북에서 "툭툭 끊김"의 원인을 찾으려고 넣음.
/// </summary>
public class HitchLogger : MonoBehaviour
{
    private const float HitchMs = 70f;
    private int _gc0, _frames, _hitches;
    private float _t, _worst;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!Application.isEditor && !Debug.isDebugBuild) return;
        if (FindObjectOfType<HitchLogger>() != null) return;
        var go = new GameObject("HitchLogger");
        DontDestroyOnLoad(go);
        go.AddComponent<HitchLogger>();
    }

    private void Start() => _gc0 = System.GC.CollectionCount(0);

    private void Update()
    {
        float ms = Time.unscaledDeltaTime * 1000f;
        int gc = System.GC.CollectionCount(0);
        bool gcRan = gc != _gc0;
        _gc0 = gc;
        _frames++; _t += Time.unscaledDeltaTime;
        if (ms > _worst) _worst = ms;

        // 씬 로딩 직후 몇 초는 무거운 게 정상이라 빼고
        if (ms > HitchMs && Time.timeSinceLevelLoad > 3f && !SceneFadeIn.Loading)
        {
            _hitches++;
            var cc = CameraController.cameraInstance;
            float fov = cc != null && cc.Cam != null ? cc.Cam.fieldOfView : 0f;
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Debug.Log($"[Hitch] {ms:0}ms  t={Time.timeSinceLevelLoad:0.0}s  GC {(gcRan ? "돌았음" : "없음")}  " +
                      $"해치 {(CommanderHatch.Inside01 > 0.5f ? "안" : "밖")}  FOV {fov:0}  렌더 {(urp != null ? urp.renderScale : 1f):0.00}  " +
                      $"힙 {System.GC.GetTotalMemory(false) / 1048576}MB");
        }

        if (_t >= 10f)
        {
            Debug.Log($"[Hitch] 10초 평균 {_frames / _t:0}fps, 최악 {_worst:0}ms, 끊김 {_hitches}번");
            _t = 0f; _frames = 0; _hitches = 0; _worst = 0f;
        }
    }
}
