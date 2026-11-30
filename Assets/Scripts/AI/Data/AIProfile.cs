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
    [Tooltip("손상·파괴된 부품을 승무원이 고침 (플레이어와 같은 시간). 순서: 공격 부품 → 승무원 교대 → 기동 부품 → 나머지")]
    public bool crewRepairs = false;
}