using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class TankAIDriver : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private DriverController driver;
    [SerializeField] private NavMeshAgent agent;
    [SerializeField] private NavMeshObstacle wreckObstacle; // 격파 시에만 사용

    [Header("Settings")]
    [SerializeField] private float arrivalRadius = 1.5f;
    [SerializeField] private float angleToMove = 25f;
    [SerializeField] private float pivotThreshold = 60f;

    [Header("Speed Multiplier")]
    [SerializeField, Range(0f, 1f)] private float speedMultiplier = 1f;

    private bool hasDestination = false;
    private bool driverDead = false;
    private bool isReversing = false;
    private Vector3 reverseDir;

    private void Update()
    {
        if (driverDead) return;
        if (agent == null || !agent.enabled) return;

        if (isReversing)
        {
            UpdateReverseInput();
            return;
        }

        if (!hasDestination) return;
        if (!agent.isOnNavMesh) return;

        UpdateDetour();
        if (!agent.hasPath) return;

        UpdateAIInput();
    }

    private void UpdateAIInput()
    {
        Vector3 nextPoint = agent.steeringTarget;
        Vector3 dir = nextPoint - transform.position;
        dir.y = 0f;

        if (dir.sqrMagnitude < 1e-4f)
        {
            driver.SetInput(0f, 0f, 0f);
            return;
        }

        float angle = Vector3.SignedAngle(transform.forward, dir.normalized, Vector3.up);
        float absAngle = Mathf.Abs(angle);

        float throttle;
        float steer;
        float pivot;

        if (absAngle > pivotThreshold)
        {
            throttle = 0f;
            steer = 0f;
            pivot = Mathf.Sign(angle);
        }
        else if (absAngle > angleToMove)
        {
            throttle = 0.5f * speedMultiplier;
            steer = Mathf.Clamp(angle / 45f, -1f, 1f);
            pivot = 0f;
        }
        else
        {
            throttle = 1f * speedMultiplier;
            steer = Mathf.Clamp(angle / 45f, -1f, 1f);
            pivot = 0f;
        }

        driver.SetInput(throttle, steer, pivot);
        agent.nextPosition = transform.position;
    }

    private void UpdateReverseInput()
    {
        Vector3 backward = -transform.forward;
        float angle = Vector3.SignedAngle(backward, reverseDir, Vector3.up);
        float steer = Mathf.Clamp(angle / 45f, -1f, 1f);
        driver.SetInput(-1f, steer, 0f);
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.nextPosition = transform.position;   // 후진 뒤 길찾기가 엉뚱한 자리에서 시작하지 않게
    }

    public void SetReverseDestination(Vector3 awayFrom)
    {
        isReversing = true;
        hasDestination = false;

        if (agent != null && agent.enabled)
            agent.isStopped = false;

        Vector3 dir = transform.position - awayFrom;
        dir.y = 0f;
        reverseDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -transform.forward;
    }

    // ── 다른 전차에 막혔을 때 돌아가기 ─────────────────────────
    // 전차끼리는 서로 통과하지 못함 (DriverController가 앞의 전차를 확인해 멈춤).
    // 1.2초 넘게 막혀 있으면: 막은 전차의 반대쪽 옆(가운데면 오른쪽)으로 9m·앞으로 4m 비켜난 지점을 잠깐 목적지로 삼아 돌아감.
    // 그 지점에 닿거나 6초가 지나면 원래 목적지로 다시 감. 서로 마주 본 두 대는 각자 오른쪽으로 비켜 지나가게 됨
    private float blockedTime, detourUntil;
    private bool detouring;
    private Vector3 detourPoint, finalDest;

    private void UpdateDetour()
    {
        blockedTime = driver.BlockedByTank ? blockedTime + Time.deltaTime : Mathf.Max(0f, blockedTime - Time.deltaTime * 2f);

        if (detouring)
        {
            Vector3 d = detourPoint - transform.position; d.y = 0f;
            if (Time.time >= detourUntil || d.sqrMagnitude < 16f)
            {
                detouring = false;
                agent.SetDestination(finalDest);
            }
            return;
        }

        if (blockedTime < 1.2f) return;
        blockedTime = 0f;
        Vector3 toBlocker = driver.BlockerPosition - transform.position;
        float side = Vector3.Dot(toBlocker, transform.right) > 0.3f ? -1f : 1f;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            Vector3 want = transform.position + transform.right * (side * 9f) + transform.forward * 4f;
            if (NavMesh.SamplePosition(want, out var hit, 6f, NavMesh.AllAreas))
            {
                detourPoint = hit.position;
                detouring = true;
                detourUntil = Time.time + 6f;
                agent.SetDestination(detourPoint);
                return;
            }
            side = -side;      // 그쪽이 막혀 있으면 반대쪽
        }
    }

    public void SetDestination(Vector3 dest)
    {
        isReversing = false;
        hasDestination = true;
        finalDest = dest;

        if (agent == null || !agent.enabled)
        {
            hasDestination = false;
            return;
        }

        agent.isStopped = false;

        if (!agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out var selfHit, 8f, NavMesh.AllAreas))
                agent.Warp(selfHit.position);
            else
            {
                hasDestination = false;
                return;
            }
        }

        if (NavMesh.SamplePosition(dest, out var destHit, 8f, NavMesh.AllAreas)) finalDest = destHit.position;
        if (detouring) return;                 // 돌아가는 중에는 그 지점을 유지 (끝나면 finalDest로 다시 감)
        agent.SetDestination(finalDest);
    }

    public void Stop()
    {
        isReversing = false;
        hasDestination = false;
        detouring = false; blockedTime = 0f;
        driver.SetInput(0f, 0f, 0f);

        // Agent를 끄지 않고 isStopped=true로 유지
        // → RVO(로컬 회피)에 정지 장애물로 계속 참여함
        if (agent != null && agent.enabled && agent.isOnNavMesh)
            agent.isStopped = true;
    }

    public void SetDriverDead()
    {
        driverDead = true;
        driver.SetInput(0f, 0f, 0f);

        // 격파 시: Agent 비활성 → NavMeshObstacle(carving)으로 교체
        if (agent != null)
            agent.enabled = false;

        if (wreckObstacle != null)
            wreckObstacle.enabled = true;
    }

    public void SetSpeedMultiplier(float mul) => speedMultiplier = Mathf.Clamp01(mul);

    public bool IsArrived()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return false;
        if (agent.pathPending)
            return false;
        if (!agent.hasPath)
            return false;

        return agent.remainingDistance < arrivalRadius;
    }
}
