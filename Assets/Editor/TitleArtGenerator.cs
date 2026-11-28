#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 타이틀 화면용 "임시" 배경 이미지를 생성한다.
///   - title_sky.png    : 폭풍 구름 하늘 (가로 이음매 없음 → 천천히 흘려보낼 수 있음)
///   - title_ground.png : 지평선 / 언덕 실루엣
///   - title_tank.png   : 프로젝트의 Tiger 모델(WW2 Armed Forces Demo/Models/Panzer_VI_E.fbx)을 렌더한 실루엣
/// 결과는 Assets/Resources/Title/ 에 저장되며, 나중에 같은 이름의 일러스트로 교체하면 된다.
///
/// 메뉴: Tools ▸ Title ▸ Generate Temp Background
/// 배치: -executeMethod TitleArtGenerator.GenerateAllBatch
/// </summary>
public static class TitleArtGenerator
{
    private const string OutDir    = "Assets/Resources/Title";
    private const string TankModel = "Assets/WW2 Armed Forces Demo/Models/Panzer_VI_E.fbx";

    // 탱크 렌더 각도 (환경변수 TITLE_TANK_YAW / TITLE_TANK_PITCH 로 덮어쓰기 가능)
    private const float DefaultYaw   = 240f;   // 3/4 전면, 포신이 화면 왼쪽으로
    private const float DefaultPitch = -4f;    // 음수 = 아래에서 올려다봄

    [MenuItem("Tools/Title/Generate Temp Background")]
    public static void GenerateAll()
    {
        Directory.CreateDirectory(OutDir);
        GenerateSky(Path.Combine(OutDir, "title_sky.png"), 2048, 1024);
        GenerateGround(Path.Combine(OutDir, "title_ground.png"), 2048, 512);
        RenderTank(Path.Combine(OutDir, "title_tank.png"), GetEnv("TITLE_TANK_YAW", DefaultYaw),
                   GetEnv("TITLE_TANK_PITCH", DefaultPitch), silhouette: true);
        AssetDatabase.Refresh();
        ConfigureImporters();
        Debug.Log("[TitleArt] 생성 완료 → " + OutDir);
    }

    /// <summary>모델 확인용: 여러 각도에서 원래 재질로 렌더 (%TEMP%/TitlePreview).</summary>
    public static void PreviewAnglesBatch()
    {
        string dir = Path.Combine(Path.GetTempPath(), "TitlePreview");
        Directory.CreateDirectory(dir);
        foreach (float yaw in new[] { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f })
            RenderTank(Path.Combine(dir, $"tank_{yaw:000}.png"), yaw, DefaultPitch, silhouette: false, width: 800, height: 450);
        Debug.Log("[TitleArt] preview done");
    }

    /// <summary>
    /// 타이틀 화면 레이아웃 확인용 스냅샷 (%TEMP%/TitlePreview/title_screen.png).
    /// TitleScreenUI의 Build를 리플렉션으로 호출해 카메라 캔버스로 렌더한다.
    /// </summary>
    public static void PreviewTitleScreenBatch()
    {
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "TitlePreview");
            Directory.CreateDirectory(dir);
            // 임포트 설정(AssetPostprocessor) 반영
            foreach (var f in Directory.GetFiles(OutDir, "*.png"))
                AssetDatabase.ImportAsset(f.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
            // 3D 무대도 함께 렌더해야 하므로 미리보기 씬이 아니라 배치모드의 빈 활성 씬에 만든다
            {
                const int W = 1920, H = 1080;
                TitleScreenUI.SizeOverride = new Vector2Int(W, H);

                var camGo = new GameObject("Cam", typeof(Camera));
                var cam = camGo.GetComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.magenta;
                camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

                var go = new GameObject("TitleScreen");
                var ui = go.AddComponent<TitleScreenUI>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(TitleScreenUI).GetMethod("BuildTextures", flags).Invoke(ui, null);
                typeof(TitleScreenUI).GetMethod("Build", flags).Invoke(ui, null);

                var stage = go.GetComponentInChildren<TitleStage3D>();
                if (stage != null)
                {
                    float simT = GetEnv("TITLE_PREVIEW_T", 0f);
                    var upd = typeof(TitleStage3D).GetMethod("UpdateCamera", flags);
                    upd.Invoke(stage, new object[] { simT });
                    stage.RenderStill(6f);
                }

                var canvas = go.GetComponentsInChildren<Canvas>()[0];
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 1f;
                cam.nearClipPlane = 0.1f;

                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.aspect = W / (float)H;
                Canvas.ForceUpdateCanvases();
                cam.Render();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, "title_screen.png"), tex.EncodeToPNG());

