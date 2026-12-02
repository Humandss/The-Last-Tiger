using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 게임 씬 시작 때 무거운 설정을 가볍게 바꿈 (보이는 차이는 거의 없게). GameFlowBootstrap이 붙임.
///  - 지형: 나무는 1.8km까지만 (5km였음. 교전은 1.5km 안, 그 너머는 안개),
///    지형 그림자는 한쪽 면만 (양면이었음)
/// 씬 파일은 건드리지 않음 → 에디터에서 지형을 손봐도 그대로이고, 이 컴포넌트를 빼면 원래대로.
/// </summary>
public class RuntimePerformanceTuner : MonoBehaviour
{
    [SerializeField] private float treeDistance = 1800f;
    [SerializeField] private float treeBillboardDistance = 60f;

    private void Start()
    {
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null) continue;
            // GPU 인스턴싱은 켜지 않음: 씬 지형이 인스턴싱 꺼진 채로 빌드되면 빌드에서 인스턴싱용 지형 셰이더가 빠짐
            //  (Graphics 설정 '쓰지 않는 인스턴싱 변형 제거') → 실행 중에 켜면 빌드에서 지형이 통째로 안 보임 (노트북 빌드에서 발생)
            t.treeDistance = Mathf.Min(t.treeDistance, treeDistance);
            t.treeBillboardDistance = Mathf.Max(t.treeBillboardDistance, treeBillboardDistance);
            t.shadowCastingMode = ShadowCastingMode.On;
            Debug.Log($"[Perf] 지형 {t.name}: 나무 {t.treeDistance:0}m까지 (2D 나무판은 {t.treeBillboardDistance:0}m부터), 그림자 한쪽 면");
        }
    }
}
