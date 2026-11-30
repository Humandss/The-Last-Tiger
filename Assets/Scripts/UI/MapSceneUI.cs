using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 작전 지도 씬: 벨라루스 1944년 6~7월 (바그라티온 작전).
/// 지도는 전부 코드로 그린다 (실제 도시 위경도·강·전선 — 참고: U.S. Military Academy 퍼블릭 도메인 지도).
/// 지점을 누르면 오른쪽 카드에 전장 설명. 출격 가능 지점(우리 미션)에서 "출격" → 브리핑 씬.
///
/// 조작: 마우스 클릭 / ← → 지점 이동 / Enter 출격 / ESC 타이틀로
/// </summary>
public class MapSceneUI : MonoBehaviour
{
    /// <summary>true면 브리핑 대신 엔딩 에필로그를 재생 (작전 완료 후 MissionManager가 켜고 지도 씬을 불러옴)</summary>
    public static bool EpilogueMode;

    /// <summary>true면 브리핑 대신 패배(방어선 돌파) 장면을 재생 (우리 전차가 격파되면 PlayerDeathHandler가 켬)</summary>
    public static bool DefeatMode;

    /// <summary>우리 전차 격파 후 호출: 지도 씬에서 "방어선 돌파" 장면 재생. 지도 씬이 빌드에 없으면 false.</summary>
    public static bool PlayDefeat()
    {
        if (!Application.CanStreamedLevelBeLoaded("MapScene")) return false;
        DefeatMode = true;
        SceneManager.LoadScene("MapScene");
        return true;
    }

    /// <summary>작전 완료 후 호출: 지도 씬에서 에필로그 재생. 지도 씬이 빌드에 없으면 false.</summary>
    public static bool PlayEpilogue()
    {
        if (!Application.CanStreamedLevelBeLoaded("MapScene")) return false;
        EpilogueMode = true;
        SceneManager.LoadScene("MapScene");
        return true;
    }

    [Header("씬")]
    [SerializeField] private string briefingSceneName = "BriefingScene";
    [SerializeField] private string titleSceneName    = "TitleScene";

    [Header("소리")]
    [Tooltip("배경 앰비언스 (Create Title Scene 메뉴가 브리핑 씬의 앰비언스를 넣어 줌)")]
    [SerializeField] private AudioClip ambience;
    [SerializeField, Range(0f, 1f)] private float ambienceVolume = 0.2f;
    private AudioSource _ambience;

    [Header("지휘본부 브리핑 음성 (Resources/Map/briefing_01 ~ 09, 없으면 자막만)")]
    [SerializeField] private string narrationSpeaker = "지휘본부";
    [SerializeField, Range(0f, 1f)] private float narrationVolume = 1f;
    [Tooltip("무전 효과 — Create Title Scene 메뉴가 전투 씬 승무원 음성 설정을 복사")]
    [SerializeField] private AudioMixerGroup radioGroup;
    [SerializeField] private AudioClip[] radioOn;
    [SerializeField] private float radioOnVolume = 1f;
    [SerializeField] private AudioClip[] radioOff;
    [SerializeField] private float radioOffVolume = 1f;
    [SerializeField] private float crewVoiceStartDelay = 0.15f;

    private CrewSubtitleOverlay _subs;
    private AudioSource _clickSrc, _voiceSrc;
    private Coroutine   _narration;

    // ── 지도 투영 (등장방형 + 위도 54° 보정) ──
    private const float ViewW = 1840f, ViewH = 1000f;                // 지도 창 = 화면 거의 전체
    private const float Lat0 = 51.4f, Lat1 = 56.4f;
    private const float K = ViewH / (Lat1 - Lat0);                    // 위도 1° = 200px
    private static readonly float CosLat = Mathf.Cos(54f * Mathf.Deg2Rad);
    private const float CenterLon = 27.65f;
    private static readonly float Lon0 = CenterLon - ViewW / (K * CosLat) * 0.5f;   // ≈ 19.8°E
    private static readonly float Lon1 = CenterLon + ViewW / (K * CosLat) * 0.5f;   // ≈ 35.5°E
    private static float MapW => ViewW;
    private static float MapH => ViewH;
    private static Vector2 Geo(float lat, float lon) => new Vector2((lon - Lon0) * CosLat * K, (lat - Lat0) * K);

    // ── 전략 지도 (동부전선 전체) 투영: 위도 52° 보정, 지도 창 높이에 맞춤 ──
    private const float SLon0 = 12f, SLon1 = 42f, SLat0 = 43.5f, SLat1 = 61f;
    private static readonly float SCos = Mathf.Cos(52f * Mathf.Deg2Rad);
    private static float SK => MapH / (SLat1 - SLat0);
    private static float SXOff => (MapW - (SLon1 - SLon0) * SCos * SK) * 0.5f;
    private static Vector2 SGeo(float lat, float lon) => new Vector2(SXOff + (lon - SLon0) * SCos * SK, (lat - SLat0) * SK);

    // 해안선 (단순화)
    private static readonly float[][] CoastBalticS = { new[]{54.3f,10.9f}, new[]{54.1f,12.1f}, new[]{53.95f,14.2f}, new[]{54.2f,15.6f}, new[]{54.6f,17.0f}, new[]{54.4f,18.6f}, new[]{54.65f,19.7f}, new[]{54.9f,20.5f}, new[]{55.7f,21.1f}, new[]{56.5f,21.0f}, new[]{57.4f,21.6f}, new[]{57.75f,22.6f}, new[]{57.0f,23.8f}, new[]{57.1f,24.3f}, new[]{58.0f,24.4f}, new[]{58.4f,24.5f}, new[]{59.0f,23.5f}, new[]{59.4f,24.7f}, new[]{59.5f,26.5f}, new[]{59.45f,28.0f}, new[]{59.9f,29.0f}, new[]{59.94f,30.25f} };
    private static readonly float[][] CoastFinland = { new[]{59.94f,30.25f}, new[]{60.2f,29.5f}, new[]{60.7f,28.7f}, new[]{60.5f,27.2f}, new[]{60.2f,25.6f}, new[]{60.1f,24.9f}, new[]{59.9f,23.4f}, new[]{60.2f,22.2f}, new[]{60.9f,21.5f}, new[]{61.70f,21.45f} };
    private static readonly float[][] CoastSweden  = { new[]{55.4f,12.9f}, new[]{56.0f,14.5f}, new[]{56.2f,15.6f}, new[]{57.3f,16.5f}, new[]{58.4f,16.8f}, new[]{59.3f,18.1f}, new[]{60.2f,18.4f}, new[]{60.9f,17.3f}, new[]{61.70f,17.20f} };
    // 노르웨이 남·서해안 (오슬로 피오르 → 크리스티안산 → 스타방에르 → 베르겐 → 지도 위쪽 끝)
    private static readonly float[][] CoastNorway  = { new[]{59.00f,11.15f}, new[]{59.40f,10.55f}, new[]{58.95f,9.80f}, new[]{58.40f,8.75f}, new[]{58.05f,7.80f}, new[]{58.00f,6.90f}, new[]{58.45f,5.75f}, new[]{58.95f,5.60f}, new[]{59.60f,5.30f}, new[]{60.40f,5.10f}, new[]{61.00f,4.95f}, new[]{61.60f,5.00f} };
    // 스웨덴 서·남해안 (노르웨이 국경 → 예테보리 → 말뫼 → 동해안 시작점)
    private static readonly float[][] CoastSwedenW = { new[]{59.00f,11.15f}, new[]{58.30f,11.40f}, new[]{57.70f,11.85f}, new[]{57.00f,12.25f}, new[]{56.60f,12.85f}, new[]{56.05f,12.60f}, new[]{55.60f,12.95f}, new[]{55.40f,12.90f} };
    // 덴마크 섬 (셸란 · 퓐)
    private static readonly float[][] CoastZealand = { new[]{56.10f,12.30f}, new[]{55.70f,12.60f}, new[]{55.25f,12.40f}, new[]{55.00f,12.10f}, new[]{55.15f,11.30f}, new[]{55.55f,10.95f}, new[]{55.95f,11.50f}, new[]{56.10f,12.30f} };
    private static readonly float[][] CoastFunen   = { new[]{55.60f,10.60f}, new[]{55.30f,10.95f}, new[]{55.00f,10.75f}, new[]{55.10f,10.10f}, new[]{55.50f,10.05f}, new[]{55.60f,10.60f} };   // 지도 축척상 유틀란트 해안과 안 겹치게 살짝 동쪽
    private static readonly float[][] CoastBlackN  = { new[]{43.5f,28.6f}, new[]{44.2f,28.65f}, new[]{45.2f,29.7f}, new[]{46.0f,30.3f}, new[]{46.5f,30.75f}, new[]{46.6f,31.5f}, new[]{46.3f,32.3f}, new[]{46.1f,33.6f}, new[]{45.4f,32.7f}, new[]{45.1f,33.3f}, new[]{44.6f,33.5f}, new[]{44.4f,34.2f}, new[]{44.9f,35.4f}, new[]{45.35f,36.5f}, new[]{45.0f,36.8f}, new[]{44.7f,37.8f}, new[]{44.1f,39.1f}, new[]{43.6f,39.7f} };
    private static readonly float[][] CoastAzov    = { new[]{45.35f,36.5f}, new[]{45.5f,35.4f}, new[]{46.15f,34.8f}, new[]{46.7f,35.5f}, new[]{46.75f,36.8f}, new[]{47.1f,37.6f}, new[]{47.2f,38.9f}, new[]{46.7f,38.3f}, new[]{46.0f,38.0f}, new[]{45.3f,37.3f}, new[]{45.0f,36.8f} };

    private static readonly float[][] CoastNorthSea = { new[]{50.10f,1.60f}, new[]{51.00f,2.40f}, new[]{51.40f,3.50f}, new[]{52.40f,4.60f}, new[]{53.40f,5.00f}, new[]{53.40f,6.90f}, new[]{53.60f,8.20f}, new[]{53.90f,8.70f}, new[]{54.90f,8.30f}, new[]{55.60f,8.10f}, new[]{56.70f,8.20f}, new[]{57.60f,10.00f}, new[]{57.00f,10.40f}, new[]{56.50f,10.30f}, new[]{55.60f,9.80f}, new[]{54.80f,9.90f}, new[]{54.30f,10.90f} };
    private static readonly float[][] CoastAdriatic = { new[]{43.60f,13.50f}, new[]{44.40f,12.30f}, new[]{45.40f,12.30f}, new[]{45.65f,13.75f}, new[]{45.30f,14.40f}, new[]{44.10f,15.20f}, new[]{43.50f,16.40f} };

    // 나라 경계 (1939년 개전 직전 기준, 지도 축척에 맞춘 대략적인 선) — 검은 실선
    private static readonly float[][][] Borders1939 =
    {
        // 폴란드–소련 (리가 조약선): 루마니아 접경 → 즈브루치강 → 프리퍄트 습지 → 민스크 서쪽 → 드비나강
        new[]{ new[]{48.50f,26.30f}, new[]{49.10f,26.15f}, new[]{49.70f,26.10f}, new[]{50.20f,26.30f}, new[]{50.60f,26.60f}, new[]{51.00f,27.00f},
               new[]{51.50f,27.40f}, new[]{51.90f,27.60f}, new[]{52.30f,27.40f}, new[]{52.70f,27.05f}, new[]{53.10f,26.95f}, new[]{53.50f,26.85f},
               new[]{53.95f,27.10f}, new[]{54.30f,27.25f}, new[]{54.70f,27.30f}, new[]{55.10f,27.50f}, new[]{55.50f,27.60f}, new[]{55.92f,27.45f} },
        // 폴란드–라트비아 (드비나강)
        new[]{ new[]{55.92f,27.45f}, new[]{55.88f,26.55f}, new[]{55.70f,26.60f} },
        // 폴란드–리투아니아
        new[]{ new[]{55.70f,26.60f}, new[]{55.45f,26.00f}, new[]{55.15f,25.60f}, new[]{54.95f,25.00f}, new[]{54.80f,24.55f},
               new[]{54.55f,24.15f}, new[]{54.25f,23.70f}, new[]{54.20f,23.30f}, new[]{54.36f,22.79f} },
        // 리투아니아–독일 (동프로이센, 네만강)
        new[]{ new[]{54.36f,22.79f}, new[]{54.65f,22.75f}, new[]{54.95f,22.75f}, new[]{55.08f,22.00f}, new[]{55.20f,21.40f}, new[]{55.30f,21.05f} },
        // 동프로이센 남쪽 (독일–폴란드)
        new[]{ new[]{54.36f,22.79f}, new[]{53.95f,22.70f}, new[]{53.50f,22.00f}, new[]{53.30f,21.40f}, new[]{53.15f,20.70f}, new[]{53.20f,19.90f},
               new[]{53.40f,19.30f}, new[]{53.75f,19.15f}, new[]{54.15f,19.30f} },
        // 독일–폴란드 서쪽 (폴란드 회랑 ~ 슐레지엔)
        new[]{ new[]{54.75f,17.55f}, new[]{54.25f,17.30f}, new[]{53.80f,17.15f}, new[]{53.30f,16.85f}, new[]{52.90f,16.30f}, new[]{52.50f,15.95f},
               new[]{52.10f,15.85f}, new[]{51.70f,16.30f}, new[]{51.35f,17.30f}, new[]{51.10f,18.10f}, new[]{50.60f,18.40f}, new[]{50.10f,18.55f}, new[]{49.90f,18.60f} },
        // 폴란드 남쪽 (체코슬로바키아·헝가리 접경, 카르파티아) → 루마니아 접경
        new[]{ new[]{49.90f,18.60f}, new[]{49.50f,19.00f}, new[]{49.25f,19.90f}, new[]{49.40f,21.00f}, new[]{49.25f,22.00f}, new[]{49.05f,22.60f},
               new[]{48.55f,23.00f}, new[]{48.20f,23.80f}, new[]{47.95f,24.85f}, new[]{48.10f,25.30f}, new[]{48.25f,25.90f}, new[]{48.50f,26.30f} },
        // 리투아니아–라트비아
        new[]{ new[]{56.07f,21.05f}, new[]{56.30f,21.70f}, new[]{56.40f,22.50f}, new[]{56.40f,23.50f}, new[]{56.30f,24.40f}, new[]{56.10f,25.20f},
               new[]{55.85f,26.00f}, new[]{55.70f,26.60f} },
        // 라트비아–소련
        new[]{ new[]{55.92f,27.45f}, new[]{56.35f,28.00f}, new[]{56.90f,28.05f}, new[]{57.40f,27.90f}, new[]{57.55f,27.40f} },
        // 라트비아–에스토니아
        new[]{ new[]{57.85f,24.35f}, new[]{57.80f,25.40f}, new[]{57.77f,26.05f}, new[]{57.55f,26.90f}, new[]{57.55f,27.40f} },
        // 에스토니아–소련 (페이푸스호 → 나르바)
        new[]{ new[]{57.55f,27.40f}, new[]{57.85f,27.80f}, new[]{58.30f,27.50f}, new[]{58.90f,27.60f}, new[]{59.35f,28.20f}, new[]{59.50f,28.05f} },
        // 핀란드–소련 (카렐리야 지협)
        new[]{ new[]{60.15f,29.55f}, new[]{60.45f,29.95f}, new[]{60.75f,30.40f}, new[]{61.00f,30.60f} },
        // 루마니아–소련 (드네스트르강)
        new[]{ new[]{48.50f,26.30f}, new[]{48.30f,27.20f}, new[]{48.15f,27.90f}, new[]{47.60f,28.80f}, new[]{47.00f,29.30f}, new[]{46.60f,29.90f}, new[]{46.30f,30.20f} },
        // 루마니아 서·남쪽 (헝가리·유고슬라비아·불가리아)
        new[]{ new[]{47.95f,24.85f}, new[]{47.95f,23.90f}, new[]{48.05f,23.00f}, new[]{47.40f,22.00f}, new[]{46.70f,21.30f}, new[]{46.15f,20.70f},
               new[]{45.80f,20.30f}, new[]{45.30f,21.10f}, new[]{44.80f,21.40f}, new[]{44.60f,22.50f}, new[]{44.00f,22.90f}, new[]{43.75f,24.00f},
               new[]{43.65f,25.00f}, new[]{43.90f,26.00f}, new[]{44.10f,27.30f}, new[]{43.75f,28.58f} },
        // ── 그 밖의 나라 경계 (헝가리·슬로바키아·유고슬라비아·서유럽·북유럽) ──
        // 독일(보헤미아·모라비아)–슬로바키아
        new[]{ new[]{49.62f,18.85f}, new[]{49.40f,18.30f}, new[]{49.00f,17.80f}, new[]{48.60f,17.10f}, new[]{48.12f,17.05f} },
        // 슬로바키아–헝가리 (다뉴브강 → 동쪽)
        new[]{ new[]{48.12f,17.05f}, new[]{47.85f,17.70f}, new[]{47.75f,18.30f}, new[]{47.95f,18.85f}, new[]{48.15f,19.60f}, new[]{48.35f,20.40f},
               new[]{48.55f,21.10f}, new[]{48.75f,21.80f}, new[]{49.10f,22.45f} },
        // 독일(오스트리아)–헝가리
        new[]{ new[]{48.12f,17.05f}, new[]{47.75f,16.90f}, new[]{47.45f,16.55f}, new[]{47.05f,16.45f}, new[]{46.87f,16.11f} },
        // 헝가리–유고슬라비아 (드라바강)
        new[]{ new[]{46.87f,16.11f}, new[]{46.50f,16.60f}, new[]{46.15f,17.40f}, new[]{45.85f,18.20f}, new[]{45.90f,18.90f}, new[]{46.15f,19.70f}, new[]{46.15f,20.70f} },
        // 독일(오스트리아)–유고슬라비아
        new[]{ new[]{46.87f,16.11f}, new[]{46.65f,15.60f}, new[]{46.60f,14.80f}, new[]{46.48f,13.70f} },
        // 이탈리아–유고슬라비아
        new[]{ new[]{46.48f,13.70f}, new[]{46.10f,13.60f}, new[]{45.70f,13.90f}, new[]{45.35f,14.35f} },
        // 유고슬라비아–불가리아
        new[]{ new[]{44.20f,22.68f}, new[]{43.85f,22.40f}, new[]{43.50f,22.55f} },
        // 독일(오스트리아)–이탈리아
        new[]{ new[]{46.48f,13.70f}, new[]{46.65f,12.40f}, new[]{47.00f,12.20f}, new[]{46.95f,11.10f}, new[]{46.62f,10.45f} },
        // 스위스–독일(오스트리아 포함)
        new[]{ new[]{46.62f,10.45f}, new[]{46.90f,10.45f}, new[]{47.05f,9.60f}, new[]{47.50f,9.60f}, new[]{47.65f,9.20f}, new[]{47.55f,8.50f}, new[]{47.58f,7.60f} },
        // 스위스–이탈리아
        new[]{ new[]{46.62f,10.45f}, new[]{46.40f,9.40f}, new[]{46.00f,8.90f}, new[]{46.05f,8.10f}, new[]{45.90f,7.00f} },
        // 스위스–프랑스
        new[]{ new[]{47.58f,7.60f}, new[]{47.30f,7.00f}, new[]{46.90f,6.45f}, new[]{46.40f,6.10f}, new[]{46.10f,6.80f}, new[]{45.90f,7.00f} },
        // 이탈리아–프랑스
        new[]{ new[]{45.90f,7.00f}, new[]{45.10f,6.70f}, new[]{44.40f,6.95f}, new[]{43.80f,7.50f} },
        // 독일–프랑스
        new[]{ new[]{47.58f,7.60f}, new[]{48.30f,7.75f}, new[]{48.97f,8.20f}, new[]{49.15f,7.00f}, new[]{49.45f,6.37f} },
        // 독일–룩셈부르크–벨기에–네덜란드
        new[]{ new[]{49.45f,6.37f}, new[]{49.80f,6.50f}, new[]{50.10f,6.10f}, new[]{50.35f,6.40f}, new[]{50.75f,6.02f}, new[]{51.10f,6.05f},
               new[]{51.50f,6.20f}, new[]{51.85f,6.10f}, new[]{52.20f,6.80f}, new[]{52.45f,7.00f}, new[]{52.85f,7.05f}, new[]{53.30f,7.20f} },
        // 프랑스–룩셈부르크·벨기에
        new[]{ new[]{49.45f,6.37f}, new[]{49.50f,5.50f}, new[]{49.80f,4.85f}, new[]{50.05f,4.20f}, new[]{50.40f,4.10f}, new[]{50.80f,3.20f}, new[]{51.08f,2.55f} },
        // 벨기에–룩셈부르크
        new[]{ new[]{50.10f,6.10f}, new[]{49.85f,5.80f}, new[]{49.55f,5.85f} },
        // 벨기에–네덜란드
        new[]{ new[]{50.75f,6.02f}, new[]{51.20f,5.80f}, new[]{51.30f,5.10f}, new[]{51.45f,4.40f}, new[]{51.35f,3.40f} },
        // 독일–덴마크
        new[]{ new[]{54.80f,8.65f}, new[]{54.85f,9.40f}, new[]{54.80f,9.95f} },
        // 노르웨이–스웨덴
        new[]{ new[]{59.00f,11.40f}, new[]{59.60f,11.80f}, new[]{60.20f,12.50f}, new[]{60.90f,12.30f}, new[]{61.70f,12.20f} },
    };