                // 3D 무대만 따로 저장 (구도 확인용)
                if (stage != null && stage.Texture != null)
                {
                    RenderTexture.active = stage.Texture;
                    var st = new Texture2D(stage.Texture.width, stage.Texture.height, TextureFormat.RGB24, false);
                    st.ReadPixels(new Rect(0, 0, st.width, st.height), 0, 0);
                    st.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, "title_stage.png"), st.EncodeToPNG());
                }
                cam.targetTexture = null;
                rt.Release();
                TitleScreenUI.SizeOverride = null;
            }
            Debug.Log("[TitleArt] title preview done");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    /// <summary>3D 타이틀 배경 설정(Resources/Title/TitleStage.asset)과 재질을 만든다. 이미 있으면 에셋 참조만 갱신.</summary>
    [MenuItem("Tools/Title/Create 3D Stage Config")]
    public static void CreateStageConfig()
    {
        Directory.CreateDirectory(OutDir);

        string cfgPath = OutDir + "/TitleStage.asset";
        var cfg = AssetDatabase.LoadAssetAtPath<TitleStageConfig>(cfgPath);
        if (cfg == null)
        {
            cfg = ScriptableObject.CreateInstance<TitleStageConfig>();
            AssetDatabase.CreateAsset(cfg, cfgPath);
        }

        var lit   = Shader.Find("Universal Render Pipeline/Lit");

        string groundPath = OutDir + "/TitleGround.mat";
        var ground = AssetDatabase.LoadAssetAtPath<Material>(groundPath);
        if (ground == null) { ground = new Material(lit); AssetDatabase.CreateAsset(ground, groundPath); }
        ground.SetColor("_BaseColor", cfg.groundColor);
        ground.SetFloat("_Smoothness", 0.05f);
        ground.SetFloat("_Metallic", 0f);

        // 하늘은 안개 영향을 받으면 구름이 지워지므로 안개 없는 UI/Default 셰이더 사용
        // (항상 빌드에 포함되고, 타일링/오프셋 지원, 깊이 테스트로 언덕·지면 뒤에 가려짐)
        string skyPath = OutDir + "/TitleSky.mat";
        var skyShader = Shader.Find("UI/Default");
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null) { sky = new Material(skyShader); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.shader = skyShader;
        var skyTex = AssetDatabase.LoadAssetAtPath<Texture2D>(OutDir + "/title_sky.png");
        sky.mainTexture = skyTex;
        sky.color = Color.white;

        cfg.tankPrefab     = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/WW2 Armed Forces Demo/Prefabs/Panzer_VI_E.prefab");
        cfg.smokePrefab    = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Fire/Smoke2.prefab");
        cfg.firePrefab     = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Fire/Fire2.prefab");
        cfg.exhaustPrefab  = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/exhaust/exhaust.prefab");
        cfg.commanderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/WW2_German_soilders/Soilders/FBX_soilders/Wehrmacht_C/Wehrmacht_C_Prefab.prefab");   // 방탄모 대신 약모 쓴 모델
        cfg.grassPrefabs = new[]
        {
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/grass/Grass_A.prefab"),
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/grass/Grass_B.prefab"),
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/grass/Grass_C.prefab"),
        };
        // 나무: 지형 데모의 SpeedTree 소나무 (벨라루스 소나무 숲)
        var pines = new System.Collections.Generic.List<GameObject>();
        foreach (var n in new[] { "A", "B", "C", "D" })
        {
            var t = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/TerrainDemoScene_URP/Prefabs/Trees/Pines/Pine_{n}/Pine_{n}.prefab");
            if (t != null) pines.Add(t);
        }
        if (pines.Count == 0) pines.Add(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/grass/Test_Tree_A.prefab"));
        cfg.treePrefabs = pines.ToArray();
        cfg.treePositions = new[]
        {
            new Vector2(-45f,  45f), new Vector2(-28f,  72f), new Vector2(-62f,  88f), new Vector2(-95f, 110f),
            new Vector2(-12f, 105f), new Vector2( 14f,  92f), new Vector2( 34f,  72f), new Vector2( 55f,  98f),
        };
        cfg.treesPerCluster = 4;
        cfg.clusterRadius   = 9f;

        // 격파된 T-34 잔해
        cfg.wreckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/tank/T-34-76 Wrecked ber.prefab");
        cfg.wreckPlacements = new[] { new Vector3(-10f, 60f, 38f), new Vector3(-30f, 210f, 62f), new Vector3(-60f, 140f, 95f) };
        cfg.wreckSmokeIndex = 0;
        cfg.groundMaterial = ground;
        cfg.skyMaterial    = sky;

        EditorUtility.SetDirty(ground);
        EditorUtility.SetDirty(sky);
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        Debug.Log($"[TitleArt] 3D stage config → {cfgPath} (tank={(cfg.tankPrefab != null)}, smoke={(cfg.smokePrefab != null)}, fire={(cfg.firePrefab != null)}, exhaust={(cfg.exhaustPrefab != null)}, trees={cfg.treePrefabs.Length}, wreck={(cfg.wreckPrefab != null)}, commander={(cfg.commanderPrefab != null)}, sky={(skyTex != null)})");
    }

    public static void CreateStageConfigBatch()
    {
        try { CreateStageConfig(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void GenerateAllBatch()
    {
        try { GenerateAll(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void PreviewAnglesBatchExit()
    {
        try { PreviewAnglesBatch(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static float GetEnv(string key, float fallback)
    {
        var v = Environment.GetEnvironmentVariable(key);
        return float.TryParse(v, System.Globalization.NumberStyles.Float,
                              System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
    }

    // ─────────────────────────────────────────────────────────────
    // 하늘: 잿빛-청록 그라데이션 + fBm 폭풍 구름 (가로 타일링)
    // ─────────────────────────────────────────────────────────────
    private static void GenerateSky(string path, int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        var px  = new Color[w * h];

        Color top     = new Color(0.10f, 0.12f, 0.13f);
        Color mid     = new Color(0.30f, 0.34f, 0.35f);
        Color horizon = new Color(0.55f, 0.57f, 0.55f);   // 지평선 쪽 구름 틈 빛
        Color dark    = new Color(0.07f, 0.08f, 0.09f);

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);                 // 0 = 아래(지평선), 1 = 위
            Color baseCol = v < 0.35f
                ? Color.Lerp(horizon, mid, v / 0.35f)
                : Color.Lerp(mid, top, (v - 0.35f) / 0.65f);

            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;

                // 가로 이음매 없는 노이즈: 원통 좌표로 샘플
                float ang = u * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang) * 2.2f, cz = Mathf.Sin(ang) * 2.2f;

                // 도메인 워프로 뭉게뭉게한 형태 → 가로로 약간 늘어진 폭풍 구름
                float wx = Fbm3(cx * 0.6f + 31f, v * 5f, cz * 0.6f, 3) - 0.5f;
                float big   = Fbm3(cx * 0.9f + wx * 1.5f, v * 9f + wx * 2f, cz * 0.9f, 6);   // 큰 구름 덩어리
                float small = Fbm3(cx * 3.2f + 7f, v * 30f, cz * 3.2f, 4);                   // 잔결
                float n = big * 0.8f + small * 0.2f;
                n = (n - 0.5f) * 3.2f + 0.5f;            // fBm은 분산이 작아서 대비를 키움

                // 위쪽일수록 구름이 무겁고 어둡게
                float density = Mathf.SmoothStep(0.30f, 0.70f, n + v * 0.12f);
                Color c = Color.Lerp(baseCol, dark, density * (0.80f + 0.15f * v));

                // 구름 틈(밀도 낮은 곳)이 지평선 쪽에서 희미하게 밝아지는 빛
                float glow = (1f - density) * Mathf.Pow(1f - v, 1.5f) * 0.16f;
                c += new Color(glow, glow, glow * 0.95f);

                px[y * w + x] = c;
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    // ─────────────────────────────────────────────────────────────
    // 지면: 낮은 언덕 실루엣 + 풀 끝 (투명 배경)
    // ─────────────────────────────────────────────────────────────
    private static void GenerateGround(string path, int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px  = new Color[w * h];
        Color ground = new Color(0.035f, 0.04f, 0.045f, 1f);
        var rng = new System.Random(502);

        // 언덕 높이선
        var height = new float[w];
        for (int x = 0; x < w; x++)
        {
            float u = x / (float)w;
            float hill = 0.38f + 0.10f * Mathf.Sin(u * 3.1f + 0.6f) + 0.06f * (Mathf.PerlinNoise(u * 6f, 3.3f) - 0.5f);
            // 오른쪽(탱크가 서는 곳)은 조금 높은 둔덕
            hill += 0.10f * Mathf.Exp(-Mathf.Pow((u - 0.74f) / 0.16f, 2f));
            height[x] = hill;
        }
        // 풀 끝 — 언덕 기준선(baseline)에서만 자라도록 해서 서로 쌓이지 않게
        var baseline = (float[])height.Clone();
        for (int i = 0; i < w / 2; i++)
        {
            int x = rng.Next(w);
            float len = (float)rng.NextDouble() * 0.035f + 0.008f;
            float lean = ((float)rng.NextDouble() - 0.5f) * 10f;
            for (int k = 0; k < 10; k++)
            {
                float t = k / 9f;
                int xx = Mathf.Clamp(x + Mathf.RoundToInt(lean * t * t), 0, w - 1);
                height[xx] = Mathf.Max(height[xx], baseline[x] + len * t);
            }
        }

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            for (int x = 0; x < w; x++)
            {
                float edge = height[x] - v;               // >0 이면 땅
                float a = Mathf.Clamp01(edge * h * 0.9f + 0.5f);
                px[y * w + x] = new Color(ground.r, ground.g, ground.b, a);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    // ─────────────────────────────────────────────────────────────
    // 탱크: Export.fbx 렌더 (silhouette=true 이면 투명 배경 실루엣)
    // ─────────────────────────────────────────────────────────────
    private static void RenderTank(string path, float yaw, float pitch, bool silhouette,
                                   int width = 2400, int height = 1200)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TankModel);
        if (prefab == null) throw new Exception("모델을 찾을 수 없음: " + TankModel);

        var scene = EditorSceneManager.NewPreviewScene();   // 열린 씬과 분리된 미리보기 씬
        try
        {
            var tank = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            tank.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, yaw, 0f));

            var renderers = tank.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new Exception("렌더러가 없음");
            Bounds b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);

            Material black = null;
            if (silhouette)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                black = new Material(sh);
                black.SetColor("_BaseColor", Color.black);
                black.SetColor("_Color", Color.black);
                foreach (var r in renderers)
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = black;
                    r.sharedMaterials = mats;
                }
            }
            else
            {
                var lightGo = new GameObject("Light", typeof(Light));
                SceneManager_Move(lightGo, scene);
                var l = lightGo.GetComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.3f;
                lightGo.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
            }

            var camGo = new GameObject("Cam", typeof(Camera));
            SceneManager_Move(camGo, scene);
            var cam = camGo.GetComponent<Camera>();
            cam.scene = scene;
            cam.clearFlags      = CameraClearFlags.SolidColor;
            cam.backgroundColor = silhouette ? Color.white : new Color(0.5f, 0.55f, 0.6f);
            cam.fieldOfView     = 24f;
            cam.nearClipPlane   = 0.1f;
            cam.farClipPlane    = 500f;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = false;
            camData.antialiasing = AntialiasingMode.None;

            // 카메라: 정면(-Z)에서 바라보되 pitch만큼 아래에서 올려다봄. 탱크 쪽을 yaw로 돌린다.
            float radius = b.extents.magnitude;
            float dist   = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.62f;
            Vector3 dir  = Quaternion.Euler(pitch, 0f, 0f) * Vector3.back;
            camGo.transform.position = b.center + dir * dist;
            camGo.transform.LookAt(b.center);

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.aspect = width / (float)height;
            cam.Render();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;

            if (silhouette)
            {
                // 흰 배경 / 검은 실루엣 → 알파 마스크로 변환, 색은 아주 어두운 청회색
                var px = tex.GetPixels();
                Color ink = new Color(0.03f, 0.035f, 0.04f);
                for (int i = 0; i < px.Length; i++)
                {
                    float lum = px[i].grayscale;
                    px[i] = new Color(ink.r, ink.g, ink.b, Mathf.Clamp01(1f - lum));
                }
                tex.SetPixels(px);
                tex.Apply();
            }

            File.WriteAllBytes(path, tex.EncodeToPNG());

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            if (black != null) UnityEngine.Object.DestroyImmediate(black);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene)
        => UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);

    private static void ConfigureImporters()
    {
        foreach (var name in new[] { "title_sky", "title_ground", "title_tank" })
        {
            string p = $"{OutDir}/{name}.png";
            if (AssetImporter.GetAtPath(p) is not TextureImporter ti) continue;
            ti.textureType         = TextureImporterType.Default;
            ti.alphaIsTransparency = name != "title_sky";
            ti.mipmapEnabled       = false;
            ti.wrapMode            = name == "title_sky" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.npotScale           = TextureImporterNPOTScale.None;
            ti.textureCompression  = TextureImporterCompression.CompressedHQ;
            ti.maxTextureSize      = 4096;
            ti.SaveAndReimport();
        }
    }

    // ── 3D 값 노이즈 기반 fBm (0~1) ──
    private static float Fbm3(float x, float y, float z, int octaves)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum  += amp * Noise3(x * freq, y * freq, z * freq);
            norm += amp;
            amp  *= 0.5f;
            freq *= 2.03f;
        }
        return sum / norm;
    }

    // 3D 값 노이즈 (해시 + 스무스 삼선형 보간), 0~1
    private static float Noise3(float x, float y, float z)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
        float xf = x - xi, yf = y - yi, zf = z - zi;
        float u = xf * xf * (3f - 2f * xf);
        float v = yf * yf * (3f - 2f * yf);
        float w = zf * zf * (3f - 2f * zf);

        float c000 = Hash(xi,     yi,     zi),     c100 = Hash(xi + 1, yi,     zi);
        float c010 = Hash(xi,     yi + 1, zi),     c110 = Hash(xi + 1, yi + 1, zi);
        float c001 = Hash(xi,     yi,     zi + 1), c101 = Hash(xi + 1, yi,     zi + 1);
        float c011 = Hash(xi,     yi + 1, zi + 1), c111 = Hash(xi + 1, yi + 1, zi + 1);

        float x00 = Mathf.Lerp(c000, c100, u), x10 = Mathf.Lerp(c010, c110, u);
        float x01 = Mathf.Lerp(c001, c101, u), x11 = Mathf.Lerp(c011, c111, u);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }

    private static float Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
#endif
