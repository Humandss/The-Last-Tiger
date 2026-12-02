using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 소리 들어보기 창 (메뉴: Tools → 소리 들어보기).
/// 폴더 안의 소리를 하나씩 들어 보고, 안 쓸 것은 휴지통으로 보냄 (Windows 휴지통에서 되살릴 수 있음).
///  - ▶ 재생, "다음 ▶"으로 다음 소리 바로 재생 (키보드: Space = 다시 듣기, → = 다음, ← = 이전, Delete = 지금 소리 휴지통)
///  - 게임은 폴더에 남은 파일만 자동으로 씀
/// </summary>
public class SoundAuditionWindow : EditorWindow
{
    private string _folder = "Assets/Resources/Sound/CrewScream";
    private readonly List<AudioClip> _clips = new List<AudioClip>();
    private int _cur = -1;
    private Vector2 _scroll;
    private bool _autoNext;

    [MenuItem("Tools/소리 들어보기")]
    public static void Open()
    {
        var w = GetWindow<SoundAuditionWindow>("소리 들어보기");
        w.minSize = new Vector2(420, 300);
        w.Refresh();
    }

    private void OnEnable() => Refresh();

    private void Refresh()
    {
        _clips.Clear();
        if (!AssetDatabase.IsValidFolder(_folder)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { _folder }))
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
            if (c != null) _clips.Add(c);
        }
        _clips.Sort((a, b) => string.CompareOrdinal(AssetDatabase.GetAssetPath(a), AssetDatabase.GetAssetPath(b)));
        if (_cur >= _clips.Count) _cur = _clips.Count - 1;
    }

    private void OnGUI()
    {
        HandleKeys();

        EditorGUILayout.BeginHorizontal();
        _folder = EditorGUILayout.TextField("폴더", _folder);
        if (GUILayout.Button("폴더 고르기", GUILayout.Width(80)))
        {
            string abs = EditorUtility.OpenFolderPanel("소리 폴더", _folder, "");
            if (!string.IsNullOrEmpty(abs) && abs.Replace('\\', '/').StartsWith(Application.dataPath))
                _folder = "Assets" + abs.Replace('\\', '/').Substring(Application.dataPath.Length);
            Refresh();
        }
        if (GUILayout.Button("새로고침", GUILayout.Width(70))) Refresh();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = _clips.Count > 0;
        if (GUILayout.Button("◀ 이전", GUILayout.Height(28))) Play(_cur - 1);
        if (GUILayout.Button("다시 듣기", GUILayout.Height(28))) Play(Mathf.Max(0, _cur));
        if (GUILayout.Button("다음 ▶", GUILayout.Height(28))) Play(_cur + 1);
        GUI.backgroundColor = new Color(1f, 0.55f, 0.5f);
        GUI.enabled = _cur >= 0 && _cur < _clips.Count;
        if (GUILayout.Button("지금 소리 휴지통", GUILayout.Height(28))) Trash(_cur);
        GUI.backgroundColor = Color.white;
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
        _autoNext = EditorGUILayout.ToggleLeft("휴지통에 보낸 뒤 다음 소리 바로 재생", _autoNext);
        EditorGUILayout.HelpBox($"{_clips.Count}개  ·  키보드: Space 다시 듣기, → 다음, ← 이전, Delete 휴지통", MessageType.None);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        string lastDir = null;
        for (int i = 0; i < _clips.Count; i++)
        {
            var c = _clips[i];
            if (c == null) continue;
            string path = AssetDatabase.GetAssetPath(c);
            string dir = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            if (dir != lastDir) { EditorGUILayout.LabelField(dir.Substring(Mathf.Min(dir.Length, _folder.Length)).TrimStart('/') is var s && s.Length > 0 ? s : "(폴더)", EditorStyles.boldLabel); lastDir = dir; }

            var rect = EditorGUILayout.BeginHorizontal();
            if (i == _cur) EditorGUI.DrawRect(rect, new Color(0.3f, 0.5f, 0.9f, 0.25f));
            if (GUILayout.Button("▶", GUILayout.Width(28))) Play(i);
            EditorGUILayout.LabelField($"{c.name}", GUILayout.MinWidth(150));
            EditorGUILayout.LabelField($"{c.length:0.00}s", GUILayout.Width(50));
            if (GUILayout.Button("휴지통", GUILayout.Width(60))) { Trash(i); GUIUtility.ExitGUI(); }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
    }

    private void HandleKeys()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown || _clips.Count == 0) return;
        if (EditorGUIUtility.editingTextField) return;
        switch (e.keyCode)
        {
            case KeyCode.Space: Play(Mathf.Max(0, _cur)); e.Use(); break;
            case KeyCode.RightArrow: case KeyCode.DownArrow: Play(_cur + 1); e.Use(); break;
            case KeyCode.LeftArrow: case KeyCode.UpArrow: Play(_cur - 1); e.Use(); break;
            case KeyCode.Delete: case KeyCode.Backspace: if (_cur >= 0) Trash(_cur); e.Use(); break;
        }
    }

    private void Play(int i)
    {
        if (_clips.Count == 0) return;
        i = (i % _clips.Count + _clips.Count) % _clips.Count;
        _cur = i;
        Stop();
        PlayPreview(_clips[i]);
        // 지금 소리가 보이게 스크롤
        _scroll.y = Mathf.Max(0f, i * 21f - 120f);
        Repaint();
    }

    private void Trash(int i)
    {
        if (i < 0 || i >= _clips.Count) return;
        Stop();
        string path = AssetDatabase.GetAssetPath(_clips[i]);
        if (AssetDatabase.MoveAssetToTrash(path)) Debug.Log($"[소리 들어보기] 휴지통으로: {path}");
        Refresh();
        if (_clips.Count == 0) { _cur = -1; return; }
        _cur = Mathf.Min(i, _clips.Count - 1);
        if (_autoNext) Play(_cur);
        Repaint();
    }

    // ── 에디터에서 소리 재생 (Unity 내부 AudioUtil) ──
    private static MethodInfo _play, _stop;
    private static void PlayPreview(AudioClip c)
    {
        var t = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        if (t == null) return;
        if (_play == null)
            _play = t.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null)
                 ?? t.GetMethod("PlayClip", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        _play?.Invoke(null, new object[] { c, 0, false });
    }
    private static void Stop()
    {
        var t = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        if (t == null) return;
        if (_stop == null) _stop = t.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public) ?? t.GetMethod("StopAllClips", BindingFlags.Static | BindingFlags.Public);
        _stop?.Invoke(null, null);
    }

    private void OnDisable() => Stop();
}
