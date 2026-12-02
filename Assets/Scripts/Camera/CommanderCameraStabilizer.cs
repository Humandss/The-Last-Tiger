using UnityEngine;

/// <summary>
/// 전차장 카메라 떨림 방지.
///
/// 카메라를 해치(큐폴라)처럼 포탑 회전축에서 떨어진 곳에 달면, 포수가 목표를 추적하며 포탑을 매 프레임
/// 조금씩 고쳐 돌리는 미세한 흔들림이 "지렛대"처럼 커져 카메라 위치가 좌우로 덜덜 떨린다.
/// 이 컴포넌트는 카메라 '위치'만 차체(hull) 기준 좌표에서 부드럽게 따라가게 한다.
///  - 전차가 달리는 움직임은 차체 기준이라 그대로 즉시 따라감 (지연 없음)
///  - 포탑 회전으로 생기는 위치 변화만 smoothTime만큼 부드럽게
///  - 회전(시선·흔들림·반동)은 건드리지 않음
/// GameFlowBootstrap이 게임 씬의 전차장 카메라에 자동으로 붙인다.
/// </summary>
[DefaultExecutionOrder(9000)]   // 카메라·포탑이 다 움직인 뒤, 1인칭 몸(10000)보다는 먼저
public class CommanderCameraStabilizer : MonoBehaviour
{
    [SerializeField] private float smoothTime = 0.07f;      // 클수록 부드럽지만 포탑을 크게 돌릴 때 살짝 늦게 따라옴
    [SerializeField] private float snapDistance = 1.5f;     // 이보다 크게 벌어지면(리셋·순간이동) 바로 맞춤

    private Transform _hull;
    private Vector3 _localOffset;        // 부모 기준 카메라 원래 위치
    private Vector3 _smoothed, _vel;     // 차체 기준 좌표
    private bool _init;

    /// <summary>해치 안으로 들어가면 눈이 내려가는 높이 (CommanderHatch가 정함, 차체 위쪽 기준)</summary>
    public static float HatchDrop;

    private void Start()
    {
        _localOffset = transform.localPosition;
        var gunner = FindAnyObjectByType<GunnerController>();
        _hull = gunner != null && gunner.HullTransform != null ? gunner.HullTransform : transform.root;
    }

    private void LateUpdate()
    {
        if (_hull == null || transform.parent == null) return;

        Vector3 targetWorld = transform.parent.TransformPoint(_localOffset) - _hull.up * HatchDrop;
        Vector3 targetLocal = _hull.InverseTransformPoint(targetWorld);

        // 해치 안: 늦게 따라가지 않고 포탑에 딱 붙임. 실내 모형(큐폴라·관측창)은 포탑에 붙어 있어서, 카메라만 늦게 따라가면
        // 시점을 돌릴 때(눈 위치도 조금 움직임) 큐폴라가 출렁이며 따라다니는 것처럼 보였음 (프레임이 높은 빌드에서 더 심함)
        bool inside = CommanderHatch.Inside01 > 0.3f;
        if (!_init || inside || (targetLocal - _smoothed).sqrMagnitude > snapDistance * snapDistance)
        {
            _smoothed = targetLocal; _vel = Vector3.zero; _init = true;
        }
        else
        {
            _smoothed = Vector3.SmoothDamp(_smoothed, targetLocal, ref _vel, smoothTime, Mathf.Infinity, Time.deltaTime);
        }

        transform.position = _hull.TransformPoint(_smoothed);
    }
}
