using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전차 궤도·바퀴 굴리기 (WW2 Armed Forces 에셋 구조: *_Track_L/R 메시, *_Wheels_L/R 아래 바퀴·유동륜·기동륜).
///
/// 실제 움직임으로 좌우 궤도 속도를 계산한다 (앞뒤 속도 ± 회전 속도 × 반폭).
///  - 위치·회전 변화량으로 재기 때문에 물리로 움직이는 플레이어 티거, kinematic인 AI T-34 모두 동작
///  - 제자리 선회 때는 좌우 궤도가 반대로 돈다
/// 궤도: 재질 텍스처를 U 방향으로 흘림 (에셋 데모 Scroll_Track과 같은 축). 바퀴: 로컬 X축 회전 (Roll_Wheels와 같은 축).
/// 방향이 반대로 보이면 trackDirection / wheelDirection을 -1로, 속도가 안 맞으면 trackUvPerMeter를 조절.
/// TankTrackAutoAttach가 씬의 전차(ModuleManager)에 자동으로 붙인다.
/// </summary>
public class TankTrackAnimator : MonoBehaviour
{
    [SerializeField] private float trackDirection = 1f;
    [SerializeField] private float wheelDirection = 1f;
    [Tooltip("1m 이동할 때 텍스처 오프셋 변화량. 0이면 궤도 길이로 자동 추정")]
    [SerializeField] private float trackUvPerMeter = 0f;
    [SerializeField] private float speedSmoothing = 10f;

    private class Side
    {
        public Renderer track; public Material mat; public float uv;
        public readonly List<(Transform t, float radius)> wheels = new List<(Transform, float)>();
        public float speed;
    }
    private readonly Side _l = new Side(), _r = new Side();
    private float _halfWidth = 1.4f;
    private float _uvPerMeter = 0.5f;
    private Vector3 _prevPos;
    private float _prevYaw;
    private bool _ready;

    private void Start()
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.EndsWith("Track_L")) _l.track = r;
            else if (r.name.EndsWith("Track_R")) _r.track = r;
        }
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name.EndsWith("Wheels_L")) CollectWheels(t, _l);
            else if (t.name.EndsWith("Wheels_R")) CollectWheels(t, _r);
        }
        if (_l.track == null && _r.track == null && _l.wheels.Count == 0 && _r.wheels.Count == 0) { enabled = false; return; }

        foreach (var s in new[] { _l, _r })
            if (s.track != null) s.mat = s.track.material;   // 인스턴스 (좌우 따로 흐르게)

        // 반폭: 좌우 궤도 중심 사이 거리의 절반
        if (_l.track != null && _r.track != null)
            _halfWidth = Mathf.Max(0.3f, Vector3.Distance(_l.track.bounds.center, _r.track.bounds.center) * 0.5f);

        // 궤도 한 바퀴 길이로 UV 속도 추정 (텍스처가 한 바퀴에 한 번 감긴다고 가정, 타일링 반영)
        if (trackUvPerMeter > 0f) _uvPerMeter = trackUvPerMeter;
        else if (_l.track != null)
        {
            Vector3 size = transform.InverseTransformVector(_l.track.bounds.size);
            float loop = 2f * (Mathf.Abs(size.z) + Mathf.Abs(size.y));
            float tiling = _l.mat != null ? Mathf.Max(0.01f, _l.mat.mainTextureScale.x) : 1f;
            _uvPerMeter = tiling / Mathf.Max(0.5f, loop);
        }

        _prevPos = transform.position;
        _prevYaw = transform.eulerAngles.y;
        _ready = true;
    }

    private static void CollectWheels(Transform parent, Side side)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            var mf = c.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            float radius = mf.sharedMesh.bounds.size.y * 0.5f * Mathf.Abs(c.lossyScale.y);
            if (radius < 0.01f) continue;
            side.wheels.Add((c, radius));
        }
    }

    private void LateUpdate()
    {
        if (!_ready) return;
        float dt = Time.deltaTime;
        if (dt <= 1e-5f) return;

        Vector3 pos = transform.position;
        float yaw = transform.eulerAngles.y;
        float forwardSpeed = Vector3.Dot(pos - _prevPos, transform.forward) / dt;
        float yawRate = Mathf.DeltaAngle(_prevYaw, yaw) * Mathf.Deg2Rad / dt;   // + = 오른쪽으로 돎
        _prevPos = pos; _prevYaw = yaw;

        if (Mathf.Abs(forwardSpeed) > 40f) forwardSpeed = 0f;   // 순간이동·리스폰 무시
        float k = 1f - Mathf.Exp(-speedSmoothing * dt);
        _l.speed = Mathf.Lerp(_l.speed, forwardSpeed + yawRate * _halfWidth, k);   // 오른쪽으로 돌면 왼쪽 궤도가 더 빨리
        _r.speed = Mathf.Lerp(_r.speed, forwardSpeed - yawRate * _halfWidth, k);

        Roll(_l, dt);
        Roll(_r, dt);
    }

    private void Roll(Side s, float dt)
    {
        if (Mathf.Abs(s.speed) < 0.01f) return;
        float dist = s.speed * dt;
        if (s.mat != null)
        {
            s.uv = Mathf.Repeat(s.uv + dist * _uvPerMeter * trackDirection, 1f);
            var off = s.mat.mainTextureOffset;
            s.mat.mainTextureOffset = new Vector2(s.uv, off.y);
        }
        foreach (var (t, radius) in s.wheels)
            if (t != null) t.Rotate(dist / radius * Mathf.Rad2Deg * wheelDirection, 0f, 0f, Space.Self);
    }

    private void OnDestroy()
    {
        if (_l.mat != null) Destroy(_l.mat);
        if (_r.mat != null) Destroy(_r.mat);
    }
}
