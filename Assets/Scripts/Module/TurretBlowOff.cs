using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TurretBlowOff : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private Transform turretRoot;
    [SerializeField] private LayerMask groundMask;

    [Header("Launch")]
    [SerializeField] private float upSpeed = 14f;
    [SerializeField] private float outSpeed = 10f;
    [SerializeField] private float outSpeedRandom = 2.5f;
    [SerializeField] private float gravity = 18f;        
    [SerializeField] private float maxFlightTime = 6f;

    [Header("Spin")]
    [SerializeField] private Vector3 spinDegPerSec = new Vector3(80f, 260f, 40f);
    [SerializeField] private float spinDamp = 0.92f;       //  착지 후 회전 감쇠

    [Header("Ground / Impact")]
    [SerializeField] private float groundRayHeight = 2.0f;
    [SerializeField] private float groundRayLen = 8.0f;

    [SerializeField, Range(0f, 0.6f)] private float bounce = 0.18f; 
    [SerializeField] private float impactLoss = 0.55f;     

    [Header("Slide")]
    [SerializeField] private float groundFriction = 6.0f;  
    [SerializeField] private float stopSpeed = 0.25f;      

    private bool flying;
    private bool grounded;
    private Vector3 vel;
    private Vector3 spin;
    private float life;

    public void BlowOff(Vector3 explosionWorldPos)
    {
        
        if (flying) return;
        if (!turretRoot) return;
        // 같은 포탑에 이 부품이 둘 붙은 전차가 있음 (T-34-85·IS-2: 탄약고 둘이 각자 하나씩) → 두 번째 탄약고가 터지면
        // 이미 날아가는 포탑을 공중에서 다시 순간이동시키고 충돌 상자를 하나 더 붙여 어색하게 굴렀음. 이미 날아갔으면 무시
        if (turretRoot.Find("BlowOffCollider") != null) { flying = true; return; }

        _hullRoot = turretRoot.root != turretRoot ? turretRoot.root : null;   // 떼기 전에 차체 기억 (처음 잠깐 차체와 안 부딪히게)
        turretRoot.SetParent(null, true);

        foreach (var mb in turretRoot.GetComponentsInChildren<MonoBehaviour>(true))
        {

            if (mb == this) continue;
            mb.enabled = false;
        }

        Vector3 outDir = (turretRoot.position - explosionWorldPos);
        outDir.y = 0f;
        outDir = (outDir.sqrMagnitude > 0.0001f) ? outDir.normalized : turretRoot.forward;

        float outRand = Random.Range(-outSpeedRandom, outSpeedRandom);
        vel = Vector3.up * upSpeed + outDir * (outSpeed + outRand);

        //  시작 박힘 방지: 더 과감히 밖으로/위로 빼기
        turretRoot.position += Vector3.up * 0.9f + outDir * 1.8f;

        //  스핀도 약간 랜덤
        spin = new Vector3(
        Random.Range(80f, 200f),
        Random.Range(250f, 700f),
        Random.Range(40f, 160f)
         );

        flying = true;
        grounded = false;
        life = 0f;

        // 실제 물리로 날림: 상자 충돌체 + 강체 → 땅·차체·건물에 부딪혀 구르다 자연스럽게 멈춤
        // (예전: 땅 높이를 레이로 직접 계산 → 땅을 못 찾으면 6초 뒤 공중에 멈춤, 착지해도 기준점만 땅에 맞춰 떠 있거나 파묻혔음)
        if (StartPhysics(explosionWorldPos)) return;

      

    }
    
    // ── 물리 방식 ─────────────────────────────
    private Rigidbody _rb;
    private readonly List<Collider> _ignored = new List<Collider>();
    private Collider _box;
    private Transform _hullRoot;

    private bool StartPhysics(Vector3 explosionWorldPos)
    {
        // 포탑 겉모양의 크기 (포탑 좌표) — 실내 모형(레이어 30)·파티클은 빼고
        Bounds lb = default; bool any = false;
        foreach (var r in turretRoot.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.gameObject.layer == 30 || !r.enabled) continue;
            Bounds wb = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 l = turretRoot.InverseTransformPoint(c);
                if (!any) { lb = new Bounds(l, Vector3.zero); any = true; } else lb.Encapsulate(l);
            }
        }
        if (!any) return false;
        // 포신까지 다 넣으면 상자가 길쭉해져 이상하게 서므로 포탑 몸통 쪽으로 줄임 (앞뒤 최대 3.2m)
        // 포신 쪽 = 회전축(원점)에서 더 멀리 뻗은 쪽을 잘라냄 (예전엔 상자 가운데 위치로 방향을 정해 가끔 포탑 몸통 쪽을 잘랐음)
        Vector3 sc = turretRoot.lossyScale;
        float zMax = 3.2f / Mathf.Max(1e-4f, Mathf.Abs(sc.z));
        float yMin = 0.6f / Mathf.Max(1e-4f, Mathf.Abs(sc.y)), yMax = 1.4f / Mathf.Max(1e-4f, Mathf.Abs(sc.y));
        if (lb.size.z > zMax)
        {
            Vector3 mn = lb.min, mx = lb.max;
            if (mx.z > -mn.z) mx.z = mn.z + zMax; else mn.z = mx.z - zMax;
            lb.SetMinMax(mn, mx);
        }
        Vector3 size = lb.size;
        size.y = Mathf.Clamp(size.y, yMin, yMax);

        // 원래 충돌체(비볼록 메시)는 강체에 못 씀 → 끄고 상자 하나로
        foreach (var c in turretRoot.GetComponentsInChildren<Collider>()) c.enabled = false;
        var boxGo = new GameObject("BlowOffCollider") { layer = 0 };
        boxGo.transform.SetParent(turretRoot, false);
        var box = boxGo.AddComponent<BoxCollider>();
        box.center = lb.center;
        box.size = size;   // 포탑 좌표 그대로 (포탑 배율이 곱해짐)
        _box = box;

        _rb = turretRoot.GetComponent<Rigidbody>();
        if (_rb == null) _rb = turretRoot.gameObject.AddComponent<Rigidbody>();
        _rb.isKinematic = false;
        _rb.mass = 11000f;            // 티거 포탑 약 11톤
        _rb.drag = 0.02f; _rb.angularDrag = 1.6f;   // 묵직하게: 공중에서 덜 돌고
        // 안 튀고 잘 안 미끄러지게 (쇳덩이가 흙에 쿵 박힘)
        box.material = new PhysicMaterial("TurretHeavy") { bounciness = 0f, bounceCombine = PhysicMaterialCombine.Minimum, dynamicFriction = 0.9f, staticFriction = 1f, frictionCombine = PhysicMaterialCombine.Maximum };
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        _rb.velocity = vel;
        _rb.angularVelocity = turretRoot.TransformDirection(spin * Mathf.Deg2Rad * 0.2f);   // 천천히 기울며 넘어가게 (팽이처럼 돌지 않게)

        // 처음 잠깐은 자기 차체와 부딪히지 않게 (빠져나오기 전에 튕겨 나가는 것 방지)
        _ignored.Clear();
        Transform hullRoot = _hullRoot;
        if (hullRoot != null)
            foreach (var c in hullRoot.GetComponentsInChildren<Collider>())
                if (c != null && c.enabled && !c.isTrigger) { Physics.IgnoreCollision(box, c, true); _ignored.Add(c); }
        StartCoroutine(PhysicsLife());
        StartCoroutine(Smolder());
        return true;
    }

    [Header("묵직함 / 연기")]
    [SerializeField] private float extraGravity = 1.1f;      // 중력에 더할 배수 (1.1 → 2.1g: 빨리 떨어져 묵직해 보임)
    [SerializeField] private float smokeSeconds = 45f;

    private void FixedUpdate()
    {
        if (_rb != null && !_rb.isKinematic) _rb.AddForce(Physics.gravity * extraGravity, ForceMode.Acceleration);
    }

    /// <summary>날아가는 동안 불씨·검은 연기 꼬리, 떨어진 뒤엔 뚫린 링에서 검은 연기가 오래 피어오름</summary>
    private IEnumerator Smolder()
    {
        float t = 0f, next = 0f;
        while (t < smokeSeconds && turretRoot != null)
        {
            t += Time.deltaTime;
            if (t >= next)
            {
                bool air = t < 2.5f;
                next = t + (air ? 0.05f : Mathf.Lerp(0.12f, 0.5f, t / smokeSeconds));
                Vector3 p = _box != null ? _box.bounds.center : turretRoot.position;
                float density = air ? 1f : Mathf.Lerp(0.9f, 0.2f, t / smokeSeconds);
                CookOffFx.FireSmoke(p - Vector3.up * 0.8f, Vector3.up, density);   // FireSmoke가 위로 0.8m 올려서 뿜음 → 포탑 한가운데에서
                if (air || Random.value < 0.15f * (1f - t / smokeSeconds)) CookOffFx.FireEmber(p, Vector3.up, air ? 5f : 2.5f);
            }
            yield return null;
        }
    }

    private IEnumerator PhysicsLife()
    {
        yield return new WaitForSeconds(0.8f);
        foreach (var c in _ignored) if (c != null && _box != null) Physics.IgnoreCollision(_box, c, false);   // 이제 차체 위에 떨어지면 걸침
        float t = 0f, still = 0f;
        while (_rb != null && t < 20f)
        {
            t += Time.deltaTime;
            still = _rb.velocity.sqrMagnitude < 0.04f && _rb.angularVelocity.sqrMagnitude < 0.01f ? still + Time.deltaTime : 0f;
            if (still > 1.5f) break;
            yield return null;
        }
        if (_rb != null) { _rb.isKinematic = true; _rb.interpolation = RigidbodyInterpolation.None; }   // 멈췄으면 고정 (물리 계산 끔)
        flying = false;
    }

    private void Update()
    {
        if (_rb != null) return;   // 물리 방식이면 아래의 옛 계산은 쓰지 않음
        if (!flying || !turretRoot) return;

      //  Debug.Log($"flying={flying} grounded={grounded} spinMag={spin.magnitude:0.0} vel={vel}");

        float dt = Time.deltaTime;
        life += dt;

        // 회전(공중/지상 둘 다 적용하되, 지상에서 감쇠됨)
        turretRoot.Rotate(spin * dt, Space.Self);
        if (grounded) spin *= Mathf.Pow(spinDamp, dt * 60f); // 프레임레이트 독립 감쇠

        // 중력(공중일 때만 강하게, 지상에서는 y속도 0 유지)
        if (!grounded)
            vel += Vector3.down * gravity * dt;

        Vector3 nextPos = turretRoot.position + vel * dt;
        float groundEps = 0.05f;
        // 바닥 체크
        if (TryGetGroundY(nextPos, out float groundY))
        {
            if (nextPos.y <= groundY + groundEps)
            {
                nextPos.y = groundY;

                if (!grounded)
                {
                    //  첫 착지(임팩트)
                    grounded = true;

                    // 수직 속도는 반사(바운스), 수평은 손실
                    float vy = vel.y;
                    vel.y = Mathf.Abs(vy) * bounce;

                    Vector3 horizontal = new Vector3(vel.x, 0f, vel.z);
                    horizontal *= (1f - impactLoss);
                    vel.x = horizontal.x;
                    vel.z = horizontal.z;

                    // 착지 순간 "쿵" 느낌: y는 거의 안 튀게 하고 싶으면 bounce를 0.05~0.12로
                    // 좀 더 박력은 impactLoss를 0.6~0.75로
                }
                else
                {
                    // 지상 슬라이드(마찰)
                    Vector3 h = new Vector3(vel.x, 0f, vel.z);
                    float spd = h.magnitude;

                    if (spd > 1e-4f)
                    {
                        float decel = groundFriction * dt;
                        float newSpd = Mathf.Max(0f, spd - decel);
                        h = (newSpd > 0f) ? h.normalized * newSpd : Vector3.zero;
                        vel.x = h.x;
                        vel.z = h.z;
                    }

                    // y는 바닥에 붙게
                    vel.y = 0f;

                    //거의 멈췄으면 종료
                    if (new Vector3(vel.x, 0f, vel.z).magnitude <= stopSpeed && vel.y <= 0.01f)
                    {
                        flying = false;
                        vel = Vector3.zero;
                        return;
                    }
                }
            }
            else
            {
                // 공중
                grounded = false;
            }
        }

        turretRoot.position = nextPos;

        if (life >= maxFlightTime)
        {
            flying = false;
            vel = Vector3.zero;
        }
    }

    private bool TryGetGroundY(Vector3 at, out float y)
    {
        Vector3 rayStart = new Vector3(at.x, at.y + groundRayHeight, at.z);
        if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, groundRayLen, groundMask, QueryTriggerInteraction.Ignore))
        {
            y = hit.point.y;
            return true;
        }
        y = at.y;
        return false;
    }
}
