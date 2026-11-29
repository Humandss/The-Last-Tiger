using UnityEngine;

/// <summary>
/// 맵 소품(집·차량·흙 둑 등)의 관통 성질. 포탄은 장갑·지면이 아닌 콜라이더를 "오브젝트"로 보고
/// 통과한 두께 × penCostPerMeter 만큼 관통력을 잃는데(BallisticManager.HandleObjectPenetration),
/// 소품 콜라이더는 속이 꽉 찬 덩어리라 집 한 채가 6m 두께의 통나무로 계산됨 → 재질에 맞게 비율을 곱해 줌.
///  예) 통나무집 0.1 (실제로는 벽 두 겹 ≈ 0.5m 나무), 트럭 0.15 (얇은 철판), 흙 둑 1 (그대로), 벽돌 0.3
/// metal = false면 맞았을 때 쇳소리("깡") 대신 흙·나무에 박히는 소리.
/// </summary>
public class PenetrableProp : MonoBehaviour
{
    [Tooltip("관통 비용 배율. 1 = 통과 두께 그대로, 0.1 = 속이 거의 빈 얇은 구조물")]
    [Range(0f, 3f)] public float costMultiplier = 1f;
    [Tooltip("쇠로 된 물체인지 (피격음: 쇠 = 깡, 아니면 퍽)")]
    public bool metal = false;
}
