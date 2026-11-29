#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Tanks ▸ Build New T-34-85 / IS-2
///
/// 새 에셋(WW2 Russian Armed Forces)의 정리된 IS-2·T-34-85 모델로 게임용 프리팹을 새로 만든다.
///  ① 구조·루트 스크립트: T-34-76 프리팹 그대로 (복사본)
///  ② 겉모습: T_34_76_* 메시를 새 모델의 같은 부위(Turret, Mantlet, Gun, Hull, Track, Wheel…)로 교체 + 위치 맞춤.
///     T-34-76에 없는 부위(IS-2 6번 바퀴, 상부 롤러 등)는 추가. 재질은 URP Lit 사본으로 변환.
///  ③ 장갑·내부 모듈: 기존 T-34-85 / IS-2 프리팹의 "Hull/Turret Armor Collider", "Hull/Turret Module"을 가져와
///     옛 모델 크기 → 새 모델 크기로 늘이고 줄여 맞춤 (차체는 차체끼리, 포탑은 포탑끼리)
///  ④ 루트 스크립트 설정(포탄·장전·소리 등)은 기존 프리팹 값으로, 모듈 참조는 새로 가져온 모듈로 다시 연결
///  ⑤ 새 파일로 저장 (기존 프리팹은 건드리지 않음): Prefab/tank/T-34-85 New.prefab, IS-2 New.prefab
/// </summary>
public static class TankPrefabRebuilder
{
    private const string TemplatePath = "Assets/Prefab/tank/T-34-76 .prefab";
    private const string TemplatePrefix = "T_34_76_";
    private const string MatDir = "Assets/Prefab/tank/URP Materials";
    private static readonly string[] Groups = { "Hull Armor Collider", "Hull Module", "Turret Armor Collider", "Turret Module" };
    private static readonly string[] RootPoints = { "Fire Transform", "Ammo Fire Transform", "Ammo Explosion Transform", "Fire Smoke" };

    private class Spec
    {
        public string label, oldPath, newModelPath, newPrefix, outPath, oldHullMesh, oldTurretMesh;
        public bool useTemplateArmor;   // true: T-34-76 장갑·모듈을 새 포탑 크기로 맞추고, 장갑 두께·없는 모듈만 옛 프리팹에서
    }

    private static readonly Spec[] Specs =
    {
        new Spec { label = "T-34-85", oldPath = "Assets/Prefab/tank/Source/T-34-85 Source.prefab",   // 지워진 옛 T-34-85를 git에서 되살린 원본 (장갑·모듈 가져오기용)
                   newModelPath = "Assets/WW2 Russian Armed Forces/Prefabs/Tanks/T_34_85/T_34_85_Green.prefab",
                   newPrefix = "T_34_85_", outPath = "Assets/Prefab/tank/T-34-85 New.prefab", useTemplateArmor = true,
                   oldHullMesh = "T_34_85_Hull", oldTurretMesh = "T_34_85_Turret" },
        new Spec { label = "IS-2", oldPath = "Assets/Prefab/tank/IS-2 1944.prefab",
                   newModelPath = "Assets/WW2 Russian Armed Forces/Prefabs/Tanks/IS_2/IS_2_Green.prefab",
                   newPrefix = "IS_2_", outPath = "Assets/Prefab/tank/IS-2 New.prefab",
                   oldHullMesh = "IS-2 Hull", oldTurretMesh = "IS-2 Turret" },
    };

    [MenuItem("Tools/Tanks/Build New T-34-85 and IS-2")]
    public static void BuildAll() => BuildOnly(null);

    [MenuItem("Tools/Tanks/Build New T-34-85 Only")]
    public static void BuildT3485() => BuildOnly("T-34-85");

    [MenuItem("Tools/Tanks/Build New IS-2 Only")]
    public static void BuildIS2() => BuildOnly("IS-2");

    private static void BuildOnly(string label)
    {
        var report = new StringBuilder();
        foreach (var s in Specs)
        {
            if (label != null && s.label != label) continue;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(s.oldPath) == null)
            {
                report.AppendLine($"[{s.label}] 원본(장갑·모듈을 가져올 옛 프리팹)이 없습니다: {s.oldPath}");
                continue;
            }
            try { if (s.useTemplateArmor) BuildFromTemplateArmor(s, report); else Build(s, report); }
            catch (System.Exception e) { report.AppendLine($"[{s.label}] 실패: {e}"); Debug.LogException(e); }
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[TankPrefabRebuilder]\n" + report);
        EditorUtility.DisplayDialog("Build New T-34-85 / IS-2", report.Length > 1800 ? report.ToString(0, 1800) + "\n…(Console 참고)" : report.ToString(), "확인");
    }