    // 나라 이름 (1944년 당시 상황)
    private struct Country { public string name, note; public float lat, lon; public int size; }   // size 0 = 기본(20), 작은 나라는 작게
    private static readonly Country[] StratCountries =
    {
        new Country { name = "폴란드",     note = "독일 점령",   lat = 52.0f,  lon = 19.6f },
        new Country { name = "리투아니아", note = "독일 점령",   lat = 55.75f, lon = 24.6f },   // 쾨니히스베르크와 안 겹치게
        new Country { name = "라트비아",   note = "독일 점령",   lat = 56.90f, lon = 26.6f },   // 리가·벨라루스 구역 상자 위쪽 선과 안 겹치게
        new Country { name = "에스토니아", note = "독일 점령",   lat = 58.75f, lon = 25.8f },
        new Country { name = "루마니아",   note = "추축국",      lat = 45.9f,  lon = 24.8f },
        new Country { name = "헝가리",     note = "추축국",      lat = 46.9f,  lon = 19.9f },
        new Country { name = "핀란드",     note = "추축 협력",   lat = 60.70f, lon = 25.4f },
        new Country { name = "스웨덴",     note = "중립",        lat = 59.9f,  lon = 15.0f },
        new Country { name = "노르웨이",   note = "독일 점령",   lat = 60.3f,  lon = 8.6f },
        new Country { name = "덴마크",     note = "독일 점령",   lat = 56.2f,  lon = 9.0f, size = 15 },
        new Country { name = "네덜란드",   note = "독일 점령",   lat = 52.25f, lon = 5.6f, size = 15 },
        new Country { name = "벨기에",     note = "독일 점령",   lat = 50.8f,  lon = 4.95f, size = 15 },
        new Country { name = "프랑스",     note = "독일 점령",   lat = 47.6f,  lon = 3.6f },
        new Country { name = "스위스",     note = "중립",        lat = 46.8f,  lon = 8.0f, size = 16 },
        new Country { name = "이탈리아",   note = "전장",        lat = 44.9f,  lon = 10.6f },
        new Country { name = "슬로바키아", note = "추축국",      lat = 48.95f, lon = 19.45f, size = 18 },
        new Country { name = "유고슬라비아", note = "독일 점령", lat = 44.4f,  lon = 18.6f },
    };

    private struct SCity { public string name; public float lat, lon; }
    private static readonly SCity[] StratCities =
    {
        new SCity { name = "베를린",     lat = 52.52f, lon = 13.40f }, new SCity { name = "바르샤바",   lat = 52.23f, lon = 21.01f },
        new SCity { name = "쾨니히스베르크", lat = 54.71f, lon = 20.51f }, new SCity { name = "리가",   lat = 56.95f, lon = 24.11f },
        new SCity { name = "레닌그라드", lat = 59.94f, lon = 30.31f }, new SCity { name = "모스크바",   lat = 55.75f, lon = 37.62f },
        new SCity { name = "키예프",     lat = 50.45f, lon = 30.52f }, new SCity { name = "오데사",     lat = 46.48f, lon = 30.73f },
        new SCity { name = "부쿠레슈티", lat = 44.43f, lon = 26.10f }, new SCity { name = "부다페스트", lat = 47.50f, lon = 19.04f },
        new SCity { name = "빈",         lat = 48.21f, lon = 16.37f }, new SCity { name = "프라하",     lat = 50.08f, lon = 14.44f },
        new SCity { name = "르보프",     lat = 49.84f, lon = 24.03f }, new SCity { name = "스몰렌스크", lat = 54.78f, lon = 32.05f },
        new SCity { name = "민스크",     lat = 53.90f, lon = 27.56f },
    };

    // 1944년 6월 22일 동부전선 (참고 지도 기준 단순화: 나르바 → 벨라루스 돌출부 → 코벨 → 카르파티아 → 드네스트르 하구)
    private static readonly float[][] EastFront =
    {
        new[]{59.45f,28.10f}, new[]{58.70f,27.95f}, new[]{57.80f,28.40f}, new[]{57.30f,28.45f}, new[]{56.30f,29.40f},
        new[]{55.55f,30.20f}, new[]{55.25f,30.75f}, new[]{54.30f,31.00f}, new[]{53.55f,30.60f}, new[]{52.85f,30.20f},
        new[]{52.10f,29.00f}, new[]{51.95f,27.50f}, new[]{51.60f,25.20f}, new[]{51.15f,24.80f}, new[]{50.10f,25.30f},
        new[]{49.50f,25.40f}, new[]{48.50f,25.00f}, new[]{47.90f,25.60f}, new[]{47.30f,27.20f}, new[]{47.00f,29.00f},
        new[]{46.85f,29.60f}, new[]{46.25f,30.20f},
    };

    // ── 색 ──
    private static readonly Color Paper   = new Color(0.80f, 0.76f, 0.66f);
    private static readonly Color Ink     = new Color(0.20f, 0.17f, 0.13f);
    private static readonly Color InkDim  = new Color(0.20f, 0.17f, 0.13f, 0.55f);
    private static readonly Color River   = new Color(0.27f, 0.40f, 0.52f, 0.85f);
    private static readonly Color German  = new Color(0.16f, 0.27f, 0.58f);
    private static readonly Color Soviet  = new Color(0.70f, 0.15f, 0.11f);
    private static readonly Color Gold    = new Color(0.85f, 0.72f, 0.20f);
    private static readonly Color BorderInk = new Color(0.07f, 0.06f, 0.05f, 0.85f);   // 나라 경계 (검은 실선)

    // ── 데이터 ──
    private struct City { public string name, note; public float lat, lon; public bool major; }
    private static readonly City[] Cities =
    {
        new City { name = "민스크",        lat = 53.90f, lon = 27.56f, major = true },
        new City { name = "비텝스크",      lat = 55.19f, lon = 30.20f, major = true },
        new City { name = "모길료프",      lat = 53.90f, lon = 30.33f, major = true },
        new City { name = "보브루이스크",  lat = 53.14f, lon = 29.22f, major = true },
        new City { name = "빌뉴스",        lat = 54.69f, lon = 25.28f, major = true },
        new City { name = "오르샤",        lat = 54.51f, lon = 30.42f },
        new City { name = "보리소프",      lat = 54.23f, lon = 28.50f },
        new City { name = "폴로츠크",      lat = 55.49f, lon = 28.78f },
        new City { name = "몰로데치노",    lat = 54.31f, lon = 26.85f },
        new City { name = "바라노비치",    lat = 53.13f, lon = 26.01f },
        new City { name = "브레스트",      lat = 52.10f, lon = 23.70f },
        new City { name = "스몰렌스크",    lat = 54.78f, lon = 32.05f },
        new City { name = "바르샤바",      lat = 52.23f, lon = 21.01f, major = true },
    };

    private static readonly float[][] Dnieper  = { new[]{54.78f,32.05f}, new[]{54.65f,31.20f}, new[]{54.51f,30.42f}, new[]{54.21f,30.29f}, new[]{53.90f,30.33f}, new[]{53.52f,30.25f}, new[]{53.09f,30.05f}, new[]{52.89f,30.03f}, new[]{52.36f,30.39f}, new[]{51.94f,30.80f}, new[]{51.45f,30.60f} };
    private static readonly float[][] Berezina = { new[]{54.95f,28.25f}, new[]{54.60f,28.55f}, new[]{54.23f,28.50f}, new[]{53.84f,28.99f}, new[]{53.45f,29.05f}, new[]{53.14f,29.22f}, new[]{52.63f,29.73f}, new[]{52.37f,30.32f} };
    private static readonly float[][] Dvina    = { new[]{55.35f,31.20f}, new[]{55.19f,30.20f}, new[]{55.35f,29.60f}, new[]{55.49f,28.78f}, new[]{55.57f,28.20f}, new[]{55.87f,26.53f}, new[]{56.10f,25.60f}, new[]{56.35f,24.90f} };
    private static readonly float[][] Neman    = { new[]{53.55f,27.25f}, new[]{53.48f,26.74f}, new[]{53.55f,25.90f}, new[]{53.41f,24.54f}, new[]{53.68f,23.83f}, new[]{54.00f,23.35f}, new[]{54.90f,23.90f}, new[]{55.08f,22.30f}, new[]{55.30f,21.30f} };
    private static readonly float[][] Vistula  = { new[]{51.40f,21.90f}, new[]{51.90f,21.40f}, new[]{52.23f,21.05f}, new[]{52.40f,20.60f}, new[]{52.60f,19.70f} };
    private static readonly float[][] Bug      = { new[]{51.40f,23.80f}, new[]{52.10f,23.65f}, new[]{52.60f,22.60f}, new[]{52.55f,21.30f}, new[]{52.42f,20.75f} };
    private static readonly float[][] CoastBaltic = { new[]{54.45f,19.70f}, new[]{54.70f,20.30f}, new[]{54.95f,20.20f}, new[]{55.30f,21.05f}, new[]{55.75f,21.08f}, new[]{56.40f,21.00f} };
    private static readonly float[][] Pripyat  = { new[]{51.75f,24.40f}, new[]{51.95f,25.30f}, new[]{52.11f,26.10f}, new[]{52.05f,27.00f}, new[]{51.95f,28.00f}, new[]{51.85f,29.20f}, new[]{51.50f,30.05f} };

    // 독일군 전선 (참고 지도 기준 단순화)
    private static readonly float[][] FrontJun22 = { new[]{56.30f,29.40f}, new[]{55.90f,29.60f}, new[]{55.55f,30.20f}, new[]{55.25f,30.75f}, new[]{54.75f,31.00f}, new[]{54.30f,31.00f}, new[]{53.95f,30.90f}, new[]{53.55f,30.60f}, new[]{53.20f,30.25f}, new[]{52.85f,30.20f}, new[]{52.45f,29.80f}, new[]{52.10f,29.00f}, new[]{51.95f,27.50f}, new[]{51.75f,25.50f}, new[]{51.50f,24.20f} };
    private static readonly float[][] FrontJul04 = { new[]{56.30f,27.20f}, new[]{55.60f,27.60f}, new[]{55.00f,27.20f}, new[]{54.40f,26.60f}, new[]{53.90f,26.40f}, new[]{53.45f,26.60f}, new[]{53.15f,26.20f}, new[]{52.60f,26.30f}, new[]{52.15f,26.00f}, new[]{51.80f,24.80f} };

    // 소련군 주공 화살표
    private static readonly float[][][] Arrows =
    {
        new[]{ new[]{55.95f,30.00f}, new[]{55.65f,29.10f}, new[]{55.48f,28.45f} },                         // 제1발트 → 폴로츠크
        new[]{ new[]{55.05f,31.25f}, new[]{54.60f,29.90f}, new[]{54.30f,28.80f}, new[]{54.08f,27.95f} },   // 제3벨라루스 → 보리소프 → 민스크
        new[]{ new[]{53.95f,31.05f}, new[]{53.90f,30.00f}, new[]{53.95f,29.05f} },                         // 제2벨라루스 → 모길료프 서쪽
        new[]{ new[]{52.80f,30.45f}, new[]{53.10f,29.35f}, new[]{53.40f,28.35f}, new[]{53.72f,27.80f} },   // 제1벨라루스 → 보브루이스크 → 민스크
        new[]{ new[]{53.05f,29.00f}, new[]{52.98f,27.60f}, new[]{53.08f,26.35f} },                         // 제1벨라루스 → 바라노비치
    };

