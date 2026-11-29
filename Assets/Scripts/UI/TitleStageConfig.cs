using UnityEngine;

/// <summary>
/// 3D 타이틀 배경 설정. Resources/Title/TitleStage.asset 로 두면 TitleScreenUI가 3D 배경을 사용한다.
/// (에셋이 없거나 tankPrefab이 비어 있으면 기존 2D 배경으로 동작)
/// 인스펙터에서 값을 바꿔 구도·분위기를 조정할 수 있다.
/// </summary>
[CreateAssetMenu(menuName = "The Last Tiger/Title Stage Config", fileName = "TitleStage")]
public class TitleStageConfig : ScriptableObject
{
    [Header("에셋")]
    public GameObject tankPrefab;
    public GameObject smokePrefab;     // 멀리 피어오르는 연기 기둥
    public GameObject firePrefab;      // 연기 기둥 아래 불길
    public GameObject exhaustPrefab;   // 전차 배기 연기
    public Material   groundMaterial;  // 지면 (URP Lit, 어두운 흙색)
    public Material   skyMaterial;     // 배경 하늘 (URP Unlit + title_sky 텍스처)

    [Header("전차")]
    [Tooltip("카메라 기준 전차 방향(도). 240 = 3/4 전면, 포신이 화면 왼쪽")]
    public float tankYaw = 240f;
    [Tooltip("포탑이 천천히 좌우로 도는 각도(도) / 주기(초)")]
    public float turretSwayAngle  = 4f;
    public float turretSwayPeriod = 30f;

    [Header("전차장 (해치에서 쌍안경)")]
    public GameObject commanderPrefab;
    [Tooltip("전차 기준 엉덩이 위치(m). 기본값 = Tiger 큐폴라(전차장 해치)")]
    public Vector3 commanderHipLocal = new Vector3(-0.53f, 2.55f, -0.50f);
    [Tooltip("전차 정면 기준 전차장이 바라보는 방향(도). 0 = 포신 방향")]
    public float commanderYaw = -10f;
    [Tooltip("전차장 재질 밝기 (어두운 분위기에 맞춤)")]
    public float commanderTint = 0.75f;
    [Tooltip("쌍안경을 든 채 아주 천천히 둘러보는 각도(도) / 주기(초)")]
    public float commanderScanAngle  = 3f;
    public float commanderScanPeriod = 18f;

    [Header("풀 / 나무")]
    public GameObject[] grassPrefabs;
    public GameObject[] treePrefabs;
    public int   grassCount = 280;
    [Tooltip("풀 색 보정 (어두울수록 차분함)")]
    public Color grassTint  = new Color(0.50f, 0.50f, 0.44f);
    public Vector2 grassScale = new Vector2(0.9f, 1.6f);
    public Vector2 treeScale  = new Vector2(0.8f, 1.2f);
    [Tooltip("나무 위치마다 몇 그루씩 모아 심을지 (숲 가장자리 느낌)")]
    public int   treesPerCluster = 4;
    public float clusterRadius   = 9f;
    [Tooltip("나무 위치 (전차 기준 x, z). 카메라는 -z 쪽에서 +z를 본다")]
    public Vector2[] treePositions =
    {
        new Vector2(-38f, 42f), new Vector2(-29f, 58f), new Vector2(-50f, 66f), new Vector2(-20f, 78f),
        new Vector2( 24f, 48f), new Vector2( 36f, 62f), new Vector2( 50f, 54f),
        new Vector2( -6f, 92f),
    };

    [Header("배경 마을 (Resources/Title/Props 모델)")]
    [Tooltip("전차 뒤 안개 속에 마을(성당·풍차·통나무집·전신주)과 앞쪽 대전차 장애물을 놓을지")]
    public bool showVillage = true;
    [Tooltip("마을 모델 밝기 (어스름한 분위기에 맞게 어둡게)")]
    [Range(0.1f, 1f)] public float villageTint = 0.5f;

    [Header("격파된 전차 잔해")]
    public GameObject wreckPrefab;
    [Tooltip("잔해 배치: x, z = 전차 기준 위치(m), y = 방향(도)")]
    public Vector3[] wreckPlacements =
    {
        new Vector3(-10f,  60f, 38f),
        new Vector3(-30f, 210f, 62f),
        new Vector3(-60f, 140f, 95f),
    };
    [Tooltip("연기를 피울 잔해 번호 (-1 = 없음)")]
    public int wreckSmokeIndex = 0;

    [Header("카메라")]
    public float cameraFov      = 28f;
    public float cameraDistance = 21f;
    public float cameraHeight   = 1.1f;     // 지면 기준 높이 (낮을수록 올려다봄)
    [Tooltip("탱크를 화면 오른쪽에 두기 위해 바라보는 점을 왼쪽으로 옮기는 거리(m)")]
    public float lookOffsetLeft = 3.6f;
    public float lookHeight     = 2.0f;
    [Tooltip("카메라가 탱크 주위를 천천히 오가는 각도(도) / 주기(초)")]
    public float orbitAngle  = 3f;
    public float orbitPeriod = 60f;

    [Header("분위기")]
    public Color ambientColor   = new Color(0.24f, 0.26f, 0.28f);
    public Color sunColor       = new Color(0.85f, 0.80f, 0.72f);
    public float sunIntensity   = 1.1f;
    public Vector3 sunEuler     = new Vector3(14f, 120f, 0f);   // 낮게, 뒤쪽 옆에서 → 윤곽광
    public Color fogColor       = new Color(0.36f, 0.38f, 0.38f);
    [Tooltip("ExponentialSquared 안개 밀도 (게임 씬과 같은 안개 방식이라 빌드에서도 유지됨)")]
    public float fogDensity     = 0.008f;
    [Tooltip("지평선 안개띠 색 / 진하기")]
    public Color hazeColor      = new Color(0.42f, 0.44f, 0.44f);
    [Range(0f, 1f)] public float hazeStrength = 0.9f;
    public Color groundColor    = new Color(0.07f, 0.075f, 0.07f);
    public float skyScrollSpeed = 0.003f;
    [Tooltip("배기 연기 크기 / 진하기 (0이면 끔)")]
    public float exhaustScale = 0.3f;
    [Range(0f, 1f)] public float exhaustAlpha = 0.35f;
    public Vector3 smokePosition = new Vector3(-40f, 0f, 110f);    // 카메라 기준 (왼쪽, 위, 앞)
}