    // ════════════════════════════════════════════════════
    private static void Build(Spec s, StringBuilder log)
    {
        log.AppendLine($"── {s.label} ──");
        GameObject tpl = PrefabUtility.LoadPrefabContents(TemplatePath);
        GameObject old = PrefabUtility.LoadPrefabContents(s.oldPath);
        GameObject nm  = PrefabUtility.LoadPrefabContents(s.newModelPath);
        try
        {
            foreach (var r in new[] { tpl, old, nm })
            {
                r.transform.position = Vector3.zero;
                r.transform.rotation = Quaternion.identity;
            }
            tpl.transform.localScale = Vector3.one;
            nm.transform.localScale = Vector3.one;
            tpl.name = s.label;

            // ── 옛 장갑·모듈 영역 크기 (새 모델 맞춤 전에 재 둠)
            Transform oldHullMesh = FindDeep(old.transform, s.oldHullMesh);
            Transform oldTurretMesh = FindDeep(old.transform, s.oldTurretMesh);
            if (oldHullMesh == null || oldTurretMesh == null) throw new System.Exception($"옛 프리팹에서 {s.oldHullMesh} / {s.oldTurretMesh}를 못 찾음");
            // 옛 장갑판 외곽(장갑은 옛 모델에 맞춰 손으로 맞춘 것) → 새 모델 메시 크기로 맞춤. 없으면 옛 모델 메시 크기
            Bounds oldHullB = ArmorBounds(FindDeep(old.transform, "Hull Armor Collider"), out bool hullOk);
            if (!hullOk) oldHullB = RendererBounds(oldHullMesh, includeChildren: true);
            Bounds oldTurB  = ArmorBounds(FindDeep(old.transform, "Turret Armor Collider"), out bool turOk);
            if (!turOk) oldTurB = TurretBounds(oldTurretMesh);   // 포신·방패(Mantlet)는 빼고 포탑 몸체만
            bool oldFacesBack = DetectBackward(old.transform);
            if (oldFacesBack) log.AppendLine("  옛 프리팹 장갑이 뒤(-Z)를 앞으로 쓰고 있어 180° 돌려 맞춤");

            // ── ② 겉모습 교체
            var tplToNew = new Dictionary<Transform, Transform>();
            var newToTpl = new Dictionary<Transform, Transform>();
            var tplVisuals = tpl.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(TemplatePrefix)).OrderBy(Depth).ToList();
            foreach (var t in tplVisuals)
            {
                string suffix = t.name.Substring(TemplatePrefix.Length);
                Transform src = suffix == "Hull" ? nm.transform : FindDeep(nm.transform, s.newPrefix + suffix);
                if (src == null)
                {
                    if (t.GetComponent<MeshFilter>() != null) { t.gameObject.SetActive(false); log.AppendLine($"  새 모델에 없는 부위 숨김: {t.name}"); }
                    continue;
                }
                tplToNew[t] = src; newToTpl[src] = t;
                t.name = s.newPrefix + suffix;
            }
            // 위치: 부모부터 차례로 (자식이 부모를 따라 움직인 뒤 다시 맞춰짐)
            foreach (var t in tplVisuals.Where(tplToNew.ContainsKey))
            {
                var src = tplToNew[t];
                if (src == nm.transform) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; }
                else { t.position = src.position; t.rotation = src.rotation; }
                CopyVisual(src, t);
            }
            // 새 모델에만 있는 부위 추가 (IS-2 6번 바퀴·상부 롤러, 추가 기관총 구멍 등)
            foreach (var src in nm.GetComponentsInChildren<Transform>(true).OrderBy(Depth))
            {
                if (src == nm.transform || newToTpl.ContainsKey(src)) continue;
                if (!newToTpl.TryGetValue(src.parent, out var tplParent)) tplParent = newToTpl.TryGetValue(nm.transform, out var h) ? h : tpl.transform;
                var go = new GameObject(src.name);
                SceneMove(go, tpl);
                go.layer = tplParent.gameObject.layer;
                go.transform.SetParent(tplParent, false);
                go.transform.position = src.position; go.transform.rotation = src.rotation;
                if (src.GetComponent<MeshFilter>() != null)
                {
                    go.AddComponent<MeshFilter>(); go.AddComponent<MeshRenderer>();
                    var sibCol = tplParent.GetComponentInChildren<MeshCollider>(true);
                    if (sibCol != null) { var mc = go.AddComponent<MeshCollider>(); mc.convex = sibCol.convex; }
                    CopyVisual(src, go.transform);
                }
                newToTpl[src] = go.transform;
                log.AppendLine($"  추가 부위: {src.name}");
            }

            Transform tplHull = newToTpl.TryGetValue(nm.transform, out var hh) ? hh : null;
            Transform tplTurretMesh = FindDeep(tpl.transform, s.newPrefix + "Turret");
            Transform tplHullParent = tplHull != null ? tplHull.parent : tpl.transform;     // Model/Hull
            if (tplTurretMesh == null) throw new System.Exception("교체된 포탑을 못 찾음");
            Bounds newHullB = RendererBounds(nm.transform, includeChildren: false);
            Bounds newTurB  = RendererBounds(FindDeep(nm.transform, s.newPrefix + "Turret"), includeChildren: false);

            // ── 지워질 T-34-76 장갑·모듈을 가리키던 참조 기록
            var doomed = new HashSet<GameObject>();
            foreach (var g in Groups)
            {
                var gt = FindDeep(tpl.transform, g);
                if (gt != null) foreach (var t in gt.GetComponentsInChildren<Transform>(true)) doomed.Add(t.gameObject);
            }
            var pending = RecordRefsInto(tpl, doomed);