    // 부대 표지 (군사 지도식: 상자 + 규모 기호). 위치는 참고 지도 기준 대략적인 배치
    private struct Unit { public string name, echelon, group; public float lat, lon; public bool soviet; }
    private static readonly Unit[] Units =
    {
        // 소련군
        new Unit { group = "unitsSoviet", name = "제1발트 전선군",      echelon = "XXXXX", lat = 56.18f, lon = 30.70f, soviet = true },
        new Unit { group = "unitsSoviet", name = "제3벨라루스 전선군",  echelon = "XXXXX", lat = 55.22f, lon = 31.45f, soviet = true },
        new Unit { group = "u5gta", name = "제5근위전차군",       echelon = "XXXX",  lat = 55.45f, lon = 32.70f, soviet = true },   // 처음엔 제3벨라루스 전선군 후방 예비
        new Unit { group = "unitsSoviet", name = "제2벨라루스 전선군",  echelon = "XXXXX", lat = 54.16f, lon = 31.50f, soviet = true },
        new Unit { group = "unitsSoviet", name = "제1벨라루스 전선군",  echelon = "XXXXX", lat = 52.85f, lon = 31.25f, soviet = true },
        // 독일군 (중부집단군)
        new Unit { group = "unitsGerman", name = "제3기갑군",           echelon = "XXXX",  lat = 55.98f, lon = 28.60f },   // 제1발트 화살표·전선과 안 겹치게 북서쪽
        new Unit { group = "u53", name = "제53군단",            echelon = "XXX",   lat = 55.50f, lon = 30.10f },
        new Unit { group = "unitsGerman", name = "제4군",               echelon = "XXXX",  lat = 53.62f, lon = 29.90f },
        new Unit { group = "unitsGerman", name = "제9군",               echelon = "XXXX",  lat = 52.72f, lon = 29.55f },
        new Unit { group = "unitsGerman", name = "제2군",               echelon = "XXXX",  lat = 52.28f, lon = 27.60f },
        new Unit { group = "u5pz", name = "제5기갑사단",         echelon = "XX",    lat = 54.45f, lon = 28.30f },
        new Unit { group = "ePz6", name = "제6기갑사단",         echelon = "XX",    lat = 54.92f, lon = 22.90f },   // 에필로그 전용: 빌뉴스 구출
        new Unit { group = "eRemnants", name = "제4군 잔존 병력", echelon = "",     lat = 53.90f, lon = 28.30f },   // 패배 장면 전용: 소규모 돌파
        new Unit { group = "u5kg", name = "제5기갑사단 전투단",  echelon = "XX",    lat = 53.74f, lon = 26.20f },   // 전선 안쪽
    };

    private class BattlePoint
    {
        public string title, date, place, shortName;
        public float lat, lon;
        public string[] lines;
        public bool playable;
        public int labelSide;          // 0 아래, 1 위, 2 왼쪽
        public RectTransform marker;
        public Image fill;
    }

    private readonly List<BattlePoint> _points = new List<BattlePoint>
    {
        new BattlePoint { shortName = "비텝스크", title = "비텝스크 포위전", date = "1944. 6. 22 ~ 27", place = "비텝스크 일대",
            lat = 55.19f, lon = 30.20f, lines = new[] {
                "소련 제1발트·제3벨라루스 전선군이 비텝스크를 남북에서 감싸며 돌파했다.",
                "도시를 지키던 독일 제53군단이 포위되어 6월 27일 무너졌다.",
                "바그라티온 작전에서 가장 먼저 붕괴한 지점이다." } },
        new BattlePoint { shortName = "오르샤·모길료프", title = "드네프르강 방어선", date = "1944. 6. 23 ~ 28", place = "오르샤 · 모길료프",
            lat = 54.20f, lon = 30.40f, labelSide = 2, lines = new[] {
                "독일 제4군이 지키던 드네프르강 방어선.",
                "오르샤가 6월 27일, 모길료프가 6월 28일에 함락되면서",
                "제4군은 베레지나강 쪽으로 밀려나기 시작했다." } },
        new BattlePoint { shortName = "보브루이스크", title = "보브루이스크 포위전", date = "1944. 6. 24 ~ 29", place = "베레지나강 하류",
            lat = 53.14f, lon = 29.22f, lines = new[] {
                "제1벨라루스 전선군이 프리퍄트 습지 북쪽에서 돌파했다.",
                "독일 제9군 주력이 보브루이스크 일대에서 포위되었고,",
                "도시는 6월 29일 함락되었다." } },
        new BattlePoint { shortName = "보리소프", title = "베레지나강 도하점", date = "1944. 6. 28 ~ 7. 1", place = "보리소프",
            lat = 54.23f, lon = 28.50f, lines = new[] {
                "급히 투입된 제5기갑사단이 베레지나강 도하점을 지키며",
                "소련 제5근위전차군의 진격을 늦추려 싸웠다.",
                "보리소프는 7월 1일 함락되었다." } },
        new BattlePoint { shortName = "민스크", title = "민스크 포위망", date = "1944. 7. 3", place = "벨라루스의 수도",
            lat = 53.90f, lon = 27.56f, lines = new[] {
                "7월 3일 소련군이 민스크에 진입했다.",
                "도시 동쪽에 남아 있던 독일 제4군 등 약 10만 명이 포위되었고,",
                "이 포위망은 7월 중순까지 소탕되었다." } },
        new BattlePoint { shortName = "최후의 방패", title = "작전명 : 최후의 방패", date = "1944. 7. 12", place = "민스크 서쪽",
            lat = 54.00f, lon = 26.15f, playable = true, labelSide = 2, lines = new[] {   // 7월 4·12일 전선 안쪽
                "제5기갑사단 — 전력 대부분 상실.",
                "남은 병력으로 전투단(Kampfgruppe)을 편성해 임시 방어선을 구축한다.",
                "후퇴하는 아군을 위해 시간을 벌어야 한다." } },
    };

    // ── 상태 ──
    private CanvasGroup   _root;
    private RectTransform _map, _view, _strat, _riversLayer;
    private List<Step> _story;
    private CanvasGroup   _mapCg, _stratCg;
    private readonly Dictionary<string, RectTransform> _groups = new Dictionary<string, RectTransform>();
    private readonly Dictionary<string, CanvasGroup> _groupCg = new Dictionary<string, CanvasGroup>();
    private readonly HashSet<string> _shown = new HashSet<string>();     // 이미 그려진 그룹
    private const float PastAlpha = 0.32f;                                 // 지난 단계 내용의 진하기
    private float   _zoom = 1f;
    private bool    _storyMode = true, _stepNext, _skipAll;
    private int  _selected = -1;
    private bool _busy = true;
    private bool _inEpilogue;
    private Sprite _ring, _disc;
    private Texture2D _paperTex;

    // 카드 (정보창) / 왼쪽 위 판
    private Text _cardKicker, _cardTitle, _cardMeta, _cardBody, _cardStatus;
    private Text _bannerStep, _bannerTitle, _bannerMeta, _hint;
    private GameObject _infoPanel;
    private GameObject _departBtn;
    private Coroutine _typeRoutine;

    // ─────────────────────────────────────────────────────
    /// <summary>에디터 메뉴 "Tools ▸ Title ▸ Preview Ending"이 남기는 표시 (Play 시작 시 정적 변수가 초기화되므로 PlayerPrefs 사용)</summary>
    public const string PreviewEndingKey = "TLT_PreviewEnding";
    public const string PreviewDefeatKey = "TLT_PreviewDefeat";

    private void Awake()
    {
#if UNITY_EDITOR
        if (PlayerPrefs.GetInt(PreviewEndingKey, 0) == 1)
        {
            PlayerPrefs.DeleteKey(PreviewEndingKey);
            EpilogueMode = true;
        }
        if (PlayerPrefs.GetInt(PreviewDefeatKey, 0) == 1)
        {
            PlayerPrefs.DeleteKey(PreviewDefeatKey);
            DefeatMode = true;
        }
#endif
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RuntimeUIKit.EnsureEventSystem();
        BuildSprites();
        Build();

        // 인게임 승무원 자막과 같은 컴포넌트 (이 씬과 함께 사라짐)
        var subGo = new GameObject("CrewSubtitleOverlay");
        subGo.transform.SetParent(transform, false);
        _subs = subGo.AddComponent<CrewSubtitleOverlay>();
        _clickSrc = gameObject.AddComponent<AudioSource>();
        _voiceSrc = gameObject.AddComponent<AudioSource>();
        _voiceSrc.outputAudioMixerGroup = radioGroup;

        if (ambience != null)
        {
            _ambience = gameObject.AddComponent<AudioSource>();
            _ambience.clip = ambience;
            _ambience.loop = true;
            _ambience.volume = 0f;
            _ambience.Play();
            StartCoroutine(FadeAudio(_ambience, ambienceVolume, 1.5f));
        }
    }

    private void OnDestroy()
    {
        if (_paperTex != null) Destroy(_paperTex);
    }

    // ── 작전 경과 브리핑 (단계별) ─────────────────────────
    private class Step
    {
        public string title, meta, body;
        public string speaker;                   // 비우면 narrationSpeaker("지휘본부")
        public string voicePath;                 // 비우면 Map/briefing_XX
        public string[] subs = new string[0];    // 지휘본부 자막 (한 줄씩)
        public int voice;                        // Resources/Map/briefing_XX
        public bool strategic;                   // 동부전선 전체 지도 단계 (끝나면 벨라루스로 확대)
        public List<Move> moves = new List<Move>();   // 이 단계의 부대 이동·소멸
        public List<Hl>   hls   = new List<Hl>();     // 공격한 부대 / 당한 부대 강조
        public string[]   pulseArrows = new string[0]; // 같이 강조할 공세 화살표
        public float lat, lon, zoom;
        public string[] reveal = new string[0];
        public int[] markers = new int[0];
        public float hold = 6f;
        public Vector4? front;                   // 에필로그·패배: 이 단계의 전선 (북·중·남 진행률, 추가 서쪽 이동). 1 넘으면 7월 4일 선보다 더 서쪽
        public string frontDate;
    }

    /// <summary>부대 표지 움직임: 위치 이동(lat/lon) 그리고/또는 흐려짐(fade, 포위·소멸 표현)</summary>
    private class Move
    {
        public string unit;
        public float lat = float.NaN, lon = float.NaN;
        public float fade = -1f;
        public float delay, dur;
    }
    /// <summary>강조: attacker = 빨간 테두리 깜빡임, 아니면 당한 부대 (금색 테두리 → 도장, cross면 X 표시)</summary>
    private class Hl
    {
        public string unit, stamp;
        public bool attacker, cross;
        public float delay;
    }
    private const bool ShowStamps = false;   // "후퇴/포위/섬멸" 도장과 X 표시 (사용자 요청으로 끔)

    private static Hl A(string unit, float delay = 1.0f) => new Hl { unit = unit, attacker = true, delay = delay };
    private static Hl V(string unit, string stamp, bool cross = false, float delay = 2.0f)
        => new Hl { unit = unit, stamp = stamp, cross = cross, delay = delay };

    private static Move M(string unit, float lat, float lon, float delay, float dur = 3f)
        => new Move { unit = unit, lat = lat, lon = lon, delay = delay, dur = dur };
    private static Move F(string unit, float fade, float delay, float dur = 1.2f)
        => new Move { unit = unit, fade = fade, delay = delay, dur = dur };

    private List<Step> BuildStory()
    {
        Step P(int i, float zoom, string[] subs, params string[] reveal) => new Step
        {
            title = _points[i].title, meta = $"{_points[i].date}   ·   {_points[i].place}",
            lat = _points[i].lat, lon = _points[i].lon, zoom = zoom, reveal = reveal, markers = new[] { i }, subs = subs
        };

        var list = new List<Step>
        {
            new Step { title = "동부전선", meta = "1944년 6월 22일", strategic = true,
                lat = 53.9f, lon = 27.65f, zoom = 1f, reveal = new[] { "s_front", "s_zone" },
                subs = new[] {
                    "1944년 6월, 동부전선. 전선은 발트해에서 흑해까지 이어져 있다.",
                    "그 한가운데, 벨라루스를 지키는 것이 중부집단군이다." } },
            new Step { title = "중부집단군의 돌출부", meta = "1944년 6월 · 벨라루스",
                lat = 53.9f, lon = 27.65f, zoom = 1f, reveal = new[] { "frontLive", "unitsGerman", "u53" },   // 제53군단도 처음부터 비텝스크에 (갑자기 나타나지 않게)
                subs = new[] {
                    "1944년 6월, 벨라루스. 중부집단군은 비텝스크에서 보브루이스크까지 이어진 돌출부를 지키고 있다.",
                    "북쪽부터 제3기갑군, 제4군, 제9군, 제2군이 전선을 맡고 있다." } },
            new Step { title = "바그라티온 작전 개시", meta = "1944. 6. 22 ~ 23",
                lat = 54.3f, lon = 29.4f, zoom = 1.3f, reveal = new[] { "unitsSoviet", "u5gta", "arrow0", "arrow1", "arrow2", "arrow3", "arrow4" },
                subs = new[] {
                    "6월 22일, 소련군 4개 전선군이 공세를 개시했다.",
                    "아군은 적의 주공을 우크라이나 방면으로 예상했으나, 적은 이곳 벨라루스를 노렸다." } },
            P(0, 2.0f, new[] {
                    "비텝스크. 제53군단이 남북에서 포위되었다.",
                    "6월 27일, 군단은 무너졌다." }, "pocketVitebsk", "u53"),
            P(1, 1.9f, new[] {
                    "드네프르강 방어선도 버티지 못했다.",
                    "오르샤는 27일, 모길료프는 28일 함락. 제4군은 베레지나강으로 밀려나고 있다." }),
            P(2, 1.9f, new[] {
                    "보브루이스크. 제9군 주력이 포위되었다.",
                    "6월 29일, 도시가 함락되었다." }, "pocketBobruisk"),
            P(3, 2.0f, new[] {
                    "보리소프. 급파된 제5기갑사단이 베레지나강 도하점에서 적 전차군을 막아섰다.",
                    "그러나 7월 1일, 보리소프도 함락되었다." }, "u5pz"),
            P(4, 1.8f, new[] {
                    "7월 3일, 민스크 함락.",
                    "도시 동쪽에서 제4군 등 약 10만 명이 포위되었다." }, "pocketMinsk"),
            new Step { title = "중부집단군 붕괴", meta = "1944. 7. 4",
                lat = 53.9f, lon = 27.65f, zoom = 1f,
                subs = new[] {
                    "불과 2주도 안 되어 전선은 250km 넘게 밀려났다.",
                    "중부집단군은 사실상 무너졌다." } },
            P(5, 1.9f, new[] {
                    "7월 12일, 민스크 서쪽. 제5기갑사단 전투단에 명령한다.",
                    "후퇴하는 아군을 위해, 이곳에서 시간을 벌어라." }, "u5kg"),
        };
        // 부대 움직임 (단계 번호: 0 동부전선, 1 돌출부, 2 작전 개시, 3 비텝스크, 4 드네프르, 5 보브루이스크,
        //                        6 보리소프, 7 민스크, 8 붕괴, 9 최후의 방패)
        list[2].moves.AddRange(new[] {      // 소련 4개 전선군 전진
            M("제1발트 전선군",     55.98f, 30.05f, 2.0f), M("제3벨라루스 전선군", 54.85f, 31.05f, 2.2f),   // 비텝스크 이름과 안 겹치게 조금 남동쪽
            M("제2벨라루스 전선군", 53.98f, 31.00f, 2.4f), M("제1벨라루스 전선군", 52.95f, 30.70f, 2.6f) });
        list[3].moves.Add(F("제53군단", 0.18f, 4.0f));                 // 비텝스크 포위 → 소멸
        list[3].moves.Add(M("제3기갑군", 56.00f, 27.95f, 1.5f, 3.5f));  // 비텝스크 북쪽이 뚫리며 서쪽으로 (전선 안쪽 유지)
        list[4].moves.AddRange(new[] {      // 제4군 후퇴, 제5근위전차군이 오르샤 북쪽 돌파구로 투입
            M("제4군", 53.72f, 29.05f, 2.0f), M("제5근위전차군", 54.78f, 30.15f, 2.6f, 3.5f) });
        list[5].moves.Add(F("제9군", 0.30f, 3.5f));                   // 보브루이스크 포위
        list[5].moves.Add(M("제2군", 52.45f, 26.60f, 1.5f, 3.5f));      // 남쪽 전선과 함께 물러남
        list[6].moves.AddRange(new[] {      // 보리소프로 돌진 → 제5기갑사단이 막아서다 보리소프 함락과 함께 서쪽으로 후퇴
            M("제5근위전차군", 54.62f, 29.05f, 1.8f), M("제5기갑사단", 54.40f, 27.75f, 5.2f, 2.8f),
            M("제3기갑군", 55.80f, 27.25f, 2.0f, 3.5f) });                 // 북쪽 전선과 함께 물러남
        list[7].moves.AddRange(new[] {      // 제4군, 민스크 동쪽 포위망에 갇힘
            M("제4군", 53.66f, 28.30f, 1.5f), F("제4군", 0.28f, 4.5f),   // 민스크 동쪽 포위망 안 (포위망 글자 아래)
            M("제2군", 52.50f, 25.95f, 2.0f, 3.5f),                     // 남쪽 전선과 함께 물러남
            M("제5기갑사단", 54.42f, 26.40f, 3.0f, 3.0f) });            // 제5기갑사단, 민스크 북서쪽으로 후퇴
        list[8].moves.AddRange(new[] {      // 소련군 전진, 남은 독일군 후퇴
            M("제3기갑군", 55.55f, 27.10f, 1.5f, 3.5f), M("제2군", 52.50f, 25.70f, 1.5f, 3.5f), M("제9군", 52.85f, 27.20f, 1.5f, 3.5f),
            M("제1발트 전선군",     55.95f, 28.60f, 2.0f, 3.5f), M("제3벨라루스 전선군", 54.80f, 28.40f, 2.0f, 3.5f),
            M("제5근위전차군",      54.45f, 27.95f, 2.2f, 3.5f), M("제2벨라루스 전선군", 53.95f, 29.60f, 2.2f, 3.5f),
            M("제5기갑사단",        54.50f, 26.05f, 1.5f, 3.5f),
            M("제1벨라루스 전선군", 52.60f, 28.90f, 2.4f, 3.5f) });
        list[9].moves.AddRange(new[] {      // 제5기갑사단, 서쪽으로 빠져나와 전투단으로
            M("제5기갑사단", 53.85f, 26.55f, 0.8f, 2.6f), F("제5기갑사단", 0f, 3.0f, 0.8f) });

        // 포위·섬멸 강조 (화살표: 0 제1발트, 1 제3벨라루스, 2 제2벨라루스, 3 제1벨라루스→민스크, 4 제1벨라루스→바라노비치)
        list[3].hls.AddRange(new[] { A("제1발트 전선군"), A("제3벨라루스 전선군", 1.2f), V("제53군단", "섬멸", cross: true, delay: 1.6f) });
        list[3].pulseArrows = new[] { "arrow0", "arrow1" };
        list[4].hls.AddRange(new[] { A("제3벨라루스 전선군"), A("제2벨라루스 전선군", 1.2f), A("제5근위전차군", 2.6f), V("제4군", "후퇴", delay: 1.4f) });
        list[4].pulseArrows = new[] { "arrow1", "arrow2" };
        list[5].hls.AddRange(new[] { A("제1벨라루스 전선군"), V("제9군", "포위", delay: 1.4f) });
        list[5].pulseArrows = new[] { "arrow3", "arrow4" };
        list[6].hls.AddRange(new[] { A("제5근위전차군", 1.6f), V("제5기갑사단", "저지", delay: 2.4f) });
        list[6].pulseArrows = new[] { "arrow1" };
        list[7].hls.AddRange(new[] { A("제3벨라루스 전선군"), A("제1벨라루스 전선군", 1.2f), V("제4군", "포위·섬멸", cross: true, delay: 2.2f) });
        list[7].pulseArrows = new[] { "arrow1", "arrow3" };

        for (int i = 0; i < list.Count; i++) list[i].voice = i + 1;
        return list;
    }

