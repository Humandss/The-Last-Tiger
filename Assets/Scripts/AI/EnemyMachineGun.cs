using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 전차의 기관총 두 정 (소련 DT 7.62mm, 분당 약 600발). TankAIController가 붙임.
///  - 동축 DT(포 옆, 포탑과 함께 돎): 포가 플레이어 쪽을 보고 있으면 쏨. 사수 = 포수
///  - 차체 DT(앞 장갑 볼 마운트, 무전수): 차체가 플레이어 쪽(좌우 ±25°)을 볼 때만 쏨
///  - 교전 중(우회 기동 중 포함)이고 플레이어가 사거리(1.3km) 안에서 보이면 가끔 짧게 연사.
///    전차장이 해치 밖이면 훨씬 자주·길게 전차장을 노리고, 해치 안이면 드물게 관측창을 노림. 달리며 쏘면 더 빗나감
///  - 총알: 포탄과 같은 탄도 시스템(BallisticManager, 7.62mm 탄 자료)으로 날아감 → 해치 밖 전차장에 맞으면 크게 다침,
///    장갑엔 막히거나 튕김(소리·불똥), 관측창 방탄유리엔 박혀 금이 감, 귀 옆을 지나가면 "딱"
///  - 예광탄은 네 발에 한 발, 총구 화염(Hovl), 사격음(가까이·중간·멀리), 오래 쏘면 총열에서 연기
///  - 그 기관총 부품(MachineGunModules)이 부서졌거나 사수가 죽었거나 전차가 격파되면 그 총은 멈춤
/// 소리: Resources/Sound/EnemyMG (Squad 44 묶음: 사격음 = 프랑스 Mac 24/29 — 소련 DT와 연사 속도가 비슷)
/// </summary>
public class EnemyMachineGun : MonoBehaviour
{
    private const float Range = 1300f;   // 교전 대부분이 0.9~1.5km라 900m로는 거의 안 쐈음 (DT도 1km 넘게 지역 사격)
    private const float Rpm = 600f;
    private const float MuzzleVelocity = 840f;
    private const float HullArcDeg = 25f;   // 차체 기관총 볼 마운트가 돌아가는 범위 (좌우)

    private class Gun
    {
        public string label, moduleName;
        public Transform muzzle;
        public bool hull;
        public ModuleDamageController module, gunner;
        public float burstTimer, shotTimer, heat, smokeAcc;
        public int burstLeft, shotNo;
        public Vector3 aimOffset;
    }

    private readonly List<Gun> _guns = new List<Gun>();
    private TankAIController _ai;
    private Transform _player;
    private ModuleManager _modules;
    private bool _dead, _canSee;
    private float _losTimer;

    private static AudioClip[] _body, _mid, _far;
    private AudioSource _src;