            // ── ③ 장갑·모듈 가져오기 (크기 맞춤)
            var oldToCopy = new Dictionary<Object, Object>();
            var copiedRoots = new List<(GameObject go, bool turret)>();
            foreach (var g in Groups)
            {
                var tg = FindDeep(tpl.transform, g);
                if (tg != null) Object.DestroyImmediate(tg.gameObject);

                var og = FindDeep(old.transform, g);
                if (og == null) { log.AppendLine($"  옛 프리팹에 {g} 없음"); continue; }
                bool turret = g.StartsWith("Turret");
                var copy = Object.Instantiate(og.gameObject, og.parent);
                copy.name = g;
                MapPairs(og, copy.transform, oldToCopy);

                // 승무원은 사람 크기 그대로 (포탑·차체 크기 맞춤에 같이 줄어들지 않게): 맞춤 전 실제 크기 기억
                var crewSize = new Dictionary<Transform, Vector3>();
                foreach (var m in copy.GetComponentsInChildren<ModuleDamageController>(true))
                    if (IsCrew(m)) crewSize[m.transform] = m.transform.lossyScale;

                var fit = new GameObject("_fit");
                SceneMove(fit, old);
                Bounds ob = turret ? oldTurB : oldHullB, nb = turret ? newTurB : newHullB;
                fit.transform.position = ob.center;
                copy.transform.SetParent(fit.transform, true);
                SceneMove(fit, tpl);
                fit.transform.rotation = oldFacesBack ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                fit.transform.position = nb.center;
                fit.transform.localScale = Ratio(ob.size, nb.size);
                copy.transform.SetParent(turret ? tplTurretMesh : tplHullParent, true);
                Object.DestroyImmediate(fit);
                foreach (var kv in crewSize) KeepWorldScale(kv.Key, kv.Value);
                copiedRoots.Add((copy, turret));
                log.AppendLine($"  {g}: 크기 비율 {Ratio(ob.size, nb.size)}");
            }

            // ── 루트 지점(불·연기·탄약고 폭발)은 차체 비율로, 배기구는 새 모델 배기구 위치로
            foreach (var p in RootPoints)
            {
                var ot = FindDeep(old.transform, p); var tt = FindDeep(tpl.transform, p);
                if (ot == null || tt == null) continue;
                tt.position = MapPoint(ot.position, oldHullB, newHullB, oldFacesBack);
            }
            SetExhaust(tpl, nm, s.newPrefix, "Left Exhaust Point", "Exhaust_L");
            SetExhaust(tpl, nm, s.newPrefix, "Right Exhaust Point", "Exhaust_R");

            // ── 궤도·주포 모듈은 새 모델의 궤도·포신 메시에 정확히 붙임
            foreach (var (go, turret) in copiedRoots)
            {
                if (turret)
                {
                    var gunMod = FindModule(go.transform, ModuleType.Gun, "Gun");
                    var gunMesh = FindDeep(tpl.transform, s.newPrefix + "Gun");
                    if (gunMod != null && gunMesh != null) { SnapBox(gunMod, RendererBounds(gunMesh, false), gunMesh.rotation); log.AppendLine("  주포 모듈 → 새 포신에 맞춤"); }
                }
                else
                {
                    foreach (var (modName, meshSuffix) in new[] { ("Left_Track", "Track_L"), ("Right_Track", "Track_R") })
                    {
                        var mod = FindDeep(go.transform, modName);
                        var mesh = FindDeep(tpl.transform, s.newPrefix + meshSuffix);
                        if (mod != null && mesh != null) { SnapBox(mod, RendererBounds(mesh, false), tpl.transform.rotation); log.AppendLine($"  {modName} 모듈 → 새 궤도에 맞춤"); }
                    }
                }
            }

            // ── ④ 참조 다시 잇기
            //  (a) 가져온 장갑·모듈 안에서 옛 프리팹 바깥(루트 지점·루트 스크립트·옛 포탑 등)을 가리키는 참조 → T-34-76 쪽 같은 대상
            var nameAlias = new Dictionary<string, Transform>
            {
                { s.oldTurretMesh, tplTurretMesh }, { s.oldHullMesh, tplHull },
            };
            foreach (var (go, _) in copiedRoots) RemapOutsideRefs(go, old, tpl, oldToCopy, nameAlias, log);
            //  (b) 루트 스크립트: 기존 프리팹 설정값 복사, 모듈 참조는 가져온 모듈로
            CopyRootComponents(old, tpl, oldToCopy, log);
            //  (c) 아직 지워진 T-34-76 모듈을 가리키는 참조 → 이름이 같은 새 모듈로
            ResolvePending(pending, copiedRoots, log);

