using UnityEngine;

/// <summary>게임 씬에서 전차(ModuleManager)를 찾아 TankTrackAnimator를 붙임 (나중에 나오는 증원도 2초마다 확인)</summary>
public class TankTrackAutoAttach : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindAnyObjectByType<TankTrackAutoAttach>() != null) return;
        var go = new GameObject("TankTrackAutoAttach");
        DontDestroyOnLoad(go);
        go.AddComponent<TankTrackAutoAttach>();
    }

    private float _next;

    private void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        foreach (var m in FindObjectsByType<ModuleManager>(FindObjectsSortMode.None))
        {
            if (!m.isActiveAndEnabled) continue;
            Transform root = m.transform;
            if (root.GetComponent<TankTrackAnimator>() == null) root.gameObject.AddComponent<TankTrackAnimator>();
        }
    }
}
