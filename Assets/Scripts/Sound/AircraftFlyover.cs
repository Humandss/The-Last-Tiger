using System.Collections;
using UnityEngine;

/// <summary>
/// 하늘 연출: 이따금(1~2분) 소련 Il-2 지상공격기 3대 편대가 전장 위를 낮게 가로질러 감 (바그라티온 작전의 제공권은 소련 쪽).
/// 편대는 플레이어 근처를 지나가도록 방향을 정하고, 고도 160~280m, 시속 약 340km. 엔진 소리는 3D(도플러)로 다가왔다 멀어짐,
/// 가장 가까이 지날 때 휙 지나가는 소리. 비행기 모델은 Tools ▸ Map ▸ Build Battlefield Dressing이 미리 만들어 넣어 둠(IL2Fly).
/// 소리: Resources/Sound/Air (Squad 44 묶음의 스핏파이어 엔진 — 같은 액랭식 V12라 Il-2 대신 씀. 없으면 소리 없이 날아감)
/// </summary>
public class AircraftFlyover : MonoBehaviour
{
    [SerializeField] private Transform[] planes;
    [SerializeField] private Vector2 interval = new Vector2(60f, 130f);
    [SerializeField] private Vector2 altitude = new Vector2(160f, 280f);
    [SerializeField] private float speed = 95f;
    [SerializeField] private float pathLength = 5200f;

    private static readonly Vector3[] Formation = { Vector3.zero, new Vector3(-28f, -6f, -30f), new Vector3(30f, -9f, -34f) };
    private AudioSource _engine, _flyby;
    private AudioClip[] _flybyClips;

    private IEnumerator Start()
    {
        if (planes == null || planes.Length == 0) yield break;
        foreach (var p in planes) if (p != null) p.gameObject.SetActive(false);
        var loop = Resources.Load<AudioClip>("Sound/Air/Spitfire_engine_loop_01");
        _flybyClips = Resources.LoadAll<AudioClip>("Sound/Air");
        if (planes[0] != null && loop != null)
        {
            _engine = planes[0].gameObject.AddComponent<AudioSource>();
            _engine.clip = loop; _engine.loop = true; _engine.spatialBlend = 1f; _engine.dopplerLevel = 1.2f;
            _engine.rolloffMode = AudioRolloffMode.Linear; _engine.minDistance = 150f; _engine.maxDistance = 3200f; _engine.volume = 0.9f;
            _engine.playOnAwake = false;
            _flyby = planes[0].gameObject.AddComponent<AudioSource>();
            _flyby.spatialBlend = 1f; _flyby.rolloffMode = AudioRolloffMode.Linear; _flyby.minDistance = 150f; _flyby.maxDistance = 1500f;
            _flyby.playOnAwake = false;
        }
        yield return new WaitForSeconds(Random.Range(25f, 50f));
        while (true)
        {
            while (BossCutscene.Active || IntroCutscene.Active) yield return new WaitForSeconds(2f);
            yield return Fly();
            yield return new WaitForSeconds(Random.Range(interval.x, interval.y));
        }
    }

    private IEnumerator Fly()
    {
        var player = GameObject.FindWithTag("Player");
        Vector3 center = player != null ? player.transform.position : Vector3.zero;
        // 대체로 남(우리 뒤)에서 북(전선)으로, 플레이어 옆 100~400m를 지나감
        float heading = Random.Range(-35f, 35f) + (Random.value < 0.75f ? 0f : 180f);
        Vector3 dir = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        float alt = Random.Range(altitude.x, altitude.y);
        Vector3 start = center - dir * pathLength * 0.5f + side * Random.Range(-400f, 400f) + Vector3.up * alt;
        Quaternion rotF = Quaternion.LookRotation(dir);

        for (int i = 0; i < planes.Length; i++) if (planes[i] != null) planes[i].gameObject.SetActive(true);
        if (_engine != null) _engine.Play();
        bool flybyPlayed = false;
        float t = 0f, dur = pathLength / speed;
        while (t < dur)
        {
            t += Time.deltaTime;
            float bank = Mathf.Sin(t * 0.4f) * 4f;
            for (int i = 0; i < planes.Length; i++)
            {
                if (planes[i] == null) continue;
                Vector3 off = rotF * Formation[Mathf.Min(i, Formation.Length - 1)];
                Vector3 bob = Vector3.up * Mathf.Sin(t * 0.7f + i) * 1.5f;
                planes[i].SetPositionAndRotation(start + dir * (speed * t) + off + bob, rotF * Quaternion.Euler(0f, 0f, bank));
            }
            // 가장 가까이 지날 무렵 휙 지나가는 소리
            if (!flybyPlayed && _flyby != null && _flybyClips != null && _flybyClips.Length > 0 && planes[0] != null)
            {
                Vector3 lead = planes[0].position;
                float along = Vector3.Dot(center - lead, dir);
                if (along < 180f && (lead - center).magnitude < 900f)
                {
                    var clip = _flybyClips[Random.Range(0, _flybyClips.Length)];
                    if (clip.name.Contains("flyby")) _flyby.PlayOneShot(clip, 0.9f);
                    flybyPlayed = true;
                }
            }
            yield return null;
        }
        if (_engine != null) _engine.Stop();
        for (int i = 0; i < planes.Length; i++) if (planes[i] != null) planes[i].gameObject.SetActive(false);
    }
}