            // ── 재질 URP 변환은 CopyVisual에서. 저장
            PrefabUtility.SaveAsPrefabAsset(tpl, s.outPath, out bool ok);
            log.AppendLine(ok ? $"  저장: {s.outPath}" : "  저장 실패");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(tpl);
            PrefabUtility.UnloadPrefabContents(old);
            PrefabUtility.UnloadPrefabContents(nm);
        }
    }

    // ════════════════════════════════════════════════════
    /// <summary>
    /// T-34-85용: 새 T-34-85 차체는 T-34-76과 같은 형태라 T-34-76 장갑·모듈이 이미 맞음.
    ///  ① 겉모습만 새 모델로 교체 ② 포탑 장갑·모듈은 "T-34-76 포탑 크기 → 새 T-34-85 포탑 크기"로 맞춤
    ///  ③ 장갑 두께는 옛 T-34-85 값으로 (구역 이름으로 짝지음) ④ T-34-76에 없는 모듈(전차장, 포탑 탄약고)은 옛 T-34-85에서 가져와 추가
    ///  ⑤ 루트 스크립트 설정은 옛 T-34-85 값
    /// </summary>
    private static void BuildFromTemplateArmor(Spec s, StringBuilder log)
    {
        log.AppendLine($"── {s.label} (T-34-76 장갑·모듈 기반) ──");
        GameObject tpl = PrefabUtility.LoadPrefabContents(TemplatePath);
        GameObject old = PrefabUtility.LoadPrefabContents(s.oldPath);
        GameObject nm  = PrefabUtility.LoadPrefabContents(s.newModelPath);
        try
        {
            foreach (var r in new[] { tpl, old, nm }) { r.transform.position = Vector3.zero; r.transform.rotation = Quaternion.identity; }
            tpl.transform.localScale = Vector3.one; nm.transform.localScale = Vector3.one;
            tpl.name = s.label;

            Transform tplTurretMesh = FindDeep(tpl.transform, TemplatePrefix + "Turret");
            Transform tplHullMesh   = FindDeep(tpl.transform, TemplatePrefix + "Hull");
            Transform nmTurret      = FindDeep(nm.transform, s.newPrefix + "Turret");
            if (tplTurretMesh == null || tplHullMesh == null || nmTurret == null) throw new System.Exception("포탑/차체 메시를 못 찾음");

            // 교체 전 T-34-76 포탑·차체 범위
            Bounds tplTurB = RendererBounds(tplTurretMesh, false), tplHullB = RendererBounds(tplHullMesh, false);
            Bounds newTurB = RendererBounds(nmTurret, false),      newHullB = RendererBounds(nm.transform, false);

            // 포탑·차체 장갑·모듈 묶음을 잠시 루트로 빼서 (메시 교체 때 같이 움직이지 않게) 크기 맞춤
            var groups = new List<(Transform t, bool turret)>();
            foreach (var g in Groups)
            {
                var gt = FindDeep(tpl.transform, g);
                if (gt == null) continue;
                bool turret = g.StartsWith("Turret");
                var crewSize = gt.GetComponentsInChildren<ModuleDamageController>(true).Where(IsCrew).ToDictionary(m => m.transform, m => m.transform.lossyScale);
                FitGroup(gt, tpl, turret ? tplTurB : tplHullB, turret ? newTurB : newHullB, false);
                foreach (var kv in crewSize) KeepWorldScale(kv.Key, kv.Value);
                groups.Add((gt, turret));
                log.AppendLine($"  {g}: 크기 비율 {Ratio(turret ? tplTurB.size : tplHullB.size, turret ? newTurB.size : newHullB.size)}");
            }

            // 겉모습 교체 (Build와 같은 방식)
            SwapVisuals(tpl, nm, s.newPrefix, log, out var newToTpl);
            Transform newTurretMesh = FindDeep(tpl.transform, s.newPrefix + "Turret");
            Transform hullParent = (newToTpl.TryGetValue(nm.transform, out var hh) ? hh : tplHullMesh).parent;
            foreach (var (t, turret) in groups) t.SetParent(turret ? newTurretMesh : hullParent, true);

            // 장갑 두께: 옛 T-34-85 값 (구역 이름으로)
            var oldArmor = old.GetComponentsInChildren<ArmorManager>(true).GroupBy(a => a.zoneName).ToDictionary(g => g.Key, g => g.First());
            int armorCopied = 0;
            foreach (var a in tpl.GetComponentsInChildren<ArmorManager>(true))
            {
                if (!oldArmor.TryGetValue(a.zoneName, out var oa)) continue;
                var so = new SerializedObject(a); var src = new SerializedObject(oa);
                foreach (var f in new[] { "armorMm", "material", "ricochetBonusDeg" })
                {
                    var sp = src.FindProperty(f); if (sp != null) so.CopyFromSerializedProperty(sp);
                }
                so.ApplyModifiedPropertiesWithoutUndo(); armorCopied++;
            }
            log.AppendLine($"  장갑 두께 {armorCopied}곳을 옛 {s.label} 값으로");

            // 옛 → 새 짝 (루트 스크립트·추가 모듈의 참조 연결용): 같은 이름 모듈·같은 구역 장갑
            var oldToNew = new Dictionary<Object, Object>();
            var tplModules = tpl.GetComponentsInChildren<ModuleDamageController>(true).ToList();
            foreach (var om in old.GetComponentsInChildren<ModuleDamageController>(true))
            {
                bool oTur = UnderTurret(om.transform);
                var tm = tplModules.FirstOrDefault(m => m.name == om.name && UnderTurret(m.transform) == oTur)
                      ?? tplModules.FirstOrDefault(m => m.name == om.name && !(om.name == "Ammo"));
                if (tm != null) MapPairs(om.transform, tm.transform, oldToNew);
            }
            foreach (var oa in old.GetComponentsInChildren<ArmorManager>(true))
            {
                var ta = tpl.GetComponentsInChildren<ArmorManager>(true).FirstOrDefault(a => a.zoneName == oa.zoneName);
                if (ta != null) MapPairs(oa.transform, ta.transform, oldToNew);
            }

            // T-34-76에 없는 모듈(전차장, 포탑 탄약고 등) 추가: 옛 장갑 범위 → 새로 맞춘 장갑 범위로 위치 옮김
            foreach (var om in old.GetComponentsInChildren<ModuleDamageController>(true))
            {
                if (oldToNew.ContainsKey(om)) continue;
                bool oTur = UnderTurret(om.transform);
                Bounds ob = ArmorBounds(FindDeep(old.transform, oTur ? "Turret Armor Collider" : "Hull Armor Collider"), out _);
                Bounds nb = ArmorBounds(FindDeep(tpl.transform, oTur ? "Turret Armor Collider" : "Hull Armor Collider"), out _);
                string parentName = om.transform.parent != null ? om.transform.parent.name : "";       // "Crew" 또는 "Module"
                Transform groupT = FindDeep(tpl.transform, oTur ? "Turret Module" : "Hull Module");
                Transform parent = groupT != null ? (FindDeep(groupT, parentName) ?? groupT) : (oTur ? newTurretMesh : hullParent);

                Vector3 wantScale = om.transform.lossyScale;
                Quaternion wantRot = om.transform.rotation;
                var copy = Object.Instantiate(om.gameObject, om.transform.parent);
                copy.name = om.name;
                MapPairs(om.transform, copy.transform, oldToNew);
                SceneMove(copy, old);
                copy.transform.SetParent(null, true);
                SceneMove(copy, tpl);
                copy.transform.SetParent(parent, true);
                copy.transform.position = MapPoint(om.transform.position, ob, nb, false);
                copy.transform.rotation = wantRot;
                KeepWorldScale(copy.transform, IsCrew(om) ? wantScale : Vector3.Scale(wantScale, Ratio(ob.size, nb.size)));
                RemapOutsideRefs(copy, old, tpl, oldToNew, new Dictionary<string, Transform> { { s.oldTurretMesh, newTurretMesh } }, log);
                log.AppendLine($"  추가 모듈: {om.name} ({(oTur ? "포탑" : "차체")})");
            }

            // 루트 지점·배기구, 주포·궤도 모듈 맞춤
            SetExhaust(tpl, nm, s.newPrefix, "Left Exhaust Point", "Exhaust_L");
            SetExhaust(tpl, nm, s.newPrefix, "Right Exhaust Point", "Exhaust_R");
            var gunMod = FindModule(FindDeep(tpl.transform, "Turret Armor Collider") ?? tpl.transform, ModuleType.Gun, "Gun");
            var gunMesh = FindDeep(tpl.transform, s.newPrefix + "Gun");
            if (gunMod != null && gunMesh != null) { SnapBox(gunMod, RendererBounds(gunMesh, false), gunMesh.rotation); log.AppendLine("  주포 모듈 → 새 포신에 맞춤"); }

            // 루트 스크립트: 옛 T-34-85 설정값 (모듈 참조는 짝지은 대상으로)
            CopyRootComponents(old, tpl, oldToNew, log);

            PrefabUtility.SaveAsPrefabAsset(tpl, s.outPath, out bool ok);
            log.AppendLine(ok ? $"  저장: {s.outPath}" : "  저장 실패");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(tpl);
            PrefabUtility.UnloadPrefabContents(old);
            PrefabUtility.UnloadPrefabContents(nm);
        }
    }

    private static bool UnderTurret(Transform t)
    {
        for (var p = t; p != null; p = p.parent) if (p.name.StartsWith("Turret")) return true;
        return false;
    }

    /// <summary>묶음을 (from 범위 → to 범위)로 위치·크기 맞춤. 루트 기준, 부모에서 잠시 빼서 처리하고 루트 아래 둠</summary>
    private static void FitGroup(Transform group, GameObject sceneRoot, Bounds from, Bounds to, bool flip)
    {
        var fit = new GameObject("_fit");
        SceneMove(fit, sceneRoot);
        fit.transform.SetParent(sceneRoot.transform, false);
        fit.transform.position = from.center;
        group.SetParent(fit.transform, true);
        fit.transform.rotation = flip ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
        fit.transform.position = to.center;
        fit.transform.localScale = Ratio(from.size, to.size);
        group.SetParent(sceneRoot.transform, true);
        Object.DestroyImmediate(fit);
    }

    /// <summary>T_34_76_* 겉모습을 새 모델 부위로 교체 (메시·재질·판정 메시·위치), 새 모델에만 있는 부위 추가</summary>
    private static void SwapVisuals(GameObject tpl, GameObject nm, string newPrefix, StringBuilder log, out Dictionary<Transform, Transform> newToTpl)
    {
        var tplToNew = new Dictionary<Transform, Transform>();
        newToTpl = new Dictionary<Transform, Transform>();
        var tplVisuals = tpl.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(TemplatePrefix)).OrderBy(Depth).ToList();
        foreach (var t in tplVisuals)
        {
            string suffix = t.name.Substring(TemplatePrefix.Length);
            Transform src = suffix == "Hull" ? nm.transform : FindDeep(nm.transform, newPrefix + suffix);
            if (src == null)
            {
                if (t.GetComponent<MeshFilter>() != null) { t.gameObject.SetActive(false); log.AppendLine($"  새 모델에 없는 부위 숨김: {t.name}"); }
                continue;
            }
            tplToNew[t] = src; newToTpl[src] = t;
            t.name = newPrefix + suffix;
        }
        foreach (var t in tplVisuals.Where(tplToNew.ContainsKey))
        {
            var src = tplToNew[t];
            if (src == nm.transform) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; }
            else { t.position = src.position; t.rotation = src.rotation; }
            CopyVisual(src, t);
        }
        foreach (var src in nm.GetComponentsInChildren<Transform>(true).OrderBy(Depth))
        {
            if (src == nm.transform || newToTpl.ContainsKey(src)) continue;
            if (!newToTpl.TryGetValue(src.parent, out var tplParent)) tplParent = newToTpl.TryGetValue(nm.transform, out var h) ? h : tpl.transform;
            var go = new GameObject(src.name);
            SceneMove(go, tpl);
            go.layer = tplParent.gameObject.layer;
            go.transform.SetParent(tplParent, false);
            go.transform.position = src.position; go.transform.rotation = src.rotation;
            if (src.GetComponent<MeshFilter>() != null)
            {
                go.AddComponent<MeshFilter>(); go.AddComponent<MeshRenderer>();
                var sibCol = tplParent.GetComponentInChildren<MeshCollider>(true);
                if (sibCol != null) { var mc = go.AddComponent<MeshCollider>(); mc.convex = sibCol.convex; }
                CopyVisual(src, go.transform);
            }
            newToTpl[src] = go.transform;
            log.AppendLine($"  추가 부위: {src.name}");
        }
    }

    // ── 도우미 ──────────────────────────────────────────
    private static int Depth(Transform t) { int d = 0; while (t.parent != null) { d++; t = t.parent; } return d; }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    /// <summary>메시 형상(8꼭짓점)을 현재 Transform으로 변환해 월드 범위 계산. Renderer.bounds의 늦은 갱신 문제 없음</summary>
    private static Bounds RendererBounds(Transform t, bool includeChildren)
    {
        var mfs = includeChildren ? t.GetComponentsInChildren<MeshFilter>(true) : t.GetComponents<MeshFilter>();
        Bounds b = new Bounds(t.position, Vector3.zero); bool any = false;
        foreach (var mf in mfs)
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 w = mf.transform.TransformPoint(c);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
            }
        }
        return b;
    }

    private static Bounds TurretBounds(Transform turret)
    {
        Bounds b = new Bounds(turret.position, Vector3.zero); bool any = false;
        foreach (var r in turret.GetComponentsInChildren<Renderer>(true))
        {
            bool skip = false;
            for (var t = r.transform; t != null && t != turret.parent; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("gun") || n.Contains("mantlet") || n.Contains("muzzle") || n.Contains("pivot")) { skip = true; break; }
            }
            if (skip) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    /// <summary>장갑판(ArmorManager가 붙은 콜라이더)만 모은 외곽. 주포 모듈 같은 긴 상자는 제외</summary>
    private static Bounds ArmorBounds(Transform group, out bool ok)
    {
        ok = false;
        Bounds b = new Bounds();
        if (group == null) return b;
        foreach (var a in group.GetComponentsInChildren<ArmorManager>(true))
        {
            Vector3 c, ext;
            var t = a.transform;
            if (a.GetComponent<BoxCollider>() is BoxCollider bx) { c = bx.center; ext = bx.size * 0.5f; }
            else if (a.GetComponent<CapsuleCollider>() is CapsuleCollider cc)
            {
                c = cc.center; float h = Mathf.Max(cc.height * 0.5f, cc.radius);
                ext = new Vector3(cc.radius, cc.radius, cc.radius); ext[cc.direction] = h;
            }
            else continue;
            // 콜라이더 상자의 8개 꼭짓점을 월드로 (물리 동기화 없이도 정확)
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -ext.x : ext.x, (i & 2) == 0 ? -ext.y : ext.y, (i & 4) == 0 ? -ext.z : ext.z);
                Vector3 w = t.TransformPoint(corner);
                if (!ok) { b = new Bounds(w, Vector3.zero); ok = true; } else b.Encapsulate(w);
            }
        }
        return b;
    }

    private static Transform FindModule(Transform root, ModuleType type, string preferName)
    {
        Transform byName = FindDeep(root, preferName);
        if (byName != null && byName.GetComponent<ModuleDamageController>() != null) return byName;
        foreach (var m in root.GetComponentsInChildren<ModuleDamageController>(true)) if (m.Type == type) return m.transform;
        return null;
    }

    /// <summary>상자 모듈을 주어진 영역(월드 AABB)에 꼭 맞게: 위치=중심, 크기=영역 크기, 방향=기준 회전</summary>
    private static void SnapBox(Transform t, Bounds area, Quaternion rot)
    {
        var box = t.GetComponent<BoxCollider>();
        if (box == null) return;
        t.rotation = rot;
        t.position = area.center;
        box.center = Vector3.zero;
        // 기준 회전 축으로 본 영역 크기
        Vector3 size = Quaternion.Inverse(rot) * area.size;
        size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        Vector3 parentLossy = t.parent != null ? t.parent.lossyScale : Vector3.one;
        Vector3 bs = box.size;
        t.localScale = new Vector3(
            size.x / Mathf.Max(1e-4f, bs.x * Mathf.Abs(parentLossy.x)),
            size.y / Mathf.Max(1e-4f, bs.y * Mathf.Abs(parentLossy.y)),
            size.z / Mathf.Max(1e-4f, bs.z * Mathf.Abs(parentLossy.z)));
    }

    private static bool IsCrew(ModuleDamageController m)
        => m.Type == ModuleType.Gunner || m.Type == ModuleType.Driver || m.Type == ModuleType.Loader
        || m.Type == ModuleType.Commander || m.Type == ModuleType.MachineGunner;

    /// <summary>위치는 그대로 두고, 실제(월드) 크기만 원래 값으로 되돌림</summary>
    private static void KeepWorldScale(Transform t, Vector3 wantLossy)
    {
        Vector3 cur = t.lossyScale;
        Vector3 ls = t.localScale;
        t.localScale = new Vector3(
            Mathf.Abs(cur.x) > 1e-5f ? ls.x * wantLossy.x / cur.x : ls.x,
            Mathf.Abs(cur.y) > 1e-5f ? ls.y * wantLossy.y / cur.y : ls.y,
            Mathf.Abs(cur.z) > 1e-5f ? ls.z * wantLossy.z / cur.z : ls.z);
    }

    private static Vector3 Ratio(Vector3 from, Vector3 to)
    {
        float R(float a, float b) => a < 1e-3f ? 1f : Mathf.Clamp(b / a, 0.6f, 1.7f);
        return new Vector3(R(from.x, to.x), R(from.y, to.y), R(from.z, to.z));
    }

    private static Vector3 MapPoint(Vector3 p, Bounds from, Bounds to, bool flip)
    {
        Vector3 d = p - from.center;
        if (flip) d = new Vector3(-d.x, d.y, -d.z);
        return to.center + Vector3.Scale(d, Ratio(from.size, to.size));
    }

    /// <summary>옛 장갑에서 "Front" 판이 "Rear" 판보다 뒤(-Z)에 있으면 true</summary>
    private static bool DetectBackward(Transform oldRoot)
    {
        float f = 0, r = 0; int nf = 0, nr = 0;
        foreach (var a in oldRoot.GetComponentsInChildren<ArmorManager>(true))
        {
            if (a.zoneName.Contains("Front")) { f += a.transform.position.z; nf++; }
            else if (a.zoneName.Contains("Rear")) { r += a.transform.position.z; nr++; }
        }
        return nf > 0 && nr > 0 && f / nf < r / nr;
    }

    private static void SceneMove(GameObject go, GameObject sceneOf)
    {
        if (go.scene != sceneOf.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, sceneOf.scene);
    }

    private static void MapPairs(Transform a, Transform b, Dictionary<Object, Object> map)
    {
        map[a] = b; map[a.gameObject] = b.gameObject;
        var ca = a.GetComponents<Component>(); var cb = b.GetComponents<Component>();
        for (int i = 0; i < ca.Length && i < cb.Length; i++) if (ca[i] != null && cb[i] != null) map[ca[i]] = cb[i];
        for (int i = 0; i < a.childCount && i < b.childCount; i++) MapPairs(a.GetChild(i), b.GetChild(i), map);
    }

    private static void SetExhaust(GameObject tpl, GameObject nm, string prefix, string point, string suffix)
    {
        var tp = FindDeep(tpl.transform, point); var src = FindDeep(nm.transform, prefix + suffix);
        if (tp != null && src != null) tp.position = src.position;
    }

    private static void CopyVisual(Transform src, Transform dst)
    {
        var sf = src.GetComponent<MeshFilter>(); var sr = src.GetComponent<MeshRenderer>();
        if (sf == null || sr == null) return;
        var df = dst.GetComponent<MeshFilter>() ?? dst.gameObject.AddComponent<MeshFilter>();
        var dr = dst.GetComponent<MeshRenderer>() ?? dst.gameObject.AddComponent<MeshRenderer>();
        df.sharedMesh = sf.sharedMesh;
        dr.sharedMaterials = sr.sharedMaterials.Select(ToUrp).ToArray();
        var mc = dst.GetComponent<MeshCollider>();
        if (mc != null) mc.sharedMesh = sf.sharedMesh;
    }

    /// <summary>Built-in Standard 재질 → URP Lit 사본 (Prefab/tank/URP Materials). 이미 URP면 그대로</summary>
    private static Material ToUrp(Material src)
    {
        if (src == null || src.shader == null || src.shader.name.StartsWith("Universal Render Pipeline")) return src;
        string path = $"{MatDir}/{src.name}_URP.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Prefab/tank", "URP Materials");

        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = src.name + "_URP" };
        Texture T(string p) => src.HasProperty(p) ? src.GetTexture(p) : null;
        if (T("_MainTex") != null) m.SetTexture("_BaseMap", T("_MainTex"));
        if (src.HasProperty("_Color")) m.SetColor("_BaseColor", src.GetColor("_Color"));
        if (T("_BumpMap") != null) { m.SetTexture("_BumpMap", T("_BumpMap")); m.EnableKeyword("_NORMALMAP"); }
        if (T("_MetallicGlossMap") != null) { m.SetTexture("_MetallicGlossMap", T("_MetallicGlossMap")); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
        if (T("_OcclusionMap") != null) { m.SetTexture("_OcclusionMap", T("_OcclusionMap")); m.EnableKeyword("_OCCLUSIONMAP"); }
        if (src.HasProperty("_Glossiness")) m.SetFloat("_Smoothness", src.GetFloat("_Glossiness"));
        if (src.HasProperty("_GlossMapScale")) m.SetFloat("_Smoothness", src.GetFloat("_GlossMapScale"));
        if (src.HasProperty("_Metallic")) m.SetFloat("_Metallic", src.GetFloat("_Metallic"));
        m.mainTextureScale = src.mainTextureScale; m.mainTextureOffset = src.mainTextureOffset;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static bool InHierarchy(Object o, GameObject root)
    {
        Transform t = o is Component c ? c.transform : o is GameObject g ? g.transform : null;
        return t != null && (t == root.transform || t.IsChildOf(root.transform));
    }

    private class PendingRef { public Component owner; public string path; public string targetName; public System.Type type; public bool turret; }

    /// <summary>T-34-76 쪽에서 곧 지워질 장갑·모듈을 가리키는 참조를 기록 (나중에 같은 이름의 새 모듈로 다시 연결)</summary>
    private static List<PendingRef> RecordRefsInto(GameObject tpl, HashSet<GameObject> doomed)
    {
        var list = new List<PendingRef>();
        foreach (var c in tpl.GetComponentsInChildren<Component>(true))
        {
            if (c == null || doomed.Contains(c.gameObject) || c is Transform) continue;
            var so = new SerializedObject(c);
            var it = so.GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                var o = it.objectReferenceValue;
                GameObject tg = o is Component oc ? oc.gameObject : o as GameObject;
                if (tg == null || !doomed.Contains(tg)) continue;
                bool turret = tg.GetComponentsInParent<Transform>(true).Any(p => p.name.StartsWith("Turret"));
                list.Add(new PendingRef { owner = c, path = it.propertyPath, targetName = tg.name, type = o.GetType(), turret = turret });
            }
        }
        return list;
    }

    private static void ResolvePending(List<PendingRef> pending, List<(GameObject go, bool turret)> roots, StringBuilder log)
    {
        foreach (var p in pending)
        {
            var so = new SerializedObject(p.owner);
            var prop = so.FindProperty(p.path);
            if (prop == null || prop.objectReferenceValue != null) continue;   // 이미 (b)에서 연결됨
            Object found = null;
            foreach (var pass in new[] { true, false })
                foreach (var (go, turret) in roots)
                {
                    if (found != null || (pass && turret != p.turret)) continue;
                    var t = FindDeep(go.transform, p.targetName);
                    if (t == null) continue;
                    found = p.type == typeof(GameObject) ? (Object)t.gameObject : t.GetComponent(p.type);
                }
            prop.objectReferenceValue = found;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (found == null) log.AppendLine($"  ⚠ 연결 못 함: {p.owner.GetType().Name}.{p.path} → {p.targetName}");
        }
    }

    /// <summary>가져온 장갑·모듈 안의 참조 중 옛 프리팹의 다른 곳(가져오지 않은 곳)을 가리키면 T-34-76 쪽 같은 대상으로</summary>
    private static void RemapOutsideRefs(GameObject copyRoot, GameObject old, GameObject tpl, Dictionary<Object, Object> oldToCopy,
                                         Dictionary<string, Transform> alias, StringBuilder log)
    {
        foreach (var c in copyRoot.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c is Transform) continue;
            var so = new SerializedObject(c);
            var it = so.GetIterator(); bool changed = false;
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                var o = it.objectReferenceValue;
                if (!InHierarchy(o, old)) continue;                                  // 에셋(포탄·소리·프리팹) 참조는 그대로
                if (oldToCopy.TryGetValue(o, out var mapped)) { it.objectReferenceValue = mapped; changed = true; continue; }
                Object target = FindCounterpart(o, old, tpl, alias);
                it.objectReferenceValue = target; changed = true;
                if (target == null) log.AppendLine($"  ⚠ {c.GetType().Name}.{it.propertyPath}: '{(o is Component oc ? oc.name : o.name)}' 대응 대상 없음");
            }
            if (changed) so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static Object FindCounterpart(Object o, GameObject old, GameObject tpl, Dictionary<string, Transform> alias)
    {
        GameObject og = o is Component oc ? oc.gameObject : o as GameObject;
        Transform t = og == old ? tpl.transform : alias.TryGetValue(og.name, out var a) ? a : FindDeep(tpl.transform, og.name);
        if (t == null) return null;
        if (o is GameObject) return t.gameObject;
        return t.GetComponent(o.GetType());
    }

    /// <summary>루트 스크립트: 같은 종류끼리 기존 프리팹 값을 복사. 옛 프리팹 내부를 가리키는 값은 가져온 모듈 사본으로, 그 밖은 T-34-76 값 유지</summary>
    private static void CopyRootComponents(GameObject old, GameObject tpl, Dictionary<Object, Object> oldToCopy, StringBuilder log)
    {
        var used = new HashSet<Component>();
        foreach (var oc in old.GetComponents<Component>())
        {
            if (oc == null || oc is Transform) continue;
            var tc = tpl.GetComponents(oc.GetType()).FirstOrDefault(x => !used.Contains(x));
            if (tc == null) continue;
            used.Add(tc);

            var src = new SerializedObject(oc); var dst = new SerializedObject(tc);
            var it = src.GetIterator();
            it.Next(true);
            do
            {
                if (it.name == "m_Script" || it.name == "m_GameObject" || it.name == "m_ObjectHideFlags") continue;
                if (!ContainsInternalRef(it, old, oldToCopy, out bool mappable))
                    dst.CopyFromSerializedProperty(it);
                else if (mappable)
                {
                    // 내부 참조가 모두 가져온 모듈을 가리키면 사본으로 바꿔 설정
                    var end = it.GetEndProperty(); var c2 = it.Copy(); bool enter = true;
                    while (c2.Next(enter) && !SerializedProperty.EqualContents(c2, end))
                    {
                        enter = true;
                        if (c2.propertyType == SerializedPropertyType.ObjectReference && c2.objectReferenceValue != null
                            && oldToCopy.TryGetValue(c2.objectReferenceValue, out var m))
                        {
                            var dp = dst.FindProperty(c2.propertyPath);
                            if (dp != null) dp.objectReferenceValue = m;
                        }
                    }
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null
                        && oldToCopy.TryGetValue(it.objectReferenceValue, out var m0))
                    {
                        var dp = dst.FindProperty(it.propertyPath);
                        if (dp != null) dp.objectReferenceValue = m0;
                    }
                }
            } while (it.Next(false));
            dst.ApplyModifiedPropertiesWithoutUndo();
        }
        log.AppendLine("  루트 스크립트 설정 복사 완료");
    }

    /// <summary>이 속성(하위 포함)에 옛 프리팹 내부 참조가 있는지. 있으면 그게 전부 가져온 모듈 사본으로 바꿀 수 있는지(mappable)</summary>
    private static bool ContainsInternalRef(SerializedProperty prop, GameObject old, Dictionary<Object, Object> oldToCopy, out bool mappable)
    {
        bool any = false, ok = true;
        void Check(SerializedProperty p)
        {
            if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) return;
            if (!InHierarchy(p.objectReferenceValue, old)) return;
            any = true;
            if (!oldToCopy.ContainsKey(p.objectReferenceValue)) ok = false;
        }
        Check(prop);
        if (prop.hasChildren)
        {
            var end = prop.GetEndProperty(); var c = prop.Copy();
            while (c.Next(true) && !SerializedProperty.EqualContents(c, end)) Check(c);
        }
        mappable = any && ok;
        return any;
    }
}
#endif
