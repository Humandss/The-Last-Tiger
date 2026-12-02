using UnityEngine;

/// <summary>
/// 승무원 무전(차내 통화기) 목소리를 더 그럴듯하게: 무전 소리 AudioSource(radioSource)에 붙는 소리 필터.
/// radio 믹서(하이패스·왜곡·로우패스) 뒤가 아니라 그 앞에서 목소리 자체를 바꿈:
///  - 후두 마이크 색: 티거 승무원은 목에 대는 후두 마이크(Kehlkopfmikrofon)를 씀 → 치찰음이 죽고 900Hz 근처 웅웅거리는 중음이 강함
///  - 좁은 대역: 약 300Hz ~ 3kHz만 (옛 통화기·헤드폰)
///  - 압축·찌그러짐: 작은 소리는 키우고 큰 소리는 부드럽게 눌러 찢어지는 맛 (진공관 증폭기)
///  - 낮은 음질: 샘플을 붙잡아 거칠게 (약 11kHz 수준)
///  - 잡음: 말하는 동안 "쉬—" 하는 배경 잡음, 가끔 "틱·딱" 하는 접촉 잡음, 아주 가끔 신호가 잠깐 약해짐
/// 목소리가 없을 땐 아무것도 안 함 (조용할 때 잡음만 깔리지 않게).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class RadioVoiceFx : MonoBehaviour
{
    [Range(0f, 1f)] public float amount = 1f;
    [Tooltip("배경 잡음 크기")] [Range(0f, 0.1f)] public float hiss = 0.022f;
    [Tooltip("찌그러짐 세기")] [Range(1f, 8f)] public float drive = 3.2f;
    [Tooltip("거친 음질 (목표 샘플레이트)")] public float crushRate = 11025f;

    private struct Biquad
    {
        float b0, b1, b2, a1, a2, z1, z2;
        public void Set(float fb0, float fb1, float fb2, float fa0, float fa1, float fa2)
        { b0 = fb0 / fa0; b1 = fb1 / fa0; b2 = fb2 / fa0; a1 = fa1 / fa0; a2 = fa2 / fa0; }
        public float Run(float x) { float y = b0 * x + z1; z1 = b1 * x - a1 * y + z2; z2 = b2 * x - a2 * y; return y; }
        public static Biquad HP(float f, float sr, float q) { var b = new Biquad(); float w = 2f * Mathf.PI * f / sr, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q); b.Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al); return b; }
        public static Biquad LP(float f, float sr, float q) { var b = new Biquad(); float w = 2f * Mathf.PI * f / sr, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q); b.Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al); return b; }
        public static Biquad Peak(float f, float sr, float q, float db) { var b = new Biquad(); float A = Mathf.Pow(10f, db / 40f), w = 2f * Mathf.PI * f / sr, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q); b.Set(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A); return b; }
    }

    /// <summary>무전 효과 전용 소리 자리를 자식 오브젝트로 만듦 (필터는 같은 오브젝트의 모든 AudioSource에 걸리므로 따로 둬야 함)</summary>
    public static AudioSource CreateSource(Transform parent, UnityEngine.Audio.AudioMixerGroup group, string name = "Audio_RadioVoice")
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.outputAudioMixerGroup = group;
        go.AddComponent<RadioVoiceFx>();
        return src;
    }

    private const int MaxCh = 2;
    private Biquad[] _hp1 = new Biquad[MaxCh], _hp2 = new Biquad[MaxCh], _lp1 = new Biquad[MaxCh], _lp2 = new Biquad[MaxCh], _mid = new Biquad[MaxCh], _sib = new Biquad[MaxCh];
    private float[] _hold = new float[MaxCh];
    private float _holdPhase, _env, _gate, _fade = 1f, _fadeTarget = 1f, _crackle;
    private int _sr;
    private uint _rng = 22222u;

    // 샘플레이트는 메인 스레드에서만 읽음 (AudioSettings는 오디오 스레드에서 부르면 예외 → 목소리가 통째로 무음이 됐었음)
    private volatile bool _ready;
    private void Awake() { Setup(AudioSettings.outputSampleRate); _ready = true; AudioSettings.OnAudioConfigurationChanged += OnAudioConfigChanged; }
    private void OnDestroy() => AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigChanged;
    private void OnAudioConfigChanged(bool deviceWasChanged) { _ready = false; Setup(AudioSettings.outputSampleRate); _ready = true; }

    private void Setup(int sr)
    {
        _sr = sr;
        for (int c = 0; c < MaxCh; c++)
        {
            _hp1[c] = Biquad.HP(300f, sr, 0.707f); _hp2[c] = Biquad.HP(300f, sr, 0.707f);
            _lp1[c] = Biquad.LP(3000f, sr, 0.707f); _lp2[c] = Biquad.LP(3000f, sr, 0.707f);
            _mid[c] = Biquad.Peak(900f, sr, 1.1f, 6f);     // 후두 마이크 웅웅거림
            _sib[c] = Biquad.Peak(2600f, sr, 1.5f, -5f);   // 치찰음 죽임
        }
    }

    private float Rand() { _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; return (_rng & 0xFFFFFF) / (float)0xFFFFFF * 2f - 1f; }

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (amount <= 0f || !_ready || _sr <= 0) return;
        int sr = _sr;
        int ch = Mathf.Min(channels, MaxCh);
        float holdStep = Mathf.Clamp01(crushRate / sr);
        float envUp = 1f - Mathf.Exp(-1f / (0.005f * sr)), envDn = 1f - Mathf.Exp(-1f / (0.25f * sr));
        float gateRate = 1f / (0.08f * sr);

        for (int i = 0; i < data.Length; i += channels)
        {
            // 목소리가 있는지 (있을 때만 잡음)
            float inAbs = 0f;
            for (int c = 0; c < ch; c++) inAbs = Mathf.Max(inAbs, Mathf.Abs(data[i + c]));
            _env += (inAbs - _env) * (inAbs > _env ? envUp : envDn);
            _gate = Mathf.MoveTowards(_gate, _env > 0.004f ? 1f : 0f, gateRate);

            // 가끔 신호가 잠깐 약해짐 (약 6초에 한 번), 접촉 잡음
            if (_gate > 0.5f && (_rng & 0xFFFFF) < 3) _fadeTarget = 0.525f + Rand() * 0.175f;   // 오디오 스레드라 UnityEngine.Random 못 씀
            _fade = Mathf.MoveTowards(_fade, _fadeTarget, 1f / (0.04f * sr));
            if (Mathf.Abs(_fade - _fadeTarget) < 1e-3f) _fadeTarget = 1f;
            if (_gate > 0.5f && (_rng & 0xFFFF) < 2) _crackle = Rand() * 0.5f;
            _crackle *= 0.985f;

            _holdPhase += holdStep;
            bool take = _holdPhase >= 1f;
            if (take) _holdPhase -= 1f;
            float noise = (Rand() * hiss + _crackle) * _gate;

            for (int c = 0; c < ch; c++)
            {
                float dry = data[i + c];
                float x = dry;
                x = _hp2[c].Run(_hp1[c].Run(x));
                x = _sib[c].Run(_mid[c].Run(x));
                x = (float)System.Math.Tanh(x * drive) / (float)System.Math.Tanh(drive);   // 압축·찌그러짐
                if (take) _hold[c] = x;
                x = _hold[c];                                                          // 거친 음질
                x = x * _fade + noise;
                x = _lp2[c].Run(_lp1[c].Run(x));
                data[i + c] = Mathf.Lerp(dry, x * 0.9f, amount);
            }
            for (int c = ch; c < channels; c++) data[i + c] = data[i + (ch - 1)];
        }
    }
}
