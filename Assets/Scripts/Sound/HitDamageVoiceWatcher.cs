using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 우리 전차 부품을 지켜보다가, 적 포탄(직격·파편)에 맞아 손상/파괴되면 전차장 피격 대사를 띄운다.
///  - 화재·탄약 화재로 서서히 닳는 피해는 제외 (불탈 때마다 말하지 않게)
///  - 잠깐(0.4초) 기다렸다가 그 사이 전차가 격파됐거나 전차장이 전사했으면 말하지 않음
/// GameFlowBootstrap이 게임 씬에서 자동으로 만든다.
/// </summary>
public class HitDamageVoiceWatcher : MonoBehaviour
{
    private const float SpeakDelay = 0.4f;

    private ModuleManager _mgr;
    private ModuleDamageController _commander;
    private bool _destroyed;
    private bool _pending;
    private readonly Dictionary<ModuleDamageController, DamageType> _lastHit = new Dictionary<ModuleDamageController, DamageType>();
    private readonly List<System.Action> _unsub = new List<System.Action>();

    private void Update()
    {
        if (_mgr != null) return;
        foreach (var m in FindObjectsByType<ModuleManager>(FindObjectsSortMode.None))
            if (m.transform.root.CompareTag("Player")) { Bind(m); break; }
    }

    private void Bind(ModuleManager mgr)
    {
        _mgr = mgr;
        System.Action onDead = () => _destroyed = true;
        mgr.OnTankDestroyed += onDead;
        _unsub.Add(() => { if (mgr != null) mgr.OnTankDestroyed -= onDead; });

        foreach (var m in mgr.GetComponentsInChildren<ModuleDamageController>(true))
        {
            if (m.Type == ModuleType.Commander) _commander = m;
            var mod = m;
            System.Action<ModuleDamageController, DamageType> onHit = (who, type) => _lastHit[who] = type;
            System.Action<ModuleDamageController, ModuleState, ModuleState> onState = (who, prev, next) =>
            {
                // 상태가 나빠질 때만 (수리로 파괴 → 손상이 된 것까지 피격으로 보고 무전을 띄웠음)
                if (next == ModuleState.Healthy || next <= prev || _destroyed) return;
                if (!_lastHit.TryGetValue(who, out var t)) return;
                if (t != DamageType.DirectHit && t != DamageType.Fragment) return;   // 적 포탄 피해만
                if (!_pending) StartCoroutine(SpeakSoon());
            };
            m.OnHit += onHit;
            m.OnStateChanged += onState;
            _unsub.Add(() => { if (mod != null) { mod.OnHit -= onHit; mod.OnStateChanged -= onState; } });
        }
    }

    private IEnumerator SpeakSoon()
    {
        _pending = true;
        yield return new WaitForSeconds(SpeakDelay);
        _pending = false;
        if (_destroyed) yield break;
        if (_commander != null && _commander.State == ModuleState.Destroyed) yield break;
        RadioFailureVoice.NotifyHitDamage();
    }

    private void OnDestroy()
    {
        foreach (var u in _unsub) u();
        _unsub.Clear();
    }
}