    private IEnumerator Start()
    {
        _root.alpha = 0f;
        foreach (var g in _groups.Values) SetRevealed(g, 0f);
        foreach (var p in _points) p.marker.localScale = Vector3.zero;
        _departBtn.SetActive(false);
        SetZoom(1f, MapCenterGeo());

        if (DefeatMode)
        {
            DefeatMode = false;
            EpilogueMode = false;
            yield return RunEpilogue(defeat: true);
            yield break;
        }
        if (EpilogueMode)
        {
            EpilogueMode = false;
            yield return RunEpilogue();
            yield break;
        }

        var story = BuildStory();
        _story = story;
        bool strategicFirst = story.Count > 0 && story[0].strategic;
        _stratCg.alpha = strategicFirst ? 1f : 0f;
        _mapCg.alpha   = strategicFirst ? 0f : 1f;

        yield return FadeRoot(0f, 1f, 0.8f);

        for (int i = 0; i < story.Count && !_skipAll; i++)
            yield return RunStep(story[i], i, story.Count);

        StopNarration();
        if (_strat.gameObject.activeSelf) ShowTheaterMap();

        // 건너뛰었으면 남은 부대 움직임도 최종 상태로
        foreach (var st in _story) foreach (var mv in st.moves) FinishMove(mv);
        foreach (var st in _story)
            foreach (var hl in st.hls)
                if (ShowStamps && hl.stamp != null && _unitRt.ContainsKey(hl.unit) && _unitRt[hl.unit].Find("Stamp") == null)
                    MakeStamp(hl.unit, hl.stamp, hl.cross);

        SetFrontStage(FrontStages.Length - 1, instant: _skipAll);
        // 건너뛰었거나 끝났으면 전부 그려진 상태로 (전체는 차분하게, 우리 전투단·현재 전선만 진하게)
        foreach (var kv in _groups) SetRevealed(kv.Value, IsEpilogueGroup(kv.Key) ? 0f : 1f);
        foreach (var kv in _groupCg)
            kv.Value.alpha = kv.Key == "u5kg" || kv.Key == "frontLive" ? 1f : 0.55f;
        foreach (var p in _points) if (p.marker.localScale.x < 0.5f) StartCoroutine(Pop(p.marker));

        // 자유 선택: 전체 지도로 물러난 뒤 출격 가능 지점 선택
        yield return FocusTo(MapCenterGeo(), 1f, 1.4f);
        _storyMode = false;
        _busy = false;
        Select(_points.FindIndex(p => p.playable));
    }

    private static bool IsEpilogueGroup(string key) => key.Length > 1 && key[0] == 'e' && char.IsUpper(key[1]);

    // ── 엔딩 에필로그 ────────────────────────────────────
    /// <summary>
    /// 브리핑이 끝난 상태의 지도에서 시작해, 전투단의 철수·재정비와 다음 작전(빌뉴스 방면 출동) 명령을 단계별로 보여준다.
    /// 끝나면 로고·다음 작전 예고·감사 문구 → 타이틀.
    /// </summary>
    private IEnumerator RunEpilogue(bool defeat = false)
    {
        // 브리핑 최종 상태로 즉시 세팅
        _story = BuildStory();
        foreach (var st in _story) foreach (var mv in st.moves) FinishMove(mv);
        SetFrontStage(FrontStages.Length - 1, instant: true);
        foreach (var kv in _groups) SetRevealed(kv.Value, IsEpilogueGroup(kv.Key) ? 0f : 1f);
        foreach (var kv in _groupCg) { kv.Value.alpha = 0.45f; if (!IsEpilogueGroup(kv.Key)) _shown.Add(kv.Key); }
        // 엔딩에서는 "최후의 방패" 작전 지점 표시를 처음부터 숨김 (전투단 표지와 겹침). 패배는 돌파 때 지움
        foreach (var p in _points) p.marker.localScale = (p.playable && !defeat) ? Vector3.zero : Vector3.one;
        _strat.gameObject.SetActive(false);
        _stratCg.alpha = 0f;
        _mapCg.alpha = 1f;
        SetZoom(1f, MapCenterGeo());

        yield return FadeRoot(0f, 1f, 1.0f);

        _inEpilogue = true;
        _inDefeat = defeat;
        var epi = defeat ? BuildDefeat() : BuildEpilogue();
        if (defeat)   // 돌파 화살표가 지나갈 때 "최후의 방패" 작전 지점 표시를 지움
            foreach (var p in _points) if (p.playable) StartCoroutine(ShrinkMarker(p.marker, 2.2f, 1.2f));
        for (int i = 0; i < epi.Count && !_skipAll; i++)
            yield return RunStep(epi[i], i, epi.Count);
        StopNarration();

        yield return defeat ? DefeatCard() : EndCard();
    }

    private bool _inDefeat;

    /// <summary>
    /// 패배: 우리 전차가 격파되어 방어선이 돌파당함 → 제4군 탈출 지원 중지 → 신규 저지선으로 철수 명령. 전부 지휘본부 무전.
    /// 음성: Resources/Map/defeat_01 ~ 03 (없으면 자막만)
    /// </summary>
    private List<Step> BuildDefeat()
    {
        var list = new List<Step>
        {
            new Step { title = "방어선 돌파", meta = "1944. 7. 12   ·   민스크 서쪽",
                lat = 54.05f, lon = 26.75f, zoom = 1.9f, front = new Vector4(1.10f, 1.75f, 1.05f, 0f), frontDate = "7월 12일", reveal = new[] { "eBreakthrough" }, pulseArrows = new[] { "eBreakthrough" },
                subs = new[] { "젠장! 전투단과의 교신이 두절됐다!",
                               "반복한다! 민스크 서쪽 방어선이 뚫렸다!" } },
            new Step { title = "탈출 지원 중지", meta = "1944. 7. 12 밤",
                lat = 54.00f, lon = 27.40f, zoom = 1.4f, front = new Vector4(1.20f, 1.85f, 1.15f, 0f), frontDate = "7월 12일", reveal = new[] { "eRemnants" },
                subs = new[] { "제4군 탈출로 확보 작전을 중지한다.",
                               "포위된 부대는 소규모로 나뉘어 각자 서쪽으로 돌파하라!" } },
            new Step { title = "철수 명령", meta = "1944. 7. 13",
                lat = 53.90f, lon = 27.00f, zoom = 1.0f, front = new Vector4(1.60f, 1.90f, 1.40f, 0f), frontDate = "7월 13일",
                subs = new[] { "이 명령을 수신한 전 부대는 즉시 서쪽 신규 저지선으로 철수하라! 이상." } },
        };

        // ① 제5근위전차군이 전투단을 뚫고 서쪽으로, 전투단은 흐려지며 사라짐
        list[0].hls.Add(A("제5근위전차군", 0.8f));
        list[0].hls.Add(V("제5기갑사단 전투단", null, delay: 2.0f));
        list[0].moves.AddRange(new[] {
            M("제5근위전차군", 54.12f, 25.75f, 1.2f, 5.0f),
            F("제5기갑사단 전투단", 0.12f, 2.6f, 2.0f) });
        // ② 포위망 속 제4군이 빠져나오려다 사라짐, 제3벨라루스 전선군이 서쪽을 막음
        list[1].hls.Add(A("제3벨라루스 전선군", 1.0f));
        list[1].moves.Add(M("제3기갑군", 55.45f, 26.50f, 1.0f, 4.0f));       // 북쪽 전선과 함께 물러남
        // 포위망의 제4군 본대는 사라지고, 잔존 병력만 흐릿하게 흩어져 서쪽으로 빠져나감
        list[1].moves.AddRange(new[] {
            F("제4군", 0f, 1.0f, 2.5f),
            M("제4군 잔존 병력", 53.95f, 26.95f, 1.4f, 6.0f), F("제4군 잔존 병력", 0.55f, 4.0f, 3.0f),
            M("제3벨라루스 전선군", 54.70f, 26.70f, 1.0f, 4.0f) });
        // ③ 독일군이 먼저 서쪽 새 저지선으로 물러나고, 소련군 전 전선이 뒤따라 서쪽으로
        list[2].moves.AddRange(new[] {
            M("제3기갑군", 55.30f, 25.50f, 0.3f, 4.0f), M("제9군", 53.05f, 24.90f, 0.3f, 4.0f),   // 제3기갑군: 제1발트 전선군·왼쪽 위 안내판과 안 겹치게
            M("제2군",     52.55f, 24.40f, 0.3f, 4.0f),
            M("제4군 잔존 병력", 53.85f, 24.75f, 0.5f, 5.0f), F("제4군 잔존 병력", 0.30f, 2.5f, 3.0f) });
        list[2].moves.AddRange(new[] {
            M("제1발트 전선군",     55.70f, 26.40f, 0.8f, 4.0f), M("제3벨라루스 전선군", 54.75f, 25.90f, 1.0f, 4.0f),
            M("제2벨라루스 전선군", 53.60f, 25.80f, 1.2f, 4.0f), M("제1벨라루스 전선군", 52.90f, 25.60f, 1.4f, 4.0f),
            M("제5근위전차군",      54.20f, 25.20f, 1.6f, 4.0f) });

        for (int i = 0; i < list.Count; i++) list[i].voicePath = $"Map/defeat_{i + 1:00}";
        return list;
    }

    private IEnumerator ShrinkMarker(RectTransform marker, float delay, float dur)
    {
        if (marker == null) yield break;
        yield return new WaitForSecondsRealtime(delay);
        Vector3 from = marker.localScale;
        for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
        {
            marker.localScale = Vector3.Lerp(from, Vector3.zero, Mathf.SmoothStep(0f, 1f, t / dur));
            yield return null;
        }
        marker.localScale = Vector3.zero;
    }

    /// <summary>패배 카드: "작전 실패" → Enter(또는 10초) → 타이틀</summary>
    private IEnumerator DefeatCard()
    {
        var cg = RuntimeUIKit.CreateCanvas("DefeatCard", 31000, transform);
        RuntimeUIKit.AddPanel(cg.transform, new Color(0f, 0f, 0f, 0.90f));
        cg.alpha = 0f;

        var red = new Color(0.85f, 0.25f, 0.22f, 1f);
        RuntimeUIKit.AddText(cg.transform, "작전 실패", 72, red, new Vector2(0f, 30f), new Vector2(1400f, 100f), bold: true);
        var hint = RuntimeUIKit.AddText(cg.transform, "[ Enter ]  타이틀로", 20, RuntimeUIKit.Dim, new Vector2(0f, -60f), new Vector2(600f, 40f));

        float t = 0f;
        while (t < 1.5f) { t += Time.unscaledDeltaTime; cg.alpha = t / 1.5f; yield return null; }
        cg.alpha = 1f;

        _stepNext = false; _skipAll = false;
        t = 0f;
        while (t < 10f && !_stepNext && !_skipAll)
        {
            t += Time.unscaledDeltaTime;
            hint.color = new Color(hint.color.r, hint.color.g, hint.color.b, 0.4f + 0.4f * Mathf.Sin(t * 2.5f));
            yield return null;
        }
        yield return LeaveTo(titleSceneName);
    }

