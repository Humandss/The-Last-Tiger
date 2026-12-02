#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// 에디터 전용 시험: Play 중 F9 → 화면 가운데(조준점)가 가리키는 표면에 도탄 불똥 효과를 뿌림.
/// 카메라에서 날아간 탄이 그 면에 맞고 튕겨 나가는 방향으로 뿌려서, 전차를 비스듬히 보고 누르면 실제 도탄과 비슷하게 보임.
/// Shift+F9 = 122mm 크기, 그냥 F9 = 88mm. 땅(지형)을 보고 누르면 흙 효과 (F9 = 튕김, Ctrl+F9 = 박힘). 전차에 Alt+F9 = 관통 구멍 연기. 빌드에는 들어가지 않음.
/// </summary>
public class RicochetFxTester : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var go = new GameObject("[Test] RicochetFxTester") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<RicochetFxTester>();
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.F9)) return;
        var cam = Camera.main;
        if (cam == null) return;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, 3000f, ~0, QueryTriggerInteraction.Ignore))
        {
            Debug.Log("[RicochetFxTester] 조준점에 맞는 표면이 없습니다.");
            return;
        }
        float cal = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 122f : 88f;
        if (hit.collider is TerrainCollider)
        {
            // 땅: F9 = 튕김(흙을 낮게 긁어 올림), Ctrl+F9 = 박힘(흙기둥)
            bool ric = !(Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
            RicochetSparks.EmitDirt(hit.point, ray.direction, hit.normal, cal, ric);
        }
        else if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
            RicochetSparks.HoleSmoke(hit.point, hit.normal, hit.collider.transform, cal, true);   // Alt+F9 = 관통 구멍 연기
        else RicochetSparks.Emit(hit.point, Vector3.Reflect(ray.direction, hit.normal), hit.normal, cal);
        Debug.Log($"[RicochetFxTester] 도탄 효과 {cal:0}mm @ {hit.collider.name} ({hit.distance:0}m)");
    }
}
#endif