    private void Start()
    {
        _ai = GetComponent<TankAIController>();
        var p = GameObject.FindWithTag("Player");
        _player = p != null ? p.transform : null;
        // 총구 점: Muzzle_MG1 = 동축, MG2 = 차체 (없으면 주포 총구를 동축 자리로)
        Transform main = null, mg1 = null, mg2 = null;
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (!n.Contains("muzzle") || n.Contains("socket") || n.Contains("fx")) continue;
            if (n.Contains("mg1")) mg1 = t; else if (n.Contains("mg2")) mg2 = t;
            else if (!n.Contains("mg") && main == null) main = t;
        }
        var mods = GetComponentsInChildren<ModuleDamageController>(true);
        ModuleDamageController Crew(ModuleType ty) { foreach (var m in mods) if (m.Type == ty) return m; return null; }
        _guns.Add(new Gun { label = "동축", moduleName = MachineGunModules.CoaxName, muzzle = mg1 != null ? mg1 : main, gunner = Crew(ModuleType.Gunner), burstTimer = Random.Range(2f, 5f) });
        if (mg2 != null) _guns.Add(new Gun { label = "차체", moduleName = MachineGunModules.HullName, muzzle = mg2, hull = true, gunner = Crew(ModuleType.MachineGunner), burstTimer = Random.Range(3f, 7f) });
        _modules = GetComponent<ModuleManager>();
        if (_modules != null) _modules.OnTankDestroyed += OnDead;
        if (_body == null) { _body = Load("body"); _mid = Load("mid"); _far = Load("far"); }
        _src = gameObject.AddComponent<AudioSource>();
        _src.spatialBlend = 1f; _src.rolloffMode = AudioRolloffMode.Logarithmic; _src.minDistance = 30f; _src.maxDistance = 1500f; _src.dopplerLevel = 0f;
        foreach (var other in GetComponentsInChildren<AudioSource>(true))
            if (other != _src && other.outputAudioMixerGroup != null) { _src.outputAudioMixerGroup = other.outputAudioMixerGroup; break; }
    }

    private void OnDestroy() { if (_modules != null) _modules.OnTankDestroyed -= OnDead; }
    private void OnDead() => _dead = true;

    private static AudioClip[] Load(string prefix)
    {
        var l = new List<AudioClip>();
        for (int i = 1; i <= 30; i++) { var c = Resources.Load<AudioClip>($"Sound/EnemyMG/{prefix}_{i:00}"); if (c != null) l.Add(c); }
        return l.ToArray();
    }

    private Vector3 Origin(Gun g) => g.muzzle != null ? g.muzzle.position : transform.position + transform.up * 1.9f + transform.forward * 2.2f;

    // 진단: 교전 중인데 안 쏘면 이유를 가끔 기록
    private float _diagAt;
    private void Diag(string why)
    {
        if (Time.time < _diagAt) return;
        _diagAt = Time.time + 8f;
        Debug.Log($"[EnemyMG] {name}: 기관총 대기 — {why}");
    }

    private Vector3 Target()
    {
        var cc = CameraController.cameraInstance;
        if (cc != null && cc.Cam != null)
            return CommanderHatch.Exposure01 > 0.5f ? cc.Cam.transform.position - Vector3.up * 0.15f   // 해치 밖 전차장
                                                     : cc.Cam.transform.position;                       // 해치 안: 큐폴라 관측창
        return _player.position + Vector3.up * 2.4f;
    }

    private void Update()
    {
        foreach (var g in _guns) UpdateBarrelSmoke(g);
        if (_dead || _player == null || _ai == null || !_ai.InCombat) { foreach (var g in _guns) g.burstLeft = 0; return; }
        if (_bulletTemplate == null && BulletTemplate() == null) { Diag("총알 틀을 못 만듦 (FireController·철갑탄 없음)"); return; }
        if (BossCutscene.Active || IntroCutscene.Active) return;

        _losTimer -= Time.deltaTime;
        // 시야: 적 AI와 같은 판정(건물·나무·지형만 가림)
        if (_losTimer <= 0f) { _losTimer = 0.5f; _canSee = _ai.PlayerVisible; }
        if (!_canSee) { foreach (var g in _guns) g.burstLeft = 0; Diag("플레이어가 가려져 안 보임"); return; }

        foreach (var g in _guns) UpdateGun(g);
    }

    private void UpdateGun(Gun g)
    {
        if (g.module == null)
            foreach (var m in GetComponentsInChildren<ModuleDamageController>(true))
                if (m.Type == ModuleType.MachineGun && m.PartName == g.moduleName) { g.module = m; break; }
        if ((g.module != null && g.module.State == ModuleState.Destroyed) || (g.gunner != null && g.gunner.State == ModuleState.Destroyed)) { g.burstLeft = 0; return; }

        Vector3 o = Origin(g);
        float dist = Vector3.Distance(o, _player.position);
        if (dist > Range) { g.burstLeft = 0; Diag($"거리 {dist:0}m > {Range:0}m"); return; }
        if (g.hull)
        {
            // 차체 기관총은 볼 마운트라 차체 앞 ±25°만
            Vector3 up = transform.up;
            Vector3 to = Vector3.ProjectOnPlane(_player.position - transform.position, up);
            if (Vector3.Angle(Vector3.ProjectOnPlane(transform.forward, up), to) > HullArcDeg) { g.burstLeft = 0; return; }
        }

        float exposure = CommanderHatch.Exposure01;
        if (g.burstLeft <= 0)
        {
            g.burstTimer -= Time.deltaTime;
            if (g.burstTimer > 0f) return;
            // 다음 연사까지: 몸을 내밀고 있으면 1~4초, 안에 있으면 8~20초 (멀수록 덜 쏨)
            float far01 = Mathf.InverseLerp(300f, Range, dist);
            g.burstTimer = exposure > 0.5f ? Random.Range(1f, 4f) * Mathf.Lerp(1f, 1.8f, far01) : Random.Range(8f, 20f) * Mathf.Lerp(1f, 1.6f, far01);
            if (exposure <= 0.5f && Random.value > 0.5f) return;            // 안에 있으면 그나마도 반은 그냥 넘어감
            g.burstLeft = exposure > 0.5f ? Random.Range(8, 20) : Random.Range(4, 10);
            Debug.Log($"[EnemyMG] {name}: {g.label} 기관총 연사 {g.burstLeft}발 ({dist:0}m, {(exposure > 0.5f ? "해치 밖 전차장" : "관측창")} 노림)");
            // 연사마다 겨냥이 조금씩 빗나감 (거리에 비례, 첫 연사로 맞춰 감). 달리면서 쏘면 두 배로 빗나감
            g.aimOffset = Random.insideUnitSphere * (0.004f * dist * (_ai.IsMoving ? 2f : 1f));
            g.shotTimer = 0f;
        }

        g.shotTimer -= Time.deltaTime;
        while (g.burstLeft > 0 && g.shotTimer <= 0f)
        {
            g.shotTimer += 60f / Rpm;
            g.burstLeft--;
            Fire(g, o, dist);
            g.aimOffset *= 0.85f;                                           // 쏘면서 예광탄을 보고 고쳐 감
        }
    }

    private void UpdateBarrelSmoke(Gun g)
    {
        g.heat = Mathf.Max(0f, g.heat - 0.06f * Time.deltaTime);
        if (g.heat < 0.35f || _dead) return;
        g.smokeAcc += Time.deltaTime * Mathf.Lerp(2f, 9f, Mathf.InverseLerp(0.35f, 1f, g.heat));   // 뜨거울수록 짙게
        while (g.smokeAcc >= 1f) { g.smokeAcc -= 1f; EnemyMgFx.BarrelSmoke(Origin(g), g.heat); }
    }

    // ── 총알: 포탄과 같은 탄도 시스템(BallisticManager)으로 날림 — 공기 저항·중력·관통·도탄·관측창 파손을 같은 규칙으로 ──
    // 이 전차의 포탄 틀(FireController의 철갑탄)을 한 번 복제해 7.62mm 탄 자료를 넣은 "총알 틀"을 만들어 풀에서 꺼내 씀
    private static ShellData _bulletData;
    private static GameObject _bulletTemplate;

    private static ShellData BulletData()
    {
        if (_bulletData != null) return _bulletData;
        var d = ScriptableObject.CreateInstance<ShellData>();
        d.name = "DT 7.62mm B-32";
        d.shellName = "7.62mm B-32";
        d.type = AmmoType.AP;
        d.caliber = 7.62f;
        d.projectileMass = 0.0096f;          // 9.6g
        d.muzzleVelocity = MuzzleVelocity;
        d.penVelocityExponent = 1.5f;
        d.minPenScale = 0.25f;
        d.dragCoeff = 0.3f;                  // 800m에서 약 420m/s
        d.refAreaScale = 1f;
        d.penetrationPower = 10f;            // 철갑소이탄 B-32: 가까이서 약 10mm (티거 장갑은 어디도 못 뚫음)
        d.canExplode = false;
        d.canRicochet = true;
        d.baseRicochetAngleDeg = 60f;
        d.afterRicochetEnergyPercent = 0.5f;
        d.randomRicochetAngle = 1.5f;
        d.lifeTime = 3f;
        _bulletData = d;
        return d;
    }

    private GameObject BulletTemplate()
    {
        if (_bulletTemplate != null) return _bulletTemplate;
        var fc = GetComponent<FireController>();
        var src = fc != null ? fc.APShellPrefab : null;
        if (src == null) return null;
        var t = Instantiate(src.gameObject);
        t.name = "MG_Bullet_7.62";
        t.SetActive(false);
        DontDestroyOnLoad(t);
        foreach (var l in t.GetComponentsInChildren<Light>(true)) Destroy(l);                       // 총알마다 조명은 무거움
        foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;        // 탄 모양은 안 보임 (예광탄 꼬리만)
        // 예광 꼬리 굵기·길이는 BallisticManager가 구경(7.62mm)에 맞춰 정함
        t.GetComponent<BallisticManager>().SetShellData(BulletData());
        _bulletTemplate = t;
        return t;
    }

    private void Fire(Gun g, Vector3 o, float dist)
    {
        Vector3 aim = Target() + g.aimOffset;
        // 낙차 보정: 날아가는 시간 동안 떨어지는 만큼 위를 겨눔 (사수가 거리를 어림해 조준)
        float tof = dist / (MuzzleVelocity * 0.75f);
        aim += Vector3.up * (0.5f * 9.81f * tof * tof);
        Vector3 dir = (aim - o).normalized;
        dir = (dir + Random.insideUnitSphere * (_ai.IsMoving ? 0.005f : 0.0025f)).normalized;   // 한 발씩 퍼짐 (달리면 두 배)
        g.shotNo++;

        var set = dist < 250f ? _body : dist < 600f ? (_mid.Length > 0 ? _mid : _body) : (_far.Length > 0 ? _far : _body);
        if (set.Length > 0) _src.PlayOneShot(set[Random.Range(0, set.Length)], 0.9f);
        EnemyMgFx.Muzzle(o, dir);
        g.heat = Mathf.Min(1f, g.heat + 0.025f);

        var tpl = BulletTemplate();
        if (tpl == null || PoolManager.Instance == null) return;
        Vector3 spawn = o + dir * 0.3f;
        var go = PoolManager.Instance.Spawn(tpl, spawn, Quaternion.LookRotation(dir));
        var bm = go != null ? go.GetComponent<BallisticManager>() : null;
        if (bm == null) return;
        if (bm.Shell != _bulletData) bm.SetShellData(BulletData());
        bm.isPlayerShell = false;
        bool tracer = g.shotNo % 4 == 0;                                  // 네 발에 한 발 예광탄
        bool hasTrail = false;
        foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) { tr.enabled = tracer; hasTrail = true; }
        bm.Initialize(spawn, dir);
        if (tracer && !hasTrail) EnemyMgFx.Tracer(o, o + dir * Mathf.Min(dist, Range), MuzzleVelocity * 0.8f);
    }
}

