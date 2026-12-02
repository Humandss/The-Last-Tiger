using UnityEngine;

[CreateAssetMenu(fileName = "AIProfile", menuName = "TankAI/AIProfile")]
public class AIProfile : ScriptableObject
{
    [Header("Detection")]
    public float detectionRange = 40f;      // 감지 거리
    public float fieldOfView = 90f;         // 시야각

    [Header("Combat")]
    public float preferredCombatRange = 25f; // 유지하려는 교전 거리
    public bool useLeadTarget = false;       // 선행 조준 여부
    public float reactionTime = 1.0f;        // 감지 후 반응 딜레이

    [Header("Movement")]
    public float flankingChance = 0f;        // 측면 우회 확률 
    public float retreatHpThreshold = 0.2f;  // 후퇴 시작 체력 비율

    [Header("Crew Swap")]
    public float crewSwapDelay = 5f;

    [Header("Fire")]
    public AmmoType preferredAmmo = AmmoType.AP;

    [Header("Crew Work (Normal 이상)")]
    [Tooltip("불이 나면 승무원이 끔 (플레이어와 같은 시간·횟수 제한)")]
    public bool crewFightsFire = false;
    [Tooltip("불 끄는 데 걸리는 시간(초). Easy 8, Normal 6, Hard 4 (플레이어 승무원 4)")]
    public float fireSuppressSeconds = 10f;
    [Tooltip("손상·파괴된 부품을 승무원이 고침 (플레이어와 같은 시간). 순서: 공격 부품 → 승무원 교대 → 기동 부품 → 나머지")]
    public bool crewRepairs = false;

    [Header("Gunnery (포수 실력)")]
    [Tooltip("처음 표적을 잡았을 때 거리 눈대중 오차 (±%). 1000m에서 10%면 100m 틀림 → 첫 발이 표적 위로 넘어가거나 앞 땅에 떨어짐")]
    public float rangeErrorPercent = 9f;
    [Tooltip("표적을 계속 보고 있으면 거리 오차가 이 시간(초)마다 절반으로 줄어듦 (거리를 다시 재는 속도)")]
    public float rangeLearnTime = 6f;
    [Tooltip("한 발 쏠 때마다 떨어진 곳을 보고 남은 거리 오차를 이만큼(0~1) 고침")]
    public float correctionPerShot = 0.6f;
    [Tooltip("포의 탄착 분산 배율 (1 = 기본, 클수록 흩어짐)")]
    public float dispersionMul = 1.1f;
}