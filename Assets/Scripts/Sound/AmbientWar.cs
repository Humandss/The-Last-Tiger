using System.Collections;
using UnityEngine;

/// <summary>
/// 전장 분위기 소리: 멀리서 울리는 포성이 불규칙하게 들림 (바그라티온 작전 중인 전선 뒤편의 포격).
/// 씬에 하나 놓으면 됨 (Tools ▸ Map ▸ Build Battlefield Dressing이 같이 놓음).
/// 소리: Resources/Sound/Ambient/* (없으면 조용히 아무것도 안 함). 게임이 멈추면(timeScale 0) 같이 멈춤.
/// </summary>
public class AmbientWar : MonoBehaviour
{
    [SerializeField] private Vector2 interval = new Vector2(5f, 16f);   // 포성 사이 간격(초)
    [SerializeField] private Vector2 volume = new Vector2(0.18f, 0.42f);
    [SerializeField, Range(0f, 1f)] private float burstChance = 0.35f;  // 연달아 2~4발 떨어질 확률

    private AudioClip[] _clips;
    private AudioSource _src;

    private IEnumerator Start()
    {
        _clips = Resources.LoadAll<AudioClip>("Sound/Ambient");
        if (_clips == null || _clips.Length == 0) yield break;
        _src = gameObject.AddComponent<AudioSource>();
        _src.spatialBlend = 0f;
        _src.playOnAwake = false;
        var lpf = gameObject.AddComponent<AudioLowPassFilter>();
        lpf.cutoffFrequency = 1800f;   // 아주 멀리서 오는 소리라 먹먹하게

        yield return new WaitForSeconds(Random.Range(3f, 8f));
        while (true)
        {
            int shots = Random.value < burstChance ? Random.Range(2, 5) : 1;
            float pan = Random.Range(-0.8f, 0.8f);   // 전선(북쪽) 어딘가
            for (int i = 0; i < shots; i++)
            {
                _src.panStereo = Mathf.Clamp(pan + Random.Range(-0.15f, 0.15f), -1f, 1f);
                _src.pitch = Random.Range(0.85f, 1.05f);
                _src.PlayOneShot(_clips[Random.Range(0, _clips.Length)], Random.Range(volume.x, volume.y));
                yield return new WaitForSeconds(Random.Range(0.35f, 1.1f));
            }
            yield return new WaitForSeconds(Random.Range(interval.x, interval.y));
        }
    }
}