/// <summary>적 기관총 효과 (총구 불꽃·예광탄·장갑 불똥·흙먼지) — 파티클 시스템 하나씩을 모든 기관총이 같이 씀</summary>
public static class EnemyMgFx
{
    private static ParticleSystem _ps, _dust;

    /// <summary>게임 시작 로딩 때 미리 만들어 둠 (GamePrewarm)</summary>
    public static bool Prewarm() => Ensure();

    private static bool Ensure()
    {
        if (_ps != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        const int N = 32;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        Material Mat(bool add)
        {
            var m = new Material(sh);
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f); m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(add ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }
        ParticleSystem Make(string n, Material mat, float gravity, bool stretch)
        {
            var go = new GameObject(n); Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity; main.maxParticles = 1500;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (stretch) { r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.012f; r.lengthScale = 1f; }
            ps.Play();
            return ps;
        }
        _ps = Make("EnemyMgFx", Mat(true), 0f, true);
        _dust = Make("EnemyMgDust", Mat(false), -0.02f, false);
        return true;
    }

    private static GameObject _flashPrefab;
    private static bool _flashTried;

    public static void Muzzle(Vector3 at, Vector3 dir)
    {
        if (!_flashTried) { _flashTried = true; _flashPrefab = Resources.Load<GameObject>("VFX/MG_MuzzleFlash"); }
        if (_flashPrefab != null && PoolManager.Instance != null)
        {
            var fx = PoolManager.Instance.Spawn(_flashPrefab, at, Quaternion.LookRotation(dir));
            if (fx != null) { PoolManager.Instance.ReturnDelayed(fx, 0.3f); return; }
        }
        if (!Ensure()) return;
        var ep = new ParticleSystem.EmitParams { position = at + dir * 0.15f, velocity = dir * 3f, startSize = Random.Range(0.35f, 0.55f), startLifetime = 0.045f, startColor = new Color(1f, 0.78f, 0.4f, 1f) };
        _ps.Emit(ep, 1);
    }

    /// <summary>예광탄: 총구에서 맞은 곳까지 날아가는 빛줄기 (붉은 주황)</summary>
    public static void Tracer(Vector3 from, Vector3 to, float speed)
    {
        if (!Ensure()) return;
        Vector3 d = to - from; float len = d.magnitude;
        if (len < 1f) return;
        var ep = new ParticleSystem.EmitParams { position = from + d / len * 2f, velocity = d / len * speed, startSize = 0.11f, startLifetime = Mathf.Min(1.6f, len / speed), startColor = new Color(1f, 0.38f, 0.18f, 1f) };
        _ps.Emit(ep, 1);
    }

    /// <summary>장갑에 맞고 튕김: 작은 불똥 몇 개</summary>
    public static void ArmorPing(Vector3 at, Vector3 outDir, Vector3 normal)
    {
        if (!Ensure()) return;
        for (int i = 0; i < 5; i++)
        {
            Vector3 d = Vector3.Slerp(outDir.normalized, Random.onUnitSphere, Random.Range(0.1f, 0.5f));
            if (Vector3.Dot(d, normal) < 0.05f) d += normal * 0.3f;
            var ep = new ParticleSystem.EmitParams { position = at + normal * 0.02f, velocity = d.normalized * Random.Range(8f, 22f), startSize = Random.Range(0.02f, 0.04f), startLifetime = Random.Range(0.08f, 0.22f), startColor = new Color(1f, 0.8f, 0.45f, 1f) };
            _ps.Emit(ep, 1);
        }
    }

    /// <summary>오래 쏜 총열에서 피어오르는 연기 한 줌 (heat 0.35~1: 뜨거울수록 짙고 큼)</summary>
    public static void BarrelSmoke(Vector3 at, float heat)
    {
        if (!Ensure()) return;
        float k = Mathf.InverseLerp(0.35f, 1f, heat);
        var ep = new ParticleSystem.EmitParams
        {
            position = at + Random.insideUnitSphere * 0.03f,
            velocity = Vector3.up * Random.Range(0.25f, 0.6f) + Random.insideUnitSphere * 0.08f,
            startSize = Random.Range(0.08f, 0.16f) * (1f + k),
            startLifetime = Random.Range(1.8f, 3f),
            startColor = new Color(0.72f, 0.72f, 0.7f, Mathf.Lerp(0.18f, 0.4f, k)),
        };
        _dust.Emit(ep, 1);
    }

    /// <summary>땅에 맞음: 작은 흙먼지</summary>
    public static void GroundPuff(Vector3 at, Vector3 normal)
    {
        if (!Ensure()) return;
        for (int i = 0; i < 2; i++)
        {
            var ep = new ParticleSystem.EmitParams { position = at + normal * 0.1f, velocity = (normal * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 0.6f), startSize = Random.Range(0.35f, 0.6f), startLifetime = Random.Range(0.8f, 1.3f), startColor = new Color(0.45f, 0.39f, 0.3f, 0.5f) };
            _dust.Emit(ep, 1);
        }
    }
}
