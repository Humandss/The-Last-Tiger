using UnityEngine;

/// <summary>
/// 음성 지휘(무전)가 실패했을 때 승무원 대사.
///  - 연결 실패: 무전수(전방 기관총 사수 겸임)가 "무전기 고장, 수동 명령 부탁" — 무전수가 전사했으면 말하지 않음
///  - 명령 인식 실패: 전차장이 "젠장, 무전기 말썽, 다음 명령 기다려라"
/// 음성: Resources/Voice/Situations/F1-*_radio_fail, F2-*_parse_fail (docs/voice_lines_situations.md F 항목)
/// 재생은 PlayerTankSoundController의 무전 효과·자막 경로를 그대로 쓴다.
/// </summary>
public static class RadioFailureVoice
{
    private struct Line { public string file, speaker, text; }

    private static readonly Line[] ConnectionLost =
    {
        new Line { file = "F1-1_radio_fail", speaker = "무전수", text = "무전기 고장입니다! 전차장님, 직접 명령을 내려 주십시오!" },
        new Line { file = "F1-2_radio_fail", speaker = "무전수", text = "차내 통화기가 나갔습니다! 들리지 않습니다, 전차장님. 수동으로 지휘해 주십시오!" },
        new Line { file = "F1-3_radio_fail", speaker = "무전수", text = "무전이 먹통입니다, 전차장님! 이제부턴 수신호로 부탁드립니다!" },
    };

    private static readonly Line[] NotUnderstood =
    {
        new Line { file = "F2-1_parse_fail", speaker = "전차장", text = "젠장! 무전기가 말썽이다! 다음 명령을 기다려라!" },
        new Line { file = "F2-2_parse_fail", speaker = "전차장", text = "제길, 잡음뿐이다! 대기하라, 곧 다시 명령한다!" },
        new Line { file = "F2-3_parse_fail", speaker = "전차장", text = "빌어먹을 무전기! 전원 대기, 명령은 곧 내린다!" },
    };

    private static readonly Line[] HitDamage =
    {
        new Line { file = "G-1_hit_damage", speaker = "전차장", text = "피격! 즉시 피해 보고하라!" },
        new Line { file = "G-2_hit_damage", speaker = "전차장", text = "맞았다! 전원, 계속 싸운다!" },
        new Line { file = "G-3_hit_damage", speaker = "전차장", text = "젠장, 제대로 맞았다! 침착해라!" },
        new Line { file = "G-4_hit_damage", speaker = "전차장", text = "차내 피격! 전부 점검해!" },
        new Line { file = "G-5_hit_damage", speaker = "전차장", text = "한 방 먹었다! 아직 끝나지 않았다!" },
    };

    private const float HitCooldown = 8f;            // 피격 대사 최소 간격
    private const float ConnectionCooldown = 60f;   // 연결 끊김 대사 최소 간격 (실제 시간)
    private const float ParseCooldown = 4f;          // 인식 실패 대사 최소 간격

    private static float _lastConnection = -999f, _lastParse = -999f, _lastHit = -999f;
    private static int _lastConnIdx = -1, _lastParseIdx = -1, _lastHitIdx = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        _lastConnection = _lastParse = _lastHit = -999f;
        _lastConnIdx = _lastParseIdx = _lastHitIdx = -1;
    }

    /// <summary>
    /// 적 포탄(직격·파편)에 맞아 우리 부품이 손상/파괴됐을 때. HitDamageVoiceWatcher가 부른다.
    /// 한 발에 여러 부품이 망가져도 쿨다운으로 한 번만 말한다.
    /// </summary>
    public static void NotifyHitDamage()
    {
        if (Time.time - _lastHit < HitCooldown) return;
        var snd = FindPlayerSound();
        if (snd == null) return;
        _lastHit = Time.time;
        Play(snd, HitDamage, ref _lastHitIdx, "commander");
    }

    /// <summary>VoiceRealtimeClient: 음성 서버 연결이 끊기거나 연결에 실패했을 때 (끊김 한 번당 1회 호출)</summary>
    public static void NotifyConnectionLost()
    {
        if (Time.unscaledTime - _lastConnection < ConnectionCooldown) return;
        var snd = FindPlayerSound();
        if (snd == null) return;
        _lastConnection = Time.unscaledTime;

        // 게임 시작 직후라면 "전투 준비 완료" 대사들이 끝난 다음에 말한다.
        // 그 사이 서버가 다시 연결됐거나 무전수가 전사했으면 말하지 않음.
        snd.RunAfterStartup(() =>
        {
            var client = Object.FindAnyObjectByType<VoiceRealtimeClient>();
            if (client != null && client.IsConnected) return;
            if (!RadioOperatorAlive()) return;
            Play(snd, ConnectionLost, ref _lastConnIdx, "radioOperator");
        });
    }

    /// <summary>음성은 받았는데 실행할 명령을 하나도 못 찾았을 때</summary>
    public static void NotifyNotUnderstood()
    {
        if (Time.unscaledTime - _lastParse < ParseCooldown) return;
        var snd = FindPlayerSound();
        if (snd == null) return;
        _lastParse = Time.unscaledTime;
        Play(snd, NotUnderstood, ref _lastParseIdx, "commander");
    }

    /// <summary>한 줄 무전 대사 (음성 파일이 없으면 자막만)</summary>
    public static void PlayLine(string file, string speaker, string text, string queueKey)
    {
        var snd = FindPlayerSound();
        var clip = Resources.Load<AudioClip>("Voice/Situations/" + file);
        if (snd != null && clip != null) snd.PlayCrewLineWithRadio(clip, speaker, text, queueKey);
        else CrewSubtitleOverlay.GetOrCreate()?.ShowLineNow(speaker, text, Mathf.Max(2.5f, text.Length * 0.09f));
    }

    private static void Play(PlayerTankSoundController snd, Line[] lines, ref int lastIdx, string queueKey)
    {
        int idx = Random.Range(0, lines.Length);
        if (lines.Length > 1 && idx == lastIdx) idx = (idx + 1 + Random.Range(0, lines.Length - 1)) % lines.Length;   // 같은 대사 연속 방지
        lastIdx = idx;

        var line = lines[idx];
        var clip = Resources.Load<AudioClip>("Voice/Situations/" + line.file);
        if (clip == null) { Debug.LogWarning($"[RadioFailureVoice] 음성 없음: Voice/Situations/{line.file}"); return; }
        snd.PlayCrewLineWithRadio(clip, line.speaker, line.text, queueKey);
    }

    private static PlayerTankSoundController FindPlayerSound() => Object.FindAnyObjectByType<PlayerTankSoundController>();

    /// <summary>무전수(전방 기관총 사수) 생존 여부. 해당 부품이 없는 전차면 true</summary>
    private static bool RadioOperatorAlive()
    {
        foreach (var mgr in Object.FindObjectsByType<ModuleManager>(FindObjectsSortMode.None))
        {
            if (!mgr.transform.root.CompareTag("Player")) continue;
            foreach (var m in mgr.GetComponentsInChildren<ModuleDamageController>(true))
                if (m.Type == ModuleType.MachineGunner)
                    return m.State != ModuleState.Destroyed;
            return true;
        }
        return true;
    }
}