    private List<Step> BuildEpilogue()
    {
        Vector2 rg = new Vector2(54.15f, 24.80f);   // 재정비 지점 (빌뉴스 남서쪽 후방 — 7월 13일 전선 안쪽, 빌뉴스는 바깥)
        var list = new List<Step>
        {
            new Step { title = "최후의 방패", meta = "1944. 7. 12   ·   민스크 서쪽",
                lat = 54.00f, lon = 26.60f, zoom = 1.9f, front = new Vector4(1f, 1f, 1f, 0f), frontDate = "7월 12일",
                subs = new[] { "수고했다, 티거 300! 귀관의 분전 덕분에 방어선은 끝까지 무너지지 않았다.",
                               "그 덕에 제5기갑사단 주력과 제4군 잔존 병력이 무사히 후퇴할 시간을 벌 수 있었다." } },
            new Step { title = "재정비", meta = "1944. 7. 12 밤   ·   후방 집결지",
                lat = 54.15f, lon = 26.20f, zoom = 1.7f, front = new Vector4(1.10f, 1.08f, 1.04f, 0f), frontDate = "7월 12일",
                subs = new[] { "큰 피해를 입은 전투단은 서쪽 후방 집결지로 물러나 재정비에 들어간다.",
                               "남은 전차를 정비하고, 연료와 탄약을 보급받도록." } },
            new Step { title = "빌뉴스 포위", meta = "1944. 7. 13   ·   빌뉴스",
                lat = 54.60f, lon = 26.10f, zoom = 1.5f, front = new Vector4(2.20f, 1.68f, 1.15f, 0f), frontDate = "7월 13일", reveal = new[] { "eArrowVilnius", "ePocketVilnius", "ePz6" },
                pulseArrows = new[] { "eArrowVilnius" },
                subs = new[] { "현재 상황을 알린다. 소련 제3벨라루스 전선군이 전선을 돌파하여 빌뉴스로 접근, 포위 중이다.",
                               "도시 안에는 슈타헬 소장의 요새 수비대가 고립되어 있다." } },
            new Step { title = "다음 작전 명령", meta = "1944. 7. 13   ·   빌뉴스 방면",
                lat = 54.45f, lon = 25.70f, zoom = 1.8f, front = new Vector4(2.20f, 1.68f, 1.15f, 0f), frontDate = "7월 13일", reveal = new[] { "eArrow6pz", "eArrowOrder" },
                pulseArrows = new[] { "eArrowOrder", "eArrow6pz" },
                subs = new[] { "전투단은 재정비를 마치는 대로 빌뉴스 방면으로 출동하라.",
                               "제6기갑사단과 협동하여 수비대를 구출할 수 있도록 탈출로를 확보한다.",
                               "이것이 귀관들의 다음 임무다. 이상." } },
        };

        // 움직임·강조
        // 전투단이 버텨서 제5근위전차군이 살짝 밀려남 (둘 다 강조)
        list[0].hls.Add(A("제5근위전차군", 0.6f));
        list[0].hls.Add(V("제5기갑사단 전투단", null, delay: 1.0f));
        list[0].moves.Add(M("제5근위전차군", 54.52f, 28.40f, 1.4f, 3.0f));
        list[0].moves.AddRange(new[] {
            M("제4군", 54.10f, 24.60f, 1.6f, 5.5f), F("제4군", 0.4f, 1.0f, 1.5f),   // 7월 13일 전선 안쪽까지 빠져나감      // 포위망 잔존 병력이 흐린 채로 서쪽으로 빠져나감
            M("제5기갑사단 전투단", 53.98f, 26.30f, 4.5f, 3.0f), F("제5기갑사단 전투단", 0.55f, 4.5f, 3.0f) });   // 큰 피해, 후퇴 시작
        list[1].moves.AddRange(new[] { M("제5기갑사단 전투단", rg.x, rg.y, 0.8f, 5.0f), F("제4군", 0.15f, 2.5f) });
        list[2].hls.Add(A("제3벨라루스 전선군"));
        list[2].moves.Add(M("제3벨라루스 전선군", 55.02f, 26.35f, 1.2f, 3.5f));
        list[2].moves.Add(M("제6기갑사단", 54.94f, 23.55f, 2.5f, 5.0f));       // 서쪽에서 천천히 접근
        list[2].moves.AddRange(new[] {                                       // 북서쪽(리투아니아 방면)으로 물러나며 빠짐 — 제6기갑사단과 안 겹치게
            M("제3기갑군", 55.35f, 23.60f, 1.0f, 4.5f), F("제3기갑군", 0f, 2.5f, 2.5f) });
        list[2].moves.Add(M("제2군", 52.55f, 25.05f, 1.0f, 4.5f));
        list[3].hls.Add(V("제5기갑사단 전투단", null, delay: 0.8f));
        list[3].moves.Add(F("제5기갑사단 전투단", 1f, 0.3f, 1.5f));          // 재정비 완료
        list[3].hls.Add(V("제6기갑사단", null, delay: 2.2f));
        list[3].moves.Add(M("제6기갑사단", 54.95f, 24.25f, 0.6f, 5.5f));

        for (int i = 0; i < list.Count; i++) list[i].voicePath = $"Map/epilogue_{i + 1:00}";
        return list;
    }

    /// <summary>마지막 카드: 지도 위를 어둡게 덮고 로고·다음 작전 예고·감사 문구 → Enter(또는 10초) → 타이틀</summary>
    private IEnumerator EndCard()
    {
        var cg = RuntimeUIKit.CreateCanvas("EndCard", 31000, transform);
        RuntimeUIKit.AddPanel(cg.transform, new Color(0f, 0f, 0f, 0.88f));
        cg.alpha = 0f;

        var logoTex = Resources.Load<Texture2D>("Title/title_logo");
        if (logoTex != null)
        {
            var logo = new GameObject("Logo", typeof(RectTransform), typeof(RawImage));
            logo.transform.SetParent(cg.transform, false);
            var lr = logo.GetComponent<RectTransform>();
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0.5f, 0.5f);
            float lw = 760f;
            lr.sizeDelta = new Vector2(lw, lw * logoTex.height / logoTex.width);
            lr.anchoredPosition = new Vector2(0f, 60f);
            logo.GetComponent<RawImage>().texture = logoTex;
        }
        else RuntimeUIKit.AddText(cg.transform, "THE LAST TIGER", 90, Gold, new Vector2(0f, 60f), new Vector2(1600f, 120f), bold: true);

        RuntimeUIKit.AddText(cg.transform, "다음 작전  ·  빌뉴스 방면", 34, Gold, new Vector2(0f, -95f), new Vector2(1400f, 56f), bold: true);
        RuntimeUIKit.AddText(cg.transform, "— 준비 중 —", 22, RuntimeUIKit.Dim, new Vector2(0f, -140f), new Vector2(1000f, 40f));
        RuntimeUIKit.AddText(cg.transform, "플레이해 주셔서 감사합니다", 26, RuntimeUIKit.Body, new Vector2(0f, -205f), new Vector2(1400f, 50f));
        var hint = RuntimeUIKit.AddText(cg.transform, "[ Enter ]", 20, RuntimeUIKit.Dim, new Vector2(0f, -270f), new Vector2(600f, 40f));

        float t = 0f;
        while (t < 1.5f) { t += Time.unscaledDeltaTime; cg.alpha = t / 1.5f; yield return null; }
        cg.alpha = 1f;

