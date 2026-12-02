using UnityEngine;

/// <summary>
/// 총알(7.62mm 등 소구경) 소리 — 포탄 소리(ShellSoundController)와 따로. BallisticManager가 총알이면 이걸 씀.
/// Resources/Sound/EnemyMG (Squad 44 묶음):
///  rico = 장갑에 맞고 튕김 (밖)  · ricoint = 같은 것을 전차 안에서 들을 때 (둔탁한 "땅")
///  glass = 관측창 방탄유리에 박힘 · whine = 튕겨 나간 총알이 "피융" · dirt = 흙에 박힘
///  crack = 머리 가까이 스치는 초음속 "딱" (가까이) · crackmid = 조금 떨어져서
/// </summary>
public static class BulletAudio
{
    private static AudioClip[] _rico, _ricoInt, _glass, _whine, _dirt, _crack, _crackMid;
    private static bool _loaded;

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _rico = L("rico"); _ricoInt = L("ricoint"); _glass = L("glass"); _whine = L("whine"); _dirt = L("dirt"); _crack = L("crack"); _crackMid = L("crackmid");
    }

    private static AudioClip[] L(string prefix)
    {
        var l = new System.Collections.Generic.List<AudioClip>();
        for (int i = 1; i <= 40; i++) { var c = Resources.Load<AudioClip>($"Sound/EnemyMG/{prefix}_{i:00}"); if (c != null) l.Add(c); }
        return l.ToArray();
    }

    private static void Play(AudioClip[] set, Vector3 at, float vol)
    {
        if (set == null || set.Length == 0) return;
        AudioSource.PlayClipAtPoint(set[Random.Range(0, set.Length)], at, vol);
    }

    private static Vector3 Ear => CameraController.cameraInstance != null ? CameraController.cameraInstance.transform.position : Vector3.zero;

    /// <summary>장갑에 맞음 (막힘). 내 전차에 맞았고 해치 안이면 안에서 듣는 소리를 귀 옆에서</summary>
    public static void Metal(Vector3 at, bool onPlayer)
    {
        Load();
        bool inside = onPlayer && CommanderHatch.Inside01 > 0.5f;
        if (inside && _ricoInt.Length > 0) Play(_ricoInt, Ear, 0.75f);
        else Play(_rico, at, 1f);
    }

    /// <summary>장갑에 맞고 튕김: 맞는 소리 + 튕겨 나가는 "피융"</summary>
    public static void Ricochet(Vector3 at, bool onPlayer)
    {
        Metal(at, onPlayer);
        Play(_whine, at, 0.8f);
    }

    public static void Dirt(Vector3 at) { Load(); Play(_dirt, at, 0.9f); }

    /// <summary>관측창 방탄유리에 박힘 (안에 있으면 귀 바로 앞에서 "쩍")</summary>
    public static void Glass(Vector3 at)
    {
        Load();
        bool inside = CommanderHatch.Inside01 > 0.5f;
        Play(_glass, inside ? Ear : at, inside ? 1f : 0.8f);
    }

    /// <summary>총알이 귀 가까이 스침 (거리 m)</summary>
    public static void Crack(Vector3 at, float distance)
    {
        Load();
        Play(distance < 2f ? _crack : _crackMid, at, Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(1f, 5f, distance)));
    }
}