        _stepNext = false; _skipAll = false;
        t = 0f;
        while (t < 10f && !_stepNext && !_skipAll)
        {
            t += Time.unscaledDeltaTime;
            hint.color = new Color(hint.color.r, hint.color.g, hint.color.b, 0.4f + 0.4f * Mathf.Sin(t * 2.5f));
            yield return null;
        }
        yield return LeaveTo(titleSceneName);
    }

    private IEnumerator RunStep(Step st, int index, int count)
    {
        _stepNext = false;
        ShowStoryCard(st, index, count);
        if (st.front.HasValue) SetFront(st.front.Value, st.frontDate, instant: false);
        else if (!_inEpilogue) SetFrontStage(index, instant: false);

        // 지휘본부 무전: 음성 길이(없으면 자막 읽는 시간)만큼 이 단계를 유지
        float narrationLen = StartNarration(st);
        st.hold = Mathf.Max(3.5f, 1.2f + narrationLen + 0.8f);

        const float moveDur = 1.8f;
        Vector2 fromPos = _map.anchoredPosition; float fromZoom = _zoom;
        Vector2 toPos = PosFor(new Vector2(st.lat, st.lon), st.zoom);

        var groups = new List<RectTransform>();
        foreach (var k in st.reveal) if (_groups.TryGetValue(k, out var g)) groups.Add(g);

        // 지난 단계 내용은 흐리게, 이번 단계 내용은 진하게
        var fadeFrom = new Dictionary<CanvasGroup, float>();
        var fadeTo   = new Dictionary<CanvasGroup, float>();
        foreach (var kv in _groupCg)
        {
            bool current = System.Array.IndexOf(st.reveal, kv.Key) >= 0
                        || (kv.Key == "frontLive" && _shown.Contains(kv.Key));   // 움직이는 전선은 늘 진하게
            if (!current && !_shown.Contains(kv.Key)) continue;
            fadeFrom[kv.Value] = kv.Value.alpha;
            fadeTo[kv.Value]   = current ? 1f : PastAlpha;
        }
        foreach (var k in st.reveal) _shown.Add(k);

        // 이번 단계에서 움직이는 부대의 그룹도 진하게
        foreach (var mv in st.moves)
            if (_unitGroupKey.TryGetValue(mv.unit, out var gk) && _groupCg.TryGetValue(gk, out var gcg))
            { fadeFrom[gcg] = gcg.alpha; fadeTo[gcg] = 1f; }

        // 강조 테두리 (처음엔 투명) — 부대 묶음 안에 만들어 이동을 따라감
        var frames  = new Dictionary<Hl, CanvasGroup>();
        var stamped = new HashSet<Hl>();
        foreach (var hl in st.hls)
        {
            if (!_unitRt.ContainsKey(hl.unit)) continue;
            frames[hl] = MakeHighlightFrame(hl.unit, hl.attacker ? new Color(1f, 0.30f, 0.18f) : new Color(1f, 0.80f, 0.20f));
            if (_unitGroupKey.TryGetValue(hl.unit, out var hk) && _groupCg.TryGetValue(hk, out var hcg))
            { fadeFrom[hcg] = hcg.alpha; fadeTo[hcg] = 1f; }
        }

        var moveFrom  = new Dictionary<Move, Vector2>();
        var alphaFrom = new Dictionary<Move, float>();
        foreach (var mv in st.moves)
        {
            if (!_unitRt.ContainsKey(mv.unit)) continue;
            moveFrom[mv]  = _unitRt[mv.unit].anchoredPosition;
            alphaFrom[mv] = _unitCg[mv.unit].alpha;
        }

        float t = 0f;
        bool[] popped = new bool[st.markers.Length];
        while (t < st.hold)
        {
            if (_stepNext || _skipAll) break;
            t += Time.unscaledDeltaTime;

            float f = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.9f));
            foreach (var kv in fadeTo) kv.Key.alpha = Mathf.Lerp(fadeFrom[kv.Key], kv.Value, f);

            // 공격 부대·당한 부대 강조 (깜빡임) → 당한 부대에 도장
            foreach (var kv in frames)
            {
                float t0 = t - kv.Key.delay;
                const float span = 3.2f;
                kv.Value.alpha = t0 < 0f || t0 > span ? 0f
                    : (0.55f + 0.45f * Mathf.Sin(t0 * 7f)) * Mathf.Clamp01(Mathf.Min(t0 / 0.3f, (span - t0) / 0.4f));
                if (ShowStamps && kv.Key.stamp != null && !stamped.Contains(kv.Key) && t0 >= 2.0f)
                {
                    stamped.Add(kv.Key);
                    StartCoroutine(Pop(MakeStamp(kv.Key.unit, kv.Key.stamp, kv.Key.cross)));
                }
            }
            // 공세 화살표 맥박
            foreach (var key in st.pulseArrows)
                if (_groupCg.TryGetValue(key, out var acg))
                    acg.alpha = t > 0.8f && t < 5f ? 0.55f + 0.45f * Mathf.Sin(t * 6f) : 1f;

            // 부대 이동·흐려짐
            foreach (var mv in st.moves)
            {
                if (!moveFrom.ContainsKey(mv)) continue;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - mv.delay) / mv.dur));
                if (!float.IsNaN(mv.lat))
                    _unitRt[mv.unit].anchoredPosition = Vector2.Lerp(moveFrom[mv], Geo(mv.lat, mv.lon), k);
                if (mv.fade >= 0f)
                    _unitCg[mv.unit].alpha = Mathf.Lerp(alphaFrom[mv], mv.fade, k);
            }

            // 카메라 이동 (확대/이동)
            float c = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / moveDur));
            ApplyView(Vector2.Lerp(fromPos, toPos, c), Mathf.Lerp(fromZoom, st.zoom, c));

            // 이동이 반쯤 끝나면 전황이 하나씩 그려짐
            for (int i = 0; i < groups.Count; i++)
            {
                float start = moveDur * 0.5f + i * 0.55f;
                SetRevealed(groups[i], Mathf.Clamp01((t - start) / 1.3f));
            }
            for (int j = 0; j < st.markers.Length; j++)
            {
                if (!popped[j] && t > moveDur * 0.8f + j * 0.3f)
                {
                    popped[j] = true;
                    StartCoroutine(Pop(_points[st.markers[j]].marker));
                    _selected = st.markers[j];
                }
            }
            yield return null;
        }

        StopNarration();

        // 넘긴 경우: 이 단계 상태를 즉시 완성
        foreach (var kv in fadeTo) kv.Key.alpha = kv.Value;
        foreach (var kv in frames) if (kv.Value != null) Destroy(kv.Value.gameObject);
        foreach (var hl in st.hls)
            if (ShowStamps && hl.stamp != null && !stamped.Contains(hl) && _unitRt.ContainsKey(hl.unit)) MakeStamp(hl.unit, hl.stamp, hl.cross);
        foreach (var key in st.pulseArrows) if (_groupCg.TryGetValue(key, out var acg2)) acg2.alpha = 1f;
        foreach (var mv in st.moves) FinishMove(mv);
        ApplyView(toPos, st.zoom);
        foreach (var g in groups) SetRevealed(g, 1f);
        for (int j = 0; j < st.markers.Length; j++)
            if (!popped[j]) _points[st.markers[j]].marker.localScale = Vector3.one;

        if (st.strategic && !_skipAll) yield return ZoomIntoTheater(2.2f);
    }

    /// <summary>부대 표지 둘레의 굵은 강조 테두리 (CanvasGroup으로 깜빡임)</summary>
    private CanvasGroup MakeHighlightFrame(string unit, Color c)
    {
        var box = _unitRt[unit];
        Vector2 sz = _unitSize[unit] + new Vector2(16f, 14f);
        var frame = NewRect("Highlight", box);
        frame.anchorMin = frame.anchorMax = Vector2.zero;
        frame.sizeDelta = Vector2.zero;
        var cg = frame.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        var glow = Img(frame, Vector2.zero, sz + new Vector2(10f, 10f), new Color(c.r, c.g, c.b, 0.18f), null);
        glow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        Vector2 bl = -sz * 0.5f, tr = sz * 0.5f, br = new Vector2(tr.x, bl.y), tl = new Vector2(bl.x, tr.y);
        Seg(frame, bl, br, 4f, c); Seg(frame, br, tr, 4f, c); Seg(frame, tr, tl, 4f, c); Seg(frame, tl, bl, 4f, c);
        return cg;
    }

    /// <summary>당한 부대 아래 도장("섬멸", "포위" 등). cross면 표지 위에 빨간 X. 부대 묶음 안이라 함께 움직이고 흐려짐.</summary>
    private RectTransform MakeStamp(string unit, string text, bool cross)
    {
        var box = _unitRt[unit];
        Vector2 sz = _unitSize[unit];
        Color red = new Color(0.78f, 0.10f, 0.08f);

        if (cross)
        {
            Seg(box, -sz * 0.5f, sz * 0.5f, 3.5f, red);
            Seg(box, new Vector2(-sz.x * 0.5f, sz.y * 0.5f), new Vector2(sz.x * 0.5f, -sz.y * 0.5f), 3.5f, red);
        }

        var old = box.Find("Stamp");           // 같은 부대의 이전 도장(예: 후퇴 → 포위·섬멸)은 교체
        if (old != null) Destroy(old.gameObject);
        var stamp = NewRect("Stamp", box);
        stamp.anchorMin = stamp.anchorMax = Vector2.zero;
        stamp.sizeDelta = Vector2.zero;
        stamp.anchoredPosition = new Vector2(0f, -sz.y * 0.5f - 18f);
        stamp.localRotation = Quaternion.Euler(0f, 0f, -8f);
        float w = text.Length * 20f + 22f, h = 30f;
        var bg = Img(stamp, Vector2.zero, new Vector2(w, h), new Color(Paper.r * 1.05f, Paper.g * 1.05f, Paper.b * 1.05f, 0.95f), null);
        bg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        Vector2 bl = new Vector2(-w * 0.5f, -h * 0.5f), tr = new Vector2(w * 0.5f, h * 0.5f);
        Vector2 br = new Vector2(tr.x, bl.y), tl = new Vector2(bl.x, tr.y);
        Seg(stamp, bl, br, 2.5f, red); Seg(stamp, br, tr, 2.5f, red); Seg(stamp, tr, tl, 2.5f, red); Seg(stamp, tl, bl, 2.5f, red);
        Label(stamp, text, Vector2.zero, 18, red, TextAnchor.MiddleCenter, bold: true);
        return stamp;
    }

    private void FinishMove(Move mv)
    {
        if (!_unitRt.ContainsKey(mv.unit)) return;
        if (!float.IsNaN(mv.lat)) _unitRt[mv.unit].anchoredPosition = Geo(mv.lat, mv.lon);
        if (mv.fade >= 0f) _unitCg[mv.unit].alpha = mv.fade;
    }

    private void ShowStoryCard(Step st, int index, int count)
    {
        bool epi = _inEpilogue;
        _bannerStep.text  = epi ? $"{(_inDefeat ? "작전 실패" : "에필로그")}   {index + 1} / {count}" : $"작전 경과   {index + 1} / {count}";
        _bannerTitle.text = st.title;
        _bannerMeta.text  = st.meta;
        _hint.text        = epi ? "Enter·클릭 다음   S 건너뛰기"
                                : $"◉ {narrationSpeaker} 무전 수신 중     Enter·클릭 다음   S 건너뛰기";
        _infoPanel.SetActive(false);
        if (_typeRoutine != null) StopCoroutine(_typeRoutine);
    }

    // ── 지휘본부 내레이션 ───────────────────────────────
    /// <summary>단계 음성+자막 시작. 전체 길이(초)를 돌려준다.</summary>
    private float StartNarration(Step st)
    {
        StopNarration();
        var voice = Resources.Load<AudioClip>(st.voicePath ?? $"Map/briefing_{st.voice:00}");
        var onClip = voice != null ? PickRandom(radioOn) : null;
        float lead = (onClip != null ? onClip.length : 0f) + (voice != null ? crewVoiceStartDelay : 0f);

        // 자막 줄마다 시간: 음성이 있으면 음성 길이를 글자 수 비율로 나눔, 없으면 읽는 속도
        int totalChars = 0;
        foreach (var line in st.subs) totalChars += Mathf.Max(1, line.Length);
        float body = voice != null ? voice.length : 0f;
        if (voice == null) foreach (var line in st.subs) body += Mathf.Max(2.6f, line.Length * 0.11f) + 0.3f;

        _narration = StartCoroutine(NarrationRoutine(st, voice, onClip, lead, body, totalChars));
        return lead + body;
    }

    private IEnumerator NarrationRoutine(Step st, AudioClip voice, AudioClip onClip, float lead, float body, int totalChars)
    {
        if (onClip != null) _clickSrc.PlayOneShot(onClip, radioOnVolume);
        if (lead > 0f) yield return new WaitForSecondsRealtime(lead);

        if (voice != null) _voiceSrc.PlayOneShot(voice, narrationVolume);
        foreach (var line in st.subs)
        {
            float dur = voice != null
                ? body * Mathf.Max(1, line.Length) / totalChars - 0.3f
                : Mathf.Max(2.6f, line.Length * 0.11f);
            _subs.ShowLine(st.speaker ?? narrationSpeaker, line, Mathf.Max(1.2f, dur));
        }
        yield return new WaitForSecondsRealtime(body);

        var offClip = voice != null ? PickRandom(radioOff) : null;
        if (offClip != null) _clickSrc.PlayOneShot(offClip, radioOffVolume);
        _narration = null;
    }

    private void StopNarration()
    {
        if (_narration != null) { StopCoroutine(_narration); _narration = null; }
        if (_voiceSrc != null) _voiceSrc.Stop();
        if (_subs != null) _subs.ClearAll();
    }

    private static AudioClip PickRandom(AudioClip[] clips)
        => clips == null || clips.Length == 0 ? null : clips[Random.Range(0, clips.Length)];

    // ── 지도 카메라 (확대·이동) ───────────────────────────
    private static Vector2 MapCenterGeo() => new Vector2((Lat0 + Lat1) * 0.5f, (Lon0 + Lon1) * 0.5f);

    /// <summary>(위도, 경도)가 지도 창 가운데 오도록 하는 지도 판 위치 (가장자리 밖이 보이지 않게 제한)</summary>
    private static Vector2 PosFor(Vector2 latlon, float zoom)
    {
        Vector2 pos = new Vector2(MapW, MapH) * 0.5f - Geo(latlon.x, latlon.y) * zoom;
        pos.x = Mathf.Clamp(pos.x, MapW - MapW * zoom, 0f);
        pos.y = Mathf.Clamp(pos.y, MapH - MapH * zoom, 0f);
        return pos;
    }

    private void ApplyView(Vector2 pos, float zoom)
    {
        _zoom = zoom;
        _map.localScale = Vector3.one * zoom;
        _map.anchoredPosition = pos;
    }

    private void SetZoom(float zoom, Vector2 latlon) => ApplyView(PosFor(latlon, zoom), zoom);

    private IEnumerator FocusTo(Vector2 latlon, float zoom, float dur)
    {
        Vector2 from = _map.anchoredPosition, to = PosFor(latlon, zoom);
        float fromZ = _zoom, t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float c = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / dur));
            ApplyView(Vector2.Lerp(from, to, c), Mathf.Lerp(fromZ, zoom, c));
            yield return null;
        }
        ApplyView(to, zoom);
    }

    private void Update()
    {
        UpdateLiveFront();
        // 지점 깜빡임 (출격 가능 지점은 금색으로 강하게)
        float now = Time.unscaledTime;
        for (int i = 0; i < _points.Count; i++)
        {
            var p = _points[i];
            if (p.fill == null) continue;
            float pulse = 0.5f + 0.5f * Mathf.Sin(now * (p.playable ? 4f : 2f) + i);
            Color baseCol = p.playable ? Gold : Soviet;
            p.fill.color = new Color(baseCol.r, baseCol.g, baseCol.b, (i == _selected ? 0.95f : 0.55f) + 0.15f * pulse);
            if (!_busy && !_storyMode)
                p.marker.localScale = Vector3.one * (i == _selected ? 1.25f : 1f) * (p.playable ? 1f + 0.08f * pulse : 1f);
        }

        if (_storyMode)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0)) _stepNext = true;
            if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.Escape)) _skipAll = true;
            return;
        }

        if (_busy) return;
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Select((_selected + 1) % _points.Count);
        if (Input.GetKeyDown(KeyCode.LeftArrow)  || Input.GetKeyDown(KeyCode.A)) Select((_selected - 1 + _points.Count) % _points.Count);
        if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            && _selected >= 0 && _points[_selected].playable) Depart();
        if (Input.GetKeyDown(KeyCode.Escape)) StartCoroutine(LeaveTo(titleSceneName));
    }

    // ── 선택 / 카드 ───────────────────────────────────────
    private void Select(int index)
    {
        if (index < 0 || index >= _points.Count) return;
        _selected = index;
        var p = _points[index];

        _infoPanel.SetActive(true);
        _bannerStep.text  = "작전 지점 선택";
        _bannerTitle.text = "작전 지도";
        _bannerMeta.text  = "지점을 눌러 전장 기록을 확인하십시오";
        _hint.text        = "◀ ▶ 지점 이동     Enter 출격     ESC 타이틀로";

        _cardKicker.text  = p.playable ? "■ 출격 가능 작전" : $"작전 기록 {index + 1:00}";
        _cardKicker.color = p.playable ? Gold : RuntimeUIKit.Dim;
        _cardTitle.text   = p.title;
        _cardMeta.text    = $"{p.date}   ·   {p.place}";
        _cardStatus.text  = p.playable ? "▸ Enter 또는 [출격] 버튼으로 작전 개시" : "— 종료된 작전 (기록 열람)";
        _cardStatus.color = p.playable ? new Color(0.35f, 0.90f, 0.45f) : RuntimeUIKit.Dim;
        _departBtn.SetActive(p.playable);

        if (_typeRoutine != null) StopCoroutine(_typeRoutine);
        _typeRoutine = StartCoroutine(Typewrite(_cardBody, string.Join("\n\n", p.lines)));
    }

    private IEnumerator Typewrite(Text target, string full, float cps = 90f)
    {
        target.text = "";
        float shown = 0f;
        while (shown < full.Length)
        {
            shown += cps * Time.unscaledDeltaTime;
            target.text = full.Substring(0, Mathf.Min(full.Length, Mathf.CeilToInt(shown)));
            yield return null;
        }
        target.text = full;
    }

    private void Depart()
    {
        if (_busy) return;
        StartCoroutine(LeaveTo(briefingSceneName));
    }

    private IEnumerator LeaveTo(string scene)
    {
        _busy = true;
        StopNarration();
        var black = RuntimeUIKit.CreateCanvas("MapLeaveFade", 32760, transform);
        RuntimeUIKit.AddPanel(black.transform, Color.black);
        black.alpha = 0f;
        float t = 0f, vol = _ambience != null ? _ambience.volume : 0f;
        while (t < 0.6f)
        {
            t += Time.unscaledDeltaTime;
            black.alpha = Mathf.Clamp01(t / 0.6f);
            if (_ambience != null) _ambience.volume = vol * (1f - black.alpha);
            yield return null;
        }
        SceneManager.LoadScene(scene);
    }

    // ── 화면 구성 ─────────────────────────────────────────
    private void Build()
    {
        _root = RuntimeUIKit.CreateCanvas("MapCanvas", 100, transform);
        var root = _root.transform;
        RuntimeUIKit.AddPanel(root, new Color(0.05f, 0.05f, 0.06f, 1f));
        RuntimeUIKit.AddScanlines(root, 0.10f);

        // 지도 창 (마스크) → 그 안의 지도 판을 확대·이동해 특정 전장으로 카메라가 다가가는 효과
        _view = NewRect("MapView", root);
        _view.anchorMin = _view.anchorMax = _view.pivot = Vector2.zero;
        _view.sizeDelta = new Vector2(MapW, MapH);
        _view.anchoredPosition = new Vector2(40f, 40f);
        _view.gameObject.AddComponent<RectMask2D>();

        _map = NewRect("Map", _view);
        _map.anchorMin = _map.anchorMax = _map.pivot = Vector2.zero;
        _map.sizeDelta = new Vector2(MapW, MapH);
        _map.anchoredPosition = Vector2.zero;
        _mapCg = _map.gameObject.AddComponent<CanvasGroup>();

        var paper = new GameObject("Paper", typeof(RectTransform), typeof(RawImage));
        paper.transform.SetParent(_map, false);
        RuntimeUIKit.StretchFull(paper.GetComponent<RectTransform>());
        paper.GetComponent<RawImage>().texture = _paperTex;
        paper.GetComponent<RawImage>().raycastTarget = false;

        BuildGrid();
        BuildMarsh();

        // (1939년 국경은 동부전선 전체 지도에만 표시 — 상세 지도에서는 전선과 헷갈리지 않게 생략)

        var rivers = NewLayer("Rivers");
        _riversLayer = rivers;
        foreach (var r in new[] { Dnieper, Berezina, Dvina, Neman, Pripyat, Vistula, Bug })
            Polyline(rivers, Smooth(r), 3f, River);
        Polyline(rivers, Smooth(CoastBaltic), 4f, River);
        Label(_map, "발트해", Geo(55.85f, 20.25f), 22, new Color(0.22f, 0.34f, 0.46f, 0.95f), TextAnchor.MiddleCenter, italic: true);
        RiverLabel("드네프르강",   53.55f, 30.80f);
        RiverLabel("베레지나강",   53.66f, 29.28f);
        RiverLabel("서드비나강",   55.86f, 27.95f);
        Label(_map, "프리퍄트 습지", Geo(51.62f, 27.20f), 20, new Color(0.27f, 0.40f, 0.52f, 0.9f), TextAnchor.MiddleCenter, italic: true);

        BuildCities();

        // 전황 그리기 — 브리핑 단계마다 하나씩 그려지도록 그룹으로 나눔
        BuildLiveFront();

        for (int i = 0; i < Arrows.Length; i++) Arrow(NewGroup("arrow" + i), Smooth(Arrows[i]), 7f, Soviet);


        // 포위망: 옅은 빨간 영역 + 점선 테두리 + 누가 갇혔는지 (지점 선택 표시와 구분되게)
        Pocket(NewGroup("pocketVitebsk"),  Geo(55.19f, 30.20f), 34f, 30f, "포위: 제53군단",        new Vector2(-100f, 0f));
        Pocket(NewGroup("pocketBobruisk"), Geo(53.14f, 29.00f), 46f, 34f, "포위: 제9군 주력",      new Vector2(0f, 52f));
        Pocket(NewGroup("pocketMinsk"),    Geo(53.85f, 28.15f), 72f, 50f, "포위: 약 10만 명", new Vector2(34f, 16f));   // 안쪽 아래 "제4군" 표지가 있어 짧게, 민스크 점과 안 겹치게 오른쪽 위로

        foreach (var u in Units)
            UnitBox(_groups.TryGetValue(u.group, out var g) ? g : NewGroup(u.group), u);

        // ── 에필로그 전용 (평소 지도에서는 숨김) ──
        Arrow(NewGroup("eBreakthrough"), Smooth(new[] { new[]{54.42f,27.85f}, new[]{54.18f,27.05f}, new[]{54.06f,26.30f}, new[]{54.14f,25.60f} }), 8f, Soviet);
        Arrow(NewGroup("eArrowVilnius"), Smooth(new[] { new[]{54.85f,28.00f}, new[]{54.80f,26.80f}, new[]{54.75f,25.98f} }), 7f, Soviet);
        Pocket(NewGroup("ePocketVilnius"), Geo(54.69f, 25.28f), 40f, 32f, "포위: 빌뉴스 요새 수비대", new Vector2(-80f, -56f));
        Arrow(NewGroup("eArrow6pz"), Smooth(new[] { new[]{54.84f,23.80f}, new[]{54.79f,24.50f}, new[]{54.71f,25.02f} }), 6f, German);
        Arrow(NewGroup("eArrowOrder"), Smooth(new[] { new[]{54.24f,24.85f}, new[]{54.42f,25.02f}, new[]{54.55f,25.18f} }), 6f, German);

        // 선(전선·화살표·포위망)은 글자보다 아래에: 강 레이어 바로 다음 순서로 옮김
        int idx = _riversLayer.GetSiblingIndex() + 1;
        foreach (var key in new[] { "frontLive", "arrow0", "arrow1", "arrow2", "arrow3", "arrow4",
                                    "pocketVitebsk", "pocketBobruisk", "pocketMinsk",
                                    "ePocketVilnius", "eArrowVilnius", "eArrowOrder", "eArrow6pz", "eBreakthrough" })
            if (_groups.TryGetValue(key, out var lineGroup)) lineGroup.SetSiblingIndex(idx++);

        BuildStrategic();
        RuntimeUIKit.AddBorder(_view, new Vector2(MapW + 8f, MapH + 8f), new Color(0.12f, 0.10f, 0.08f), 4f);

        BuildMarkers();
        BuildHud(root);
    }

    /// <summary>동부전선 전체 지도: 해안선, 주요 도시, 1944년 6월 22일 전선, 벨라루스 구역 표시</summary>
    private void BuildStrategic()
    {
        _strat = NewRect("Strategic", _view);
        _strat.anchorMin = _strat.anchorMax = _strat.pivot = Vector2.zero;
        _strat.sizeDelta = new Vector2(MapW, MapH);
        _stratCg = _strat.gameObject.AddComponent<CanvasGroup>();
        _stratCg.alpha = 0f;

        var paper = new GameObject("Paper", typeof(RectTransform), typeof(RawImage));
        paper.transform.SetParent(_strat, false);
        RuntimeUIKit.StretchFull(paper.GetComponent<RectTransform>());
        paper.GetComponent<RawImage>().texture = _paperTex;
        paper.GetComponent<RawImage>().raycastTarget = false;

        Color line = new Color(0.30f, 0.24f, 0.16f, 0.16f);
        float lonL = SLon0 - SXOff / (SCos * SK), lonR = SLon1 + SXOff / (SCos * SK);
        for (int lon = Mathf.CeilToInt(lonL / 5f) * 5; lon <= lonR; lon += 5)
        {
            Seg(_strat, SGeo(SLat0, lon), SGeo(SLat1, lon), 1.5f, line);
            Label(_strat, $"{lon}°E", SGeo(SLat0, lon) + new Vector2(0f, 14f), 14, InkDim, TextAnchor.MiddleCenter);
        }
        for (int lat = 45; lat <= 60; lat += 5)
        {
            Seg(_strat, new Vector2(0f, SGeo(lat, SLon0).y), new Vector2(MapW, SGeo(lat, SLon0).y), 1.5f, line);
            Label(_strat, $"{lat}°N", new Vector2(26f, SGeo(lat, SLon0).y + 10f), 14, InkDim, TextAnchor.MiddleCenter);
        }

        foreach (var b in Borders1939) Polyline(_strat, SmoothS(b), 2.2f, BorderInk);
        foreach (var c in StratCountries)
        {
            int size = c.size > 0 ? c.size : 20;
            Label(_strat, c.name, SGeo(c.lat, c.lon), size, InkDim, TextAnchor.MiddleCenter, bold: true);
            Label(_strat, $"({c.note})", SGeo(c.lat, c.lon) + new Vector2(0f, -size), size < 20 ? 12 : 14, InkDim, TextAnchor.MiddleCenter);
        }
        Label(_strat, "실선: 국경 (1939년 기준, 대략)", new Vector2(MapW - 140f, 24f), 14, InkDim, TextAnchor.MiddleCenter, italic: true);

        foreach (var c in new[] { CoastBalticS, CoastFinland, CoastSweden, CoastSwedenW, CoastNorway, CoastZealand, CoastFunen,
                                  CoastBlackN, CoastAzov, CoastNorthSea, CoastAdriatic })
            Polyline(_strat, SmoothS(c), 3f, River);
        Label(_strat, "발트해", SGeo(57.2f, 19.0f), 22, new Color(0.22f, 0.34f, 0.46f, 0.95f), TextAnchor.MiddleCenter, italic: true);
        Label(_strat, "흑해",   SGeo(44.3f, 31.8f), 22, new Color(0.22f, 0.34f, 0.46f, 0.95f), TextAnchor.MiddleCenter, italic: true);
        Label(_strat, "독일",   SGeo(51.3f, 14.0f), 26, InkDim, TextAnchor.MiddleCenter, bold: true);
        Label(_strat, "동프로이센", SGeo(54.3f, 21.2f), 15, InkDim, TextAnchor.MiddleCenter);
        Label(_strat, "소련",   SGeo(53.8f, 37.5f), 26, InkDim, TextAnchor.MiddleCenter, bold: true);

        foreach (var c in StratCities)
        {
            Vector2 p = SGeo(c.lat, c.lon);
            var dot = Img(_strat, p, new Vector2(7f, 7f), Ink, null);
            dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            if (c.name == "민스크") continue;   // 벨라루스 구역 표시와 겹치지 않게
            Label(_strat, c.name, p + new Vector2(7f, 11f), 16, InkDim, TextAnchor.MiddleLeft);
        }

        var front = NewStratGroup("s_front");
        Polyline(front, SmoothS(EastFront), 5f, German);
        Label(front, "독소 전선 (1944. 6. 22)", SGeo(48.3f, 26.4f), 18, German, TextAnchor.MiddleLeft, bold: true);

        // 벨라루스 구역 (상세 지도 범위) — 금색 점선 상자
        var zone = NewStratGroup("s_zone");
        Vector2 bl = SGeo(Lat0, Lon0), tr = SGeo(Lat1, Lon1);
        var fill = Img(zone, bl, tr - bl, new Color(Gold.r, Gold.g, Gold.b, 0.10f), null);
        fill.rectTransform.pivot = Vector2.zero;
        var box = new List<Vector2> { bl, new Vector2(tr.x, bl.y), tr, new Vector2(bl.x, tr.y), bl };
        Polyline(zone, box, 3.5f, new Color(0.70f, 0.55f, 0.05f), dash: 12f, gap: 7f);
        // 상자 위 가운데에 두면 "리투아니아" 이름과 겹쳐서, 위쪽 변의 오른쪽(소련 쪽 빈 곳)으로
        Label(zone, "벨라루스 · 중부집단군", new Vector2(SGeo(Lat1, 31.5f).x, tr.y + 16f), 18, new Color(0.55f, 0.40f, 0.02f), TextAnchor.MiddleCenter, bold: true);
    }

    private RectTransform NewStratGroup(string key)
    {
        var r = NewRect("G_" + key, _strat);
        RuntimeUIKit.StretchFull(r);
        _groups[key] = r;
        return r;
    }

    private static List<Vector2> SmoothS(float[][] latlon)
    {
        var p = new List<Vector2>();
        foreach (var ll in latlon) p.Add(SGeo(ll[0], ll[1]));
        return CatmullRom(p);
    }

    /// <summary>전략 지도의 벨라루스 구역이 지도 창을 채우도록 확대하면서 상세 지도로 넘어감</summary>
    private IEnumerator ZoomIntoTheater(float dur)
    {
        Vector2 bl = SGeo(Lat0, Lon0), tr = SGeo(Lat1, Lon1);
        float scale = MapH / (tr.y - bl.y);
        Vector2 center = (bl + tr) * 0.5f;
        Vector2 toPos = new Vector2(MapW, MapH) * 0.5f - center * scale;

        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur), c = Mathf.SmoothStep(0f, 1f, u);
            _strat.localScale = Vector3.one * Mathf.Lerp(1f, scale, c);
            _strat.anchoredPosition = Vector2.Lerp(Vector2.zero, toPos, c);
            _stratCg.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, u));
            _mapCg.alpha   = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 1f, u));
            yield return null;
        }
        ShowTheaterMap();
    }

    private void ShowTheaterMap()
    {
        _stratCg.alpha = 0f;
        _strat.gameObject.SetActive(false);
        _mapCg.alpha = 1f;
    }

    private void BuildGrid()
    {
        var grid = NewLayer("Grid");
        Color line = new Color(0.30f, 0.24f, 0.16f, 0.09f);
        for (int lon = Mathf.CeilToInt(Lon0); lon <= Mathf.FloorToInt(Lon1); lon++)
        {
            Seg(grid, Geo(Lat0, lon), Geo(Lat1, lon), 1.5f, line);
            Label(grid, $"{lon}°E", Geo(Lat0, lon) + new Vector2(0f, 14f), 14, InkDim, TextAnchor.MiddleCenter);
        }
        for (int lat = 52; lat <= 56; lat++)
        {
            Seg(grid, Geo(lat, Lon0), Geo(lat, Lon1), 1.5f, line);
            Label(grid, $"{lat}°N", Geo(lat, Lon0) + new Vector2(26f, 10f), 14, InkDim, TextAnchor.MiddleCenter);
        }
    }

    private void BuildMarsh()
    {
        var marsh = NewLayer("Marsh");
        var rng = new System.Random(44);
        Color c = new Color(0.27f, 0.40f, 0.52f, 0.25f);
        for (float lat = 51.55f; lat < 52.35f; lat += 0.22f)
        for (float lon = 24.3f; lon < 29.9f; lon += 0.55f)
        {
            Vector2 p = Geo(lat + (float)rng.NextDouble() * 0.1f, lon + (float)rng.NextDouble() * 0.3f);
            Label(marsh, "≈", p, 22, c, TextAnchor.MiddleCenter);
        }
    }

    private void BuildCities()
    {
        var layer = NewLayer("Cities");
        foreach (var c in Cities)
        {
            Vector2 p = Geo(c.lat, c.lon);
            bool hasMarker = _points.Exists(bp => Mathf.Abs(bp.lat - c.lat) < 0.06f && Mathf.Abs(bp.lon - c.lon) < 0.06f);
            if (hasMarker) continue;   // 지점 표시가 같은 자리에 이름을 보여주므로 생략
            float s = c.major ? 10f : 7f;
            var dot = Img(layer, p, new Vector2(s, s), Ink, null);
            dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            Label(layer, c.name, p + new Vector2(8f, 12f), c.major ? 20 : 16, c.major ? Ink : InkDim, TextAnchor.MiddleLeft, bold: c.major);
            if (!string.IsNullOrEmpty(c.note))
                Label(layer, $"({c.note})", p + new Vector2(8f, -9f), 13, InkDim, TextAnchor.MiddleLeft, italic: true);
        }
    }

    private void BuildMarkers()
    {
        var layer = NewLayer("Markers");
        for (int i = 0; i < _points.Count; i++)
        {
            var p = _points[i];
            int idx = i;
            var go = new GameObject($"Point_{p.shortName}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(layer, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(p.playable ? 46f : 38f, p.playable ? 46f : 38f);
            r.anchoredPosition = Geo(p.lat, p.lon);

            var ring = go.GetComponent<Image>();
            ring.sprite = _ring;
            ring.color = p.playable ? Gold : new Color(0.15f, 0.12f, 0.10f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(go.transform, false);
            var fr = fillGo.GetComponent<RectTransform>();
            fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0.5f, 0.5f);
            fr.sizeDelta = r.sizeDelta * 0.55f;
            var fill = fillGo.GetComponent<Image>();
            fill.sprite = _disc;
            fill.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => { if (!_busy) Select(idx); });

            float half = r.sizeDelta.y * 0.5f;
            Vector2 lp; TextAnchor la;
            switch (p.labelSide)
            {
                case 1:  lp = new Vector2(0f, half + 14f);  la = TextAnchor.MiddleCenter; break;
                case 2:  lp = new Vector2(-half - 8f, 0f);  la = TextAnchor.MiddleRight;  break;
                default: lp = new Vector2(0f, -half - 14f); la = TextAnchor.MiddleCenter; break;
            }
            Label(go.transform, p.shortName, lp, p.playable ? 22 : 18,
                  p.playable ? new Color(0.55f, 0.40f, 0.02f) : Ink, la, bold: true, centerAnchor: true);

            p.marker = r;
            p.fill = fill;
        }
    }

    /// <summary>
    /// 지도 위 오버레이:
    ///  · 왼쪽 위 판 — 제목, 현재 단계, 범례, 조작 안내
    ///  · 오른쪽 위 정보창 — 브리핑이 끝난 뒤 지점을 고를 때만 (설명 + 출격 버튼)
    /// 브리핑 설명 자체는 화면 아래 "지휘본부:" 자막으로 나온다.
    /// </summary>
    private void BuildHud(Transform root)
    {
        const float PW = 600f, PH = 272f;
        var plate = Plate(root, "HudPlate", new Vector2(40f + 20f, 40f + ViewH - 20f - PH), new Vector2(PW, PH));
        float y = PH - 14f;
        LeftText(plate, "작전 지도 · 바그라티온 작전 (벨라루스, 1944년 6~7월)", 16, RuntimeUIKit.Dim, y, x: 22f); y -= 26f;
        _bannerStep  = LeftText(plate, "", 15, RuntimeUIKit.Dim, y, x: 22f); y -= 22f;
        _bannerTitle = LeftText(plate, "", 30, Gold, y, x: 22f, bold: true); y -= 40f;
        _bannerMeta  = LeftText(plate, "", 18, RuntimeUIKit.Body, y, x: 22f); y -= 30f;
        var rule = Img(plate, new Vector2(22f, y + 4f), new Vector2(PW - 44f, 1.5f), new Color(Gold.r, Gold.g, Gold.b, 0.4f), null);
        rule.rectTransform.pivot = Vector2.zero;
        y -= 8f;
        // 범례 2열
        float y2 = y;
        LegendRow(plate, ref y,  "독일군 전선 (날짜별로 이동)", German, false, 5f);
        LegendRow(plate, ref y2, "소련군 주공 방향", Soviet, false, 7f, 300f);
        LegendRow(plate, ref y2, "포위망",           Soviet, true, 3.5f, 300f);
        y = Mathf.Min(y, y2);
        LeftText(plate, "부대 규모   XXXXX 전선군·집단군   XXXX 군   XXX 군단   XX 사단", 13, RuntimeUIKit.Dim, y, x: 22f);
        y -= 24f;
        _hint = LeftText(plate, "", 15, new Color(0.10f, 0.90f, 0.75f, 0.9f), y, x: 22f);

        // 정보창 (자유 선택 때만)
        const float IW = 640f, IH = 430f;
        var info = Plate(root, "InfoPanel", new Vector2(40f + 20f, 40f + 20f), new Vector2(IW, IH), 0.97f);
        _infoPanel = info.gameObject;
        _cardKicker = LeftText(info, "", 18, RuntimeUIKit.Dim, IH - 22f, x: 26f);
        _cardTitle  = LeftText(info, "", 34, Gold, IH - 58f, x: 26f, bold: true);
        _cardMeta   = LeftText(info, "", 20, RuntimeUIKit.Dim, IH - 104f, x: 26f);
        var r2 = Img(info, new Vector2(26f, IH - 130f), new Vector2(IW - 52f, 1.5f), new Color(Gold.r, Gold.g, Gold.b, 0.4f), null);
        r2.rectTransform.pivot = Vector2.zero;
        _cardBody   = LeftText(info, "", 21, RuntimeUIKit.Body, IH - 148f, x: 26f, width: IW - 52f, wrap: true, height: 180f);
        _cardStatus = LeftText(info, "", 17, RuntimeUIKit.Dim, 40f, x: 26f);

        var btnHolder = NewRect("DepartHolder", info);
        btnHolder.anchorMin = btnHolder.anchorMax = btnHolder.pivot = new Vector2(1f, 0f);
        btnHolder.sizeDelta = new Vector2(240f, 64f);
        btnHolder.anchoredPosition = new Vector2(-18f, 14f);
        var btn = RuntimeUIKit.AddMenuButton(btnHolder, "출  격", Vector2.zero, Depart, 32, 220f, 58f);
        btn.SetHighlighted(true);
        _departBtn = btnHolder.gameObject;
        _infoPanel.SetActive(false);

        // 출처 (오른쪽 아래, 작게)
        Label(root, "지도 참고: U.S. Military Academy, Operation Bagration (퍼블릭 도메인)", new Vector2(40f + ViewW - 12f, 40f + 14f),
              13, new Color(0.25f, 0.21f, 0.16f, 0.8f), TextAnchor.MiddleRight);
    }

    /// <summary>반투명 어두운 판 (왼쪽 아래 기준 좌표)</summary>
    private RectTransform Plate(Transform parent, string name, Vector2 pos, Vector2 size, float alpha = 0.92f)
    {
        var r = NewRect(name, parent);
        r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
        r.sizeDelta = size;
        r.anchoredPosition = pos;
        var bg = Img(r, Vector2.zero, size, new Color(0.04f, 0.04f, 0.06f, alpha), null);
        bg.raycastTarget = true;   // 판 뒤의 지도 지점이 클릭되지 않게
        bg.rectTransform.pivot = Vector2.zero;
        RuntimeUIKit.AddBorder(r, size, new Color(Gold.r, Gold.g, Gold.b, 0.45f), 2f);
        return r;
    }

    private void LegendRow(RectTransform parent, ref float y, string text, Color c, bool dashed, float w, float x0 = 22f)
    {
        if (dashed) { Seg(parent, new Vector2(x0, y - 10f), new Vector2(x0 + 20f, y - 10f), w, c); Seg(parent, new Vector2(x0 + 28f, y - 10f), new Vector2(x0 + 48f, y - 10f), w, c); }
        else Seg(parent, new Vector2(x0, y - 10f), new Vector2(x0 + 48f, y - 10f), w, c);
        LeftText(parent, text, 17, RuntimeUIKit.Body, y, x: x0 + 62f);
        y -= 26f;
    }

    // ── 그리기 도구 ───────────────────────────────────────
    private RectTransform NewGroup(string key)
    {
        var r = NewLayer("G_" + key);
        _groups[key] = r;
        _groupCg[key] = r.gameObject.AddComponent<CanvasGroup>();
        return r;
    }

    private RectTransform NewLayer(string name)
    {
        var r = NewRect(name, _map);
        RuntimeUIKit.StretchFull(r);
        return r;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static Image Img(Transform parent, Vector2 pos, Vector2 size, Color c, Sprite sprite)
    {
        var go = new GameObject("Img", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = Vector2.zero;
        r.sizeDelta = size;
        r.anchoredPosition = pos;
        var img = go.GetComponent<Image>();
        img.color = c;
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    // ── 움직이는 독일군 전선 ───────────────────────────────
    // 6월 22일 전선(A)과 7월 4일 전선(B)을 같은 점 개수로 맞춘 뒤, 북부·중부·남부가 각자 다른 속도로
    // A → B로 밀려나게 섞는다. 마지막 단계(7월 12일)는 B보다 조금 더 서쪽.
    // 단계별 (북부, 중부, 남부 진행률, 추가 서쪽 이동) — 브리핑 단계 번호와 같은 순서 (대략적인 전황)
    private static readonly Vector4[] FrontStages =
    {
        new Vector4(0.00f, 0.00f, 0.00f, 0f),   // 0 동부전선 전체
        new Vector4(0.00f, 0.00f, 0.00f, 0f),   // 1 돌출부 (6. 22)
        new Vector4(0.05f, 0.02f, 0.02f, 0f),   // 2 작전 개시
        new Vector4(0.45f, 0.06f, 0.02f, 0f),   // 3 비텝스크 (6. 27)
        new Vector4(0.55f, 0.30f, 0.06f, 0f),   // 4 드네프르·오르샤 (6. 28)
        new Vector4(0.60f, 0.36f, 0.45f, 0f),   // 5 보브루이스크 (6. 29)
        new Vector4(0.70f, 0.60f, 0.60f, 0f),   // 6 보리소프 (7. 1)
        new Vector4(0.90f, 1.00f, 0.85f, 0f),   // 7 민스크 (7. 3) — 민스크 서쪽까지
        new Vector4(1.00f, 1.00f, 1.00f, 0f),   // 8 중부집단군 붕괴 (7. 4)
        new Vector4(1.00f, 1.00f, 1.00f, 0f),   // 9 최후의 방패 (7. 12) — 전투단이 7월 4일 선을 지킴 (전투단은 선 안쪽)
    };
    private static readonly string[] FrontDates =
        { "6월 22일", "6월 22일", "6월 23일", "6월 27일", "6월 28일", "6월 29일", "7월 1일", "7월 3일", "7월 4일", "7월 12일" };

    private const int FrontPoints = 64;
    private const float FrontExtraDegPerUnit = 2.0f;   // 진행률이 1을 넘을 때 1당 서쪽 이동(경도°)
    private const float FrontWestShiftDeg = 0.15f;       // 7월 12일: 7월 4일 전선보다 조금 서쪽 (전투단이 곧 전선)
    private readonly List<Vector2> _frontA = new List<Vector2>(), _frontB = new List<Vector2>();
    private readonly List<RectTransform> _frontSegs = new List<RectTransform>();
    private readonly Vector2[] _frontPts = new Vector2[FrontPoints];
    private RectTransform _frontTag;
    private Text _frontTagText;
    private Vector4 _frontCur, _frontTarget;
    private int _frontStage = -1;

    private void BuildLiveFront()
    {
        var g = NewGroup("frontLive");
        _frontA.AddRange(Resample(Smooth(FrontJun22), FrontPoints));
        _frontB.AddRange(Resample(Smooth(FrontJul04), FrontPoints));
        for (int i = 1; i < FrontPoints; i++)
        {
            var img = Img(g, Vector2.zero, new Vector2(1f, 5f), German, null);
            img.rectTransform.pivot = new Vector2(0f, 0.5f);
            _frontSegs.Add(img.rectTransform);
        }
        _frontTag = NewRect("FrontTag", g);
        _frontTag.anchorMin = _frontTag.anchorMax = Vector2.zero;
        _frontTag.sizeDelta = Vector2.zero;
        Tag(_frontTag, "전선 · 7월 12일", Vector2.zero, 17, German);
        _frontTagText = _frontTag.GetComponentInChildren<Text>();
        _frontCur = _frontTarget = FrontStages[0];
        ApplyLiveFront();
    }

    /// <summary>전선을 해당 단계 모양으로 (instant면 바로, 아니면 몇 초에 걸쳐 밀려남)</summary>
    private void SetFrontStage(int stage, bool instant)
    {
        stage = Mathf.Clamp(stage, 0, FrontStages.Length - 1);
        _frontStage = stage;
        SetFront(FrontStages[stage], FrontDates[stage], instant);
    }

    private void SetFront(Vector4 target, string date, bool instant)
    {
        _frontTarget = target;
        if (_frontTagText != null && !string.IsNullOrEmpty(date)) _frontTagText.text = "전선 · " + date;
        if (instant) { _frontCur = _frontTarget; ApplyLiveFront(); }
    }

    private void UpdateLiveFront()
    {
        if (_frontSegs.Count == 0 || _frontCur == _frontTarget) return;
        _frontCur = Vector4.MoveTowards(_frontCur, _frontTarget, Time.unscaledDeltaTime * 0.22f);   // 천천히 밀려남
        ApplyLiveFront();
    }

    private void ApplyLiveFront()
    {
        float yN = Geo(55.2f, 27f).y, yC = Geo(54.2f, 27f).y, yS = Geo(53.0f, 27f).y;
        Vector2 west = new Vector2(-_frontCur.w * FrontWestShiftDeg * K * CosLat, 0f);
        for (int i = 0; i < FrontPoints; i++)
        {
            Vector2 a = _frontA[i], b = _frontB[i];
            float y = b.y, k;   // 북·중·남 구분은 7월 4일 선의 위도 기준 (후반 전선 모양과 맞게)
            if (y >= yN) k = _frontCur.x;
            else if (y >= yC) k = Mathf.Lerp(_frontCur.y, _frontCur.x, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(yC, yN, y)));   // 구역 경계가 꺾이지 않게
            else if (y >= yS) k = Mathf.Lerp(_frontCur.z, _frontCur.y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(yS, yC, y)));
            else k = _frontCur.z;
            // 0~1: 6월 22일 → 7월 4일 선, 1 넘는 만큼은 7월 4일 선에서 그대로 서쪽으로 평행 이동 (모양이 꼬이지 않게)
            float extraW = Mathf.Max(0f, k - 1f) * FrontExtraDegPerUnit * K * CosLat;
            _frontPts[i] = Vector2.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.Min(k, 1f))) + west + new Vector2(-extraW, 0f);
        }
        for (int i = 0; i < _frontSegs.Count; i++)
        {
            Vector2 p0 = _frontPts[i], p1 = _frontPts[i + 1], d = p1 - p0;
            float len = d.magnitude;
            var r = _frontSegs[i];
            r.anchoredPosition = p0 - (len > 0.01f ? d / len : Vector2.zero) * 1.25f;
            r.sizeDelta = new Vector2(len + 2.5f, 5f);
            r.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
        // 북쪽은 부대·화살표가 몰려 있어서, 사람이 적은 남쪽 끝(프리퍄트 습지 쪽 꼬리) 아래에 붙임
        if (_frontTag != null) _frontTag.anchoredPosition = _frontPts[FrontPoints - 9] + new Vector2(0f, -26f);
    }

    /// <summary>폴리라인을 길이 기준으로 n개 점으로 다시 나눔</summary>
    private static List<Vector2> Resample(List<Vector2> pts, int n)
    {
        var outPts = new List<Vector2>(n);
        float total = 0f;
        for (int i = 1; i < pts.Count; i++) total += Vector2.Distance(pts[i - 1], pts[i]);
        int seg = 1; float acc = 0f;
        for (int k = 0; k < n; k++)
        {
            float want = total * k / (n - 1);
            while (seg < pts.Count - 1 && acc + Vector2.Distance(pts[seg - 1], pts[seg]) < want)
            {
                acc += Vector2.Distance(pts[seg - 1], pts[seg]);
                seg++;
            }
            float sl = Vector2.Distance(pts[seg - 1], pts[seg]);
            outPts.Add(Vector2.Lerp(pts[seg - 1], pts[seg], sl > 1e-4f ? Mathf.Clamp01((want - acc) / sl) : 0f));
        }
        return outPts;
    }

    private static void Seg(Transform parent, Vector2 a, Vector2 b, float w, Color c)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return;
        Vector2 dir = d / len;
        var img = Img(parent, a - dir * (w * 0.25f), new Vector2(len + w * 0.5f, w), c, null);
        img.rectTransform.pivot = new Vector2(0f, 0.5f);
        img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
    }

    private static void Polyline(Transform parent, List<Vector2> pts, float w, Color c, float dash = 0f, float gap = 0f)
    {
        if (dash <= 0f)
        {
            for (int i = 1; i < pts.Count; i++) Seg(parent, pts[i - 1], pts[i], w, c);
            return;
        }
        // 점선: 경로를 따라 dash/gap 반복
        bool on = true; float left = dash;
        for (int i = 1; i < pts.Count; i++)
        {
            Vector2 a = pts[i - 1], b = pts[i];
            float segLen = (b - a).magnitude, pos = 0f;
            while (pos < segLen)
            {
                float step = Mathf.Min(left, segLen - pos);
                Vector2 p0 = Vector2.Lerp(a, b, pos / segLen), p1 = Vector2.Lerp(a, b, (pos + step) / segLen);
                if (on) Seg(parent, p0, p1, w, c);
                pos += step; left -= step;
                if (left <= 0.001f) { on = !on; left = on ? dash : gap; }
            }
        }
    }

    private static void Arrow(Transform parent, List<Vector2> pts, float w, Color c)
    {
        var group = NewRect("Arrow", parent);
        RuntimeUIKit.StretchFull(group);
        Polyline(group, pts, w, c);
        Vector2 tip = pts[pts.Count - 1], back = (pts[pts.Count - 2] - tip).normalized;
        float head = 26f;
        Seg(group, tip, tip + (Vector2)(Quaternion.Euler(0, 0,  30f) * back) * head, w, c);
        Seg(group, tip, tip + (Vector2)(Quaternion.Euler(0, 0, -30f) * back) * head, w, c);
    }

    /// <summary>부대 표지: 반투명 종이색 상자 + 테두리 + 부대명, 위에 규모 기호(XX/XXX/XXXX/XXXXX).</summary>
    // 부대 표지 묶음 (이동·흐려짐 애니메이션용)
    private readonly Dictionary<string, RectTransform> _unitRt = new Dictionary<string, RectTransform>();
    private readonly Dictionary<string, CanvasGroup>   _unitCg = new Dictionary<string, CanvasGroup>();
    private readonly Dictionary<string, string>        _unitGroupKey = new Dictionary<string, string>();
    private readonly Dictionary<string, Vector2>       _unitSize = new Dictionary<string, Vector2>();

    private void UnitBox(Transform parent, Unit u)
    {
        Color col = u.soviet ? Soviet : German;
        float w = u.name.Length * 15f + 18f, h = 26f;

        // 묶음: 크기 0인 점(부대 위치)에 표지를 그린다 → 묶음만 옮기면 표지 전체가 이동
        var box = NewRect("Unit_" + u.name, parent);
        box.anchorMin = box.anchorMax = Vector2.zero;
        box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = Vector2.zero;
        box.anchoredPosition = Geo(u.lat, u.lon);
        _unitRt[u.name] = box;
        _unitCg[u.name] = box.gameObject.AddComponent<CanvasGroup>();
        _unitGroupKey[u.name] = u.group;
        _unitSize[u.name] = new Vector2(w, h);

        var bg = Img(box, Vector2.zero, new Vector2(w, h), new Color(Paper.r * 1.05f, Paper.g * 1.05f, Paper.b * 1.05f, 0.88f), null);
        bg.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        Vector2 bl = new Vector2(-w * 0.5f, -h * 0.5f), br = new Vector2(w * 0.5f, -h * 0.5f);
        Vector2 tl = new Vector2(-w * 0.5f,  h * 0.5f), tr = new Vector2(w * 0.5f,  h * 0.5f);
        Seg(box, bl, br, 2f, col); Seg(box, br, tr, 2f, col);
        Seg(box, tr, tl, 2f, col); Seg(box, tl, bl, 2f, col);

        Label(box, u.name, Vector2.zero, 15, col, TextAnchor.MiddleCenter, bold: true);
        Label(box, u.echelon, new Vector2(0f, h * 0.5f + 8f), 11, col, TextAnchor.MiddleCenter, bold: true);
    }

    private void Pocket(Transform parent, Vector2 center, float rx, float ry, string label, Vector2 labelOffset)
    {
        var fill = Img(parent, center, new Vector2(rx * 2f, ry * 2f), new Color(Soviet.r, Soviet.g, Soviet.b, 0.16f), _disc);
        fill.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        Ellipse(parent, center, rx, ry, 3.5f, Soviet);
        Tag(parent, label, center + labelOffset, 15, Soviet);
    }

    /// <summary>
    /// 바탕 깔린 글자: 종이색 바탕 + 얇은 테두리 + 글자. 화살표·강 같은 다른 색 선 위에 와도 글자가 섞이지 않는다.
    /// </summary>
    private static void Tag(Transform parent, string text, Vector2 center, int size, Color c)
    {
        float w = text.Length * size * 0.92f + 18f, h = size + 12f;
        var bg = Img(parent, center, new Vector2(w, h), new Color(Paper.r * 1.04f, Paper.g * 1.04f, Paper.b * 1.04f, 0.95f), null);
        bg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        Vector2 bl = center + new Vector2(-w * 0.5f, -h * 0.5f), br = center + new Vector2(w * 0.5f, -h * 0.5f);
        Vector2 tl = center + new Vector2(-w * 0.5f,  h * 0.5f), tr = center + new Vector2(w * 0.5f,  h * 0.5f);
        Color edge = new Color(c.r, c.g, c.b, 0.7f);
        Seg(parent, bl, br, 1.5f, edge); Seg(parent, br, tr, 1.5f, edge);
        Seg(parent, tr, tl, 1.5f, edge); Seg(parent, tl, bl, 1.5f, edge);
        Label(parent, text, center, size, c, TextAnchor.MiddleCenter, bold: true);
    }

    private static void Ellipse(Transform parent, Vector2 center, float rx, float ry, float w, Color c)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i <= 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            pts.Add(center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry));
        }
        Polyline(parent, pts, w, c, dash: 10f, gap: 7f);
    }

    private static List<Vector2> Smooth(float[][] latlon)
    {
        var p = new List<Vector2>();
        foreach (var ll in latlon) p.Add(Geo(ll[0], ll[1]));
        return CatmullRom(p);
    }

    private static List<Vector2> CatmullRom(List<Vector2> p)
    {
        if (p.Count < 3) return p;
        // Catmull-Rom
        var outPts = new List<Vector2>();
        for (int i = 0; i < p.Count - 1; i++)
        {
            Vector2 p0 = p[Mathf.Max(0, i - 1)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(p.Count - 1, i + 2)];
            for (int s = 0; s < 8; s++)
            {
                float t = s / 8f, t2 = t * t, t3 = t2 * t;
                outPts.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        outPts.Add(p[p.Count - 1]);
        return outPts;
    }

    private void RiverLabel(string text, float lat, float lon)
        => Label(_map, text, Geo(lat, lon), 16, new Color(0.22f, 0.34f, 0.46f, 0.95f), TextAnchor.MiddleCenter, italic: true);

    private static Text Label(Transform parent, string text, Vector2 pos, int size, Color c, TextAnchor anchor,
                              bool bold = false, bool italic = false, bool centerAnchor = false)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = centerAnchor ? new Vector2(0.5f, 0.5f) : Vector2.zero;
        r.pivot = anchor == TextAnchor.MiddleLeft  ? new Vector2(0f, 0.5f)
                : anchor == TextAnchor.MiddleRight ? new Vector2(1f, 0.5f)
                : new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(300f, size + 10f);
        r.anchoredPosition = pos;
        var t = go.GetComponent<Text>();
        t.font = RuntimeUIKit.DefaultFont;
        t.text = text;
        t.fontSize = size;
        t.color = c;
        t.alignment = anchor;
        t.fontStyle = bold ? (italic ? FontStyle.BoldAndItalic : FontStyle.Bold) : (italic ? FontStyle.Italic : FontStyle.Normal);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static Text LeftText(Transform parent, string text, int size, Color c, float yTop,
                                 float x = 0f, bool bold = false, float width = 740f, bool wrap = false, float height = 0f)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = Vector2.zero;
        r.pivot = new Vector2(0f, 1f);
        r.sizeDelta = new Vector2(width, height > 0f ? height : size + 12f);
        r.anchoredPosition = new Vector2(x, yTop);
        var t = go.GetComponent<Text>();
        t.font = RuntimeUIKit.DefaultFont;
        t.text = text;
        t.fontSize = size;
        t.color = c;
        t.alignment = TextAnchor.UpperLeft;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 1.1f;
        t.raycastTarget = false;
        return t;
    }

    // ── 등장 애니메이션 도구 ───────────────────────────────
    private static void SetRevealed(RectTransform group, float k)
    {
        // 자식(선분·글자)을 순서대로 k 비율만큼 보이게 → 선이 그려지는 듯한 효과
        var all = group.GetComponentsInChildren<Graphic>(true);
        int show = Mathf.CeilToInt(all.Length * k);
        for (int i = 0; i < all.Length; i++) all[i].enabled = i < show;
    }

    private IEnumerator Pop(RectTransform r)
    {
        float t = 0f;
        while (t < 0.25f)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / 0.25f);
            r.localScale = Vector3.one * (u < 0.7f ? u / 0.7f * 1.25f : Mathf.Lerp(1.25f, 1f, (u - 0.7f) / 0.3f));
            yield return null;
        }
        r.localScale = Vector3.one;
    }

    private static IEnumerator FadeAudio(AudioSource src, float to, float dur)
    {
        float from = src.volume, t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            src.volume = Mathf.Lerp(from, to, t / dur);
            yield return null;
        }
        src.volume = to;
    }

    private IEnumerator FadeRoot(float from, float to, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            _root.alpha = Mathf.Lerp(from, to, t / dur);
            yield return null;
        }
        _root.alpha = to;
    }

    // ── 런타임 텍스처 ─────────────────────────────────────
    private void BuildSprites()
    {
        _ring = Sprite.Create(CircleTex(64, true),  new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));
        _disc = Sprite.Create(CircleTex(64, false), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));

        // 낡은 종이: 베이지 바탕 + 얼룩 + 가장자리 그을림
        const int S = 512;
        _paperTex = new Texture2D(S, S, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
        var rng = new System.Random(1944);
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = x / (float)S, v = y / (float)S;
            float stain = Mathf.PerlinNoise(u * 4f + 3f, v * 4f + 7f) * 0.6f + Mathf.PerlinNoise(u * 13f, v * 13f) * 0.4f;
            float grain = ((float)rng.NextDouble() - 0.5f) * 0.035f;
            float edge = Mathf.Clamp01(Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f);
            float shade = 1f - 0.10f * stain - 0.22f * Mathf.Pow(edge, 3f) + grain;
            _paperTex.SetPixel(x, y, new Color(Paper.r * shade, Paper.g * shade, Paper.b * shade));
        }
        _paperTex.Apply();
    }

    private static Texture2D CircleTex(int s, bool ring)
    {
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
            float a = ring
                ? Mathf.Clamp01((1f - Mathf.Abs(d - 0.82f) / 0.14f) * 1.5f)
                : Mathf.Clamp01((1f - d) * 6f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        return tex;
    }
}
